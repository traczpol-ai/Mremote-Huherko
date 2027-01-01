using System.Security;
using HuherkoRemote.Tree;

namespace HuherkoRemote.Security.MasterPassword
{
    /// <summary>Writes a list that just got its first master password.</summary>
    internal interface IConnectionListStorage
    {
        bool IsReadOnly { get; }

        /// <summary>Makes a copy, writes the list and reads it back.</summary>
        /// <returns>The path of the copy.</returns>
        string Save(ConnectionTreeModel connections, SecureString masterPassword);
    }
}
