using System.Collections.Generic;
using System.Threading.Tasks;
using HuherkoRemote.Connection;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.PluginContracts;

namespace HuherkoRemote.Plugins;

/// <param name="withLogin">False while the address is looked for, which the remembered login depends on</param>
internal sealed class PluginConnectionAdapter(ConnectionInfo connectionInfo, bool withLogin = true) : IPluginConnection, ISshLoginProvider
{
    private readonly ConnectionInfo _connectionInfo = connectionInfo ?? throw new System.ArgumentNullException(nameof(connectionInfo));

    // With logins of their own, the user expects the plugin to use the one that is remembered.
    private ConnectionInfo WithLogin => withLogin ? PersonalLogins.WithRememberedLogin(_connectionInfo) : _connectionInfo;

    public string Hostname
    {
        get => _connectionInfo.Hostname;
        set => _connectionInfo.Hostname = value;
    }

    public bool IsContainer => _connectionInfo.IsContainer;

    public string Name
    {
        get => _connectionInfo.Name;
        set => _connectionInfo.Name = value;
    }

    public string ProtocolId => PluginProtocolMapper.ToPluginProtocolId(_connectionInfo.Protocol);

    public int Port
    {
        get => _connectionInfo.Port;
        set => _connectionInfo.Port = value;
    }

    public string Username
    {
        get => WithLogin.Username;
        set => _connectionInfo.Username = value;
    }

    public string Password
    {
        get => WithLogin.Password;
        set => _connectionInfo.Password = value;
    }

    public string Domain
    {
        get => WithLogin.Domain;
        set => _connectionInfo.Domain = value;
    }

    public Task<PluginSshLogin?> ReadSshLoginAsync() => SshLoginReader.ReadAsync(WithLogin);

    public string GetPluginProperty(string key, string defaultValue = "")
    {
        return _connectionInfo.GetPluginProperty(key, defaultValue);
    }

    public IReadOnlyDictionary<string, string> GetPluginProperties()
    {
        return _connectionInfo.PluginProperties;
    }

    public void SetPluginProperty(string key, string? value)
    {
        _connectionInfo.SetPluginProperty(key, value);
    }

    public bool TryGetPluginProperty(string key, out string value)
    {
        return _connectionInfo.TryGetPluginProperty(key, out value);
    }
}
