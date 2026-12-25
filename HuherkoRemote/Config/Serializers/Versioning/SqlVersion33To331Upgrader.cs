using System;
using System.Runtime.Versioning;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    /// <summary>
    /// Adds columns for the properties that were not stored. The version has to change, although the old columns stay: clients
    /// for 3.3 would delete the ID of the secret (UserViaAPI) with every save, because they do not read it. They refuse to
    /// save to a database with a version that they do not know. It is not 3.4, which the original project may use for other columns.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class SqlVersion33To331Upgrader(IDatabaseConnector databaseConnector) : IVersionUpgrader
    {
        private readonly Version _version = new(3, 3, 1);
        private readonly IDatabaseConnector _databaseConnector = databaseConnector ?? throw new ArgumentNullException(nameof(databaseConnector));

        public bool CanUpgrade(Version currentVersion)
        {
            return currentVersion < _version;
        }

        public Version Upgrade()
        {
            // One statement, so that MySQL adds all columns or none.
            const string mySqlAlter = @"
ALTER TABLE tblCons
    ADD COLUMN `Color` varchar(32) DEFAULT NULL,
    ADD COLUMN `TabColor` varchar(32) DEFAULT NULL,
    ADD COLUMN `ConnectionFrameColor` varchar(32) DEFAULT NULL,
    ADD COLUMN `VaultOpenbaoMount` text,
    ADD COLUMN `VaultOpenbaoRole` text,
    ADD COLUMN `VaultOpenbaoSecretEngine` varchar(32) DEFAULT NULL,
    ADD COLUMN `UseRedirectionServerName` tinyint DEFAULT NULL,
    ADD COLUMN `RDGatewayAccessToken` longtext,
    ADD COLUMN `RDGatewayExternalCredentialProvider` varchar(256) DEFAULT NULL,
    ADD COLUMN `RDGatewayUserViaAPI` text,
    ADD COLUMN `NetworkConnectionType` varchar(32) DEFAULT NULL,
    ADD COLUMN `EnvironmentTags` varchar(1024) NOT NULL DEFAULT '',
    ADD COLUMN `VNCRedirectClipboard` tinyint DEFAULT NULL,
    ADD COLUMN `InheritColor` tinyint NOT NULL DEFAULT 0,
    ADD COLUMN `InheritTabColor` tinyint NOT NULL DEFAULT 0,
    ADD COLUMN `InheritConnectionFrameColor` tinyint NOT NULL DEFAULT 0,
    ADD COLUMN `InheritUseRedirectionServerName` tinyint NOT NULL DEFAULT 0,
    ADD COLUMN `InheritRDGatewayAccessToken` tinyint NOT NULL DEFAULT 0,
    ADD COLUMN `InheritNetworkConnectionType` tinyint NOT NULL DEFAULT 0,
    ADD COLUMN `InheritEnvironmentTags` tinyint NOT NULL DEFAULT 0,
    ADD COLUMN `InheritVNCRedirectClipboard` tinyint DEFAULT NULL;";
            const string msSqlAlter = @"
ALTER TABLE tblCons ADD
    [Color] varchar(32) NULL,
    [TabColor] varchar(32) NULL,
    [ConnectionFrameColor] varchar(32) NULL,
    [VaultOpenbaoMount] varchar(512) NULL,
    [VaultOpenbaoRole] varchar(512) NULL,
    [VaultOpenbaoSecretEngine] varchar(32) NULL,
    [UseRedirectionServerName] bit NULL,
    [RDGatewayAccessToken] varchar(max) NULL,
    [RDGatewayExternalCredentialProvider] varchar(256) NULL,
    [RDGatewayUserViaAPI] varchar(512) NULL,
    [NetworkConnectionType] varchar(32) NULL,
    [EnvironmentTags] varchar(1024) NOT NULL DEFAULT '',
    [VNCRedirectClipboard] bit NULL,
    [InheritColor] bit NOT NULL DEFAULT 0,
    [InheritTabColor] bit NOT NULL DEFAULT 0,
    [InheritConnectionFrameColor] bit NOT NULL DEFAULT 0,
    [InheritUseRedirectionServerName] bit NOT NULL DEFAULT 0,
    [InheritRDGatewayAccessToken] bit NOT NULL DEFAULT 0,
    [InheritNetworkConnectionType] bit NOT NULL DEFAULT 0,
    [InheritEnvironmentTags] bit NOT NULL DEFAULT 0,
    [InheritVNCRedirectClipboard] bit NULL;";

            // In MySQL an upgrade can end between the new columns and the new version.
            bool hasColumns = new SqlDatabaseMetaDataRetriever().HasCurrentTables(_databaseConnector);
            return SqlVersionUpgradeExecutor.Upgrade(_databaseConnector, _version, hasColumns ? "SELECT 1" : msSqlAlter, hasColumns ? "SELECT 1" : mySqlAlter);
        }
    }
}
