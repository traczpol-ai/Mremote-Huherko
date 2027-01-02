using System;
using System.Collections.Generic;
using HuherkoRemote.Plugins.SshTransfer.HostKeys;
using Renci.SshNet;

namespace HuherkoRemote.Plugins.SshTransfer.Login;

/// <summary>
/// A login with an open key. SSH.NET needs it only while it connects, so it is disposed after that.
/// </summary>
/// <param name="key">The key that the user chose, which this object then owns.</param>
/// <param name="agentKeys">The keys of the agents, if there is no chosen one.</param>
internal sealed class PreparedLogin(string user, string password, IPrivateKeySource? key, IReadOnlyCollection<IPrivateKeySource> agentKeys) : IDisposable
{
    private readonly List<AuthenticationMethod> _methods = [];

    /// <summary>For one attempt to connect: the methods keep the state of their attempt.</summary>
    public ConnectionInfo CreateConnectionInfo(HostEndpoint endpoint)
    {
        List<AuthenticationMethod> methods = [];
        if (key is not null)
        {
            methods.Add(new PrivateKeyAuthenticationMethod(user, key));
        }

        // Before the keys of an agent: a server ends the connection after a few of them, and the password would not get its turn.
        if (password.Length > 0 || (key is null && agentKeys.Count == 0))
        {
            methods.Add(new PasswordAuthenticationMethod(user, password));
        }

        if (agentKeys.Count > 0)
        {
            methods.Add(new PrivateKeyAuthenticationMethod(user, [.. agentKeys]));
        }

        _methods.AddRange(methods);
        return new ConnectionInfo(endpoint.ConnectHost, endpoint.Port, user, [.. methods]);
    }

    public void Dispose()
    {
        _methods.ForEach(method => method.Dispose());
        (key as IDisposable)?.Dispose();
    }
}
