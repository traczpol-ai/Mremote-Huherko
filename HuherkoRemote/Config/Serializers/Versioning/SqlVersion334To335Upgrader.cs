using System;
using System.Runtime.Versioning;
using HuherkoRemote.Config.DatabaseConnectors;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    /// <summary>
    /// Changes nothing but the version. From now on a save marks the whole list, see
    /// <see cref="ConnectionSerializers.Sql.SqlListMark"/>. Clients for 3.3.4 would save a list that does not fit its mark any more, and
    /// everybody else would be warned. They refuse to save to a database with a version that they do not know.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class SqlVersion334To335Upgrader(IDatabaseConnector databaseConnector) : IVersionUpgrader
    {
        private readonly Version _version = new(3, 3, 5);
        private readonly IDatabaseConnector _databaseConnector = databaseConnector ?? throw new ArgumentNullException(nameof(databaseConnector));

        public bool CanUpgrade(Version currentVersion)
        {
            return currentVersion < _version;
        }

        public Version Upgrade() => SqlVersionUpgradeExecutor.Upgrade(_databaseConnector, _version, "", "");
    }
}
