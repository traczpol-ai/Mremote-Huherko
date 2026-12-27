using System.IO;
using System.Runtime.Versioning;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Security.MasterPassword
{
    /// <summary>Which connection list a master password belongs to.</summary>
    /// <param name="Key">The same for the same list on this computer.</param>
    /// <param name="Name">What the user is shown.</param>
    [SupportedOSPlatform("windows")]
    internal sealed record ConnectionListIdentity(string Key, string Name, bool IsDatabase)
    {
        public static ConnectionListIdentity ForFile(string path) =>
            new($"file|{Path.GetFullPath(path).ToLowerInvariant()}", Path.GetFileName(path), false);

        /// <summary>The database in the options.</summary>
        public static ConnectionListIdentity ForDatabase()
        {
            OptionsDBsPage settings = OptionsDBsPage.Default;
            return new($"database|{settings.SQLServerType}|{settings.SQLHost}|{settings.SQLDatabaseName}".ToLowerInvariant(),
                $"{Language.SQLServer.TrimEnd(':')} {settings.SQLDatabaseName}".TrimEnd(), true);
        }
    }
}
