using System;
using System.Windows.Forms;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>
/// The fields of a login in a window, and what came with the connection but has no field: a private key from a password vault
/// and whether an agent may be used. A login from a vault is only for the server of its connection, so it is forgotten as
/// soon as another host or port is entered.
/// </summary>
internal sealed class LoginFields : IDisposable
{
    private readonly TextBox _host;
    private readonly TextBox _port;
    private readonly TextBox _user;
    private readonly TextBox _password;
    private readonly LoginTexts _texts;
    private LoginKey? _vaultKey;
    private bool _isFromVault;
    private bool _useAgent = true;

    public LoginFields(TextBox host, TextBox port, TextBox user, TextBox password, LoginTexts texts)
    {
        (_host, _port, _user, _password, _texts) = (host, port, user, password, texts);
        _host.TextChanged += (_, _) => ForgetVaultLogin();
        _port.TextChanged += (_, _) => ForgetVaultLogin();
        Browse.Click += (_, _) => PickFile();
    }

    /// <summary>The path of the private key.</summary>
    public TextBox KeyFile { get; } = new();

    public Button Browse { get; } = new() { FlatStyle = FlatStyle.Flat, Text = "..." };

    public bool HasKey => _vaultKey is not null || KeyPath.Length > 0;

    private string KeyPath => KeyFile.Text.Trim().Trim('"');

    /// <summary>A key file that the user enters is preferred to the key of the vault.</summary>
    public SshLogin GetLogin() => new(_user.Text, _password.Text, KeyPath.Length > 0 ? LoginKey.FromFile(KeyPath) : _vaultKey?.Copy(), _useAgent);

    /// <summary>Fills in all fields except for the host and the port, which have to be filled in before.</summary>
    public void Fill(PluginSshLogin login, string user)
    {
        ForgetVaultLogin();
        _user.Text = user;
        _password.Text = login.Password;
        _isFromVault = login.IsFromVault;
        _useAgent = login.UseAgent;
        KeyFile.Text = login.PrivateKey is null ? login.KeyFile : string.Empty;
        if (login.PrivateKey is not null)
        {
            _vaultKey = LoginKey.FromVault(_texts.KeyFromVault, login.PrivateKey);
            KeyFile.PlaceholderText = _texts.KeyFromVault;
            Array.Clear(login.PrivateKey);
        }
    }

    public void Dispose() => _vaultKey?.Clear();

    private void ForgetVaultLogin()
    {
        if (!_isFromVault)
        {
            return;
        }

        _isFromVault = false;
        _vaultKey?.Clear();
        _vaultKey = null;
        _password.Clear();
        KeyFile.PlaceholderText = string.Empty;
    }

    private void PickFile()
    {
        using OpenFileDialog dialog = new() { CheckFileExists = true, Filter = _texts.KeyFiles, RestoreDirectory = true };
        if (dialog.ShowDialog(KeyFile.FindForm()) == DialogResult.OK)
        {
            KeyFile.Text = dialog.FileName;
        }
    }
}
