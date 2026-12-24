using System.Linq;
using Renci.SshNet;

namespace HuherkoRemote.Plugins.SshTransfer.HostKeys;

internal static class HostKeyAlgorithmPolicy
{
    /// <summary>
    /// Removes host key algorithms which cannot be verified here (certificates) and prefers the
    /// type of the saved key. Other types stay offered, so that a changed key is reported as such.
    /// </summary>
    public static void Apply(ConnectionInfo connectionInfo, HostPublicKey? knownKey)
    {
        var algorithms = connectionInfo.HostKeyAlgorithms;
        foreach (string name in algorithms.Keys.Where(name => !HostPublicKey.IsSupportedHostKeyAlgorithm(name)).ToArray())
        {
            algorithms.Remove(name);
        }

        if (knownKey is null)
        {
            return;
        }

        int position = 0;
        foreach (string name in HostPublicKey.GetHostKeyAlgorithms(knownKey.KeyType))
        {
            if (algorithms.ContainsKey(name))
            {
                algorithms.SetPosition(name, position++);
            }
        }
    }
}
