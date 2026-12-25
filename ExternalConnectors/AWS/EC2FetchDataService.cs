using Microsoft.Win32;

namespace ExternalConnectors.AWS
{
    public class EC2FetchDataService
    {
        /// <summary>Replaced by tests.</summary>
        internal static Ec2InstanceCache Instances { get; set; } = new((keyId, secret, region) => new Ec2Client(keyId, secret, region));

        /// <summary>Encrypts a secret key that an earlier version stored as plain text, even if it is not used any more.</summary>
        public static void ProtectStoredKey() => AWSConnectionData.ProtectStoredKey(Registry.CurrentUser, ConnectorRegistryKey.Path("AWS"));

        /// <summary>Asks for the access key if necessary and looks up an instance, such as i-066f750a76c97583d.</summary>
        /// <returns>Null if the region does not have the instance.</returns>
        public static async Task<InstanceInfo?> FindInstanceAsync(string instanceId, string region)
        {
            AWSConnectionData.Init();
            List<InstanceInfo> instances = await Instances.GetAsync(AWSConnectionData.awsKeyID, AWSConnectionData.awsKey, region);
            return instances.SingleOrDefault(instance => instance.InstanceId == instanceId);
        }

        public static class AWSConnectionData
        {
            private const string KeyIdValue = "KeyID";
            private const string SecretValue = "Key";

            public static string awsKeyID = "";
            public static string awsKey = "";

            public static void Init()
            {
                if (awsKey != "")
                    return;
                // display gui and ask for data
                using RegistryKey key = ConnectorRegistryKey.Open("AWS", @"SOFTWARE\mRemoteAWSInterface");
                using AWSConnectionForm f = new();
                (f.tbAccesKeyID.Text, f.tbAccesKey.Text) = Load(key);
                _ = f.ShowDialog();

                if (f.DialogResult != DialogResult.OK)
                    return;

                // store values to memory
                awsKeyID = f.tbAccesKeyID.Text;
                awsKey = f.tbAccesKey.Text;


                // write values to registry
                Save(key, awsKeyID, awsKey);
            }

            internal static (string KeyId, string Secret) Load(RegistryKey key) =>
                ("" + key.GetValue(KeyIdValue), ProtectedRegistryValue.Read(key, SecretValue));

            internal static void Save(RegistryKey key, string keyId, string secret)
            {
                key.SetValue(KeyIdValue, keyId);
                ProtectedRegistryValue.Write(key, SecretValue, secret);
            }

            internal static void ProtectStoredKey(RegistryKey hive, string path)
            {
                using RegistryKey? key = hive.OpenSubKey(path, writable: true);
                if (key != null) ProtectedRegistryValue.ProtectPlainText(key, SecretValue);
            }
        }

    }
}
