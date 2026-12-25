using Microsoft.Win32;
using System.Net;
using System.Net.Sockets;

namespace ExternalConnectors.VO {
    public class VaultOpenbaoException(string message, string? arguments = null) : Exception(message) {
        public string Arguments { get; set; } = arguments ?? string.Empty;
    }

    public static class VaultOpenbao {
        private static readonly RegistryKey baseKey = ConnectorRegistryKey.Open("VaultOpenbao", @"SOFTWARE\mRemoteVaultOpenbao");
        private static string token = "";
        private static VaultOpenbaoClient GetClient() {
            string url = (string)baseKey.GetValue("URL", "");
            using VaultOpenbaoConnectionForm voForm = new();
            voForm.tbUrl.Text = url;
            voForm.tbToken.Text = token;
            do {
                _ = voForm.ShowDialog();
                if (voForm.DialogResult != DialogResult.OK)
                    throw new VaultOpenbaoException($"No credential provided");
                url = voForm.tbUrl.Text;
            } while (!ServerAddress.IsAllowed(url, baseKey));
            if (!string.IsNullOrEmpty(voForm.tbToken.Text)) // override token if provided
                token = voForm.tbToken.Text;
            VaultOpenbaoClient client = new(url, token);
            try {
                if (!client.IsInitializedAsync().Result) {
                    MessageBox.Show("Test connection failed", "Vault Openbao", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    throw new VaultOpenbaoException("Url not working");
                }
                baseKey.SetValue("URL", url);
                return client;
            } catch {
                client.Dispose();
                throw;
            }
        }
        private static void TestMountType(VaultOpenbaoClient vaultClient, string mount, int VaultOpenbaoSecretEngine) {
            switch (vaultClient.GetMountTypeAsync(mount).Result) {
                case "kv" when VaultOpenbaoSecretEngine != 0:
                    throw new VaultOpenbaoException($"Backend of type kv does not match expected type {VaultOpenbaoSecretEngine}");
                case "ldap" when VaultOpenbaoSecretEngine != 1 && VaultOpenbaoSecretEngine != 2:
                    throw new VaultOpenbaoException($"Backend of type ldap does not match expected type {VaultOpenbaoSecretEngine}");
                case "ssh" when VaultOpenbaoSecretEngine != 3:
                    throw new VaultOpenbaoException($"Backend of type ssh does not match expected type {VaultOpenbaoSecretEngine}");
            }
        }
        public static void ReadOtpSSH(string mount, string role, string? username, string address, out string password) {
            using VaultOpenbaoClient vaultClient = GetClient();
            password = ReadOtpSSH(vaultClient, mount, role, username, address);
        }
        internal static string ReadOtpSSH(VaultOpenbaoClient vaultClient, string mount, string role, string? username, string address) {
            TestMountType(vaultClient, mount, 3);
            if (!IPAddress.TryParse(address, out _)) {
                try {
                    var addrs = Dns.GetHostAddressesAsync(address).Result;
                    if (addrs == null || addrs.Length == 0) {
                        throw new VaultOpenbaoException($"Could not resolve address '{address}'");
                    }
                    // Prefer IPv4, otherwise take first available
                    var selected = addrs.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addrs[0];
                    address = selected.ToString();
                } catch (Exception ex) {
                    throw new VaultOpenbaoException($"Failed to resolve address '{address}'", ex.Message);
                }
            }
            return vaultClient.GetSshOtpAsync(mount, role, address, username).Result;
        }
        public static void ReadPasswordSSH(int secretEngine, string mount, string role, string username, out string password) {
            using VaultOpenbaoClient vaultClient = GetClient();
            password = ReadPasswordSSH(vaultClient, secretEngine, mount, role, username);
        }
        internal static string ReadPasswordSSH(VaultOpenbaoClient vaultClient, int secretEngine, string mount, string role, string username) {
            TestMountType(vaultClient, mount, secretEngine);
            switch (secretEngine) {
                case 0:
                    return vaultClient.ReadKeyValueAsync(mount, role, username).Result;
                default:
                    throw new VaultOpenbaoException($"Backend of type {secretEngine} is not supported");
            }
        }
        public static void ReadPasswordRDP(int secretEngine, string mount, string role, ref string username, out string password) {
            using VaultOpenbaoClient vaultClient = GetClient();
            ReadPasswordRDP(vaultClient, secretEngine, mount, role, ref username, out password);
        }
        internal static void ReadPasswordRDP(VaultOpenbaoClient vaultClient, int secretEngine, string mount, string role, ref string username, out string password) {
            TestMountType(vaultClient, mount, secretEngine);
            switch (secretEngine) {
                case 0:
                    password = vaultClient.ReadKeyValueAsync(mount, role, username).Result;
                    return;
                case 1:
                    (username, password) = vaultClient.GetLdapDynamicCredentialsAsync(mount, role).Result;
                    return;
                case 2:
                    (username, password) = vaultClient.GetLdapStaticCredentialsAsync(mount, role).Result;
                    return;
                default:
                    throw new VaultOpenbaoException($"Backend of type {secretEngine} is not supported");
            }

        }

    }
}
