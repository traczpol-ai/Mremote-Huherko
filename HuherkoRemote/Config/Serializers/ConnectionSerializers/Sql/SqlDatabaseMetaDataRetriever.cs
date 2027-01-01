using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql
{
    [SupportedOSPlatform("windows")]
    public class SqlDatabaseMetaDataRetriever
    {
        /// <summary>A column of version 3.3.1. What later versions have added, <see cref="AddMissingColumns"/> completes.</summary>
        private const string NewestColumn = "InheritVNCRedirectClipboard";

        /// <summary>
        /// How long to wait for the row of tblRoot if there are connections. Earlier versions delete it and add it again with
        /// every save, without a transaction.
        /// </summary>
        private static readonly TimeSpan RootRowTimeout = TimeSpan.FromSeconds(3);

        /// <summary>Creates the tables if the database has none. An error while looking for them is never taken for that.</summary>
        /// <returns>Null if tblRoot has no row, as in a new database.</returns>
        public SqlConnectionListMetaData GetDatabaseMetaData(IDatabaseConnector databaseConnector)
        {
            try
            {
                if (!databaseConnector.IsConnected)
                    databaseConnector.Connect();

                // A save of another client locks tblCons before tblRoot, and the creation of the tables locks their description.
                return ConnectionListLock.RetryAfterDeadlock(() => ReadOrCreate(databaseConnector));
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, $"Retrieving database version failed. {ex}");
                throw;
            }
        }

        private SqlConnectionListMetaData ReadOrCreate(IDatabaseConnector databaseConnector)
        {
            if (!DoesDbTableExist(databaseConnector, "tblRoot"))
                CreateTables(databaseConnector);

            Stopwatch watch = Stopwatch.StartNew();
            while (true)
            {
                SqlConnectionListMetaData metaData = ReadMetaData(databaseConnector);
                if (metaData != null || watch.Elapsed > RootRowTimeout || !HasRows(databaseConnector, "tblCons"))
                    return metaData;
                Thread.Sleep(100);
            }
        }

        /// <summary>
        /// Writes the row of tblRoot for a new database. If another client has done so meanwhile, its row stays: it says
        /// whether the list has a password.
        /// </summary>
        /// <exception cref="InvalidOperationException">
        /// There are connections, so the row was lost. With a new one, their passwords could not be decrypted any more.
        /// </exception>
        public SqlConnectionListMetaData WriteFirstMetaData(IDatabaseConnector databaseConnector)
        {
            bool isCurrent = HasCurrentTables(databaseConnector);
            if (isCurrent) AddMissingColumns(databaseConnector);
            ConnectionListLock.Run(databaseConnector, transaction =>
            {
                if (HasRows(databaseConnector, "tblRoot", transaction))
                    return;
                if (!isCurrent || HasRows(databaseConnector, "tblCons", transaction))
                    throw new InvalidOperationException(Language.ErrorDatabaseIncomplete);
                WriteDatabaseMetaData(new RootNodeInfo(RootNodeType.Connection), databaseConnector, SqlCryptographyProvider.CreateNew(), transaction);
            });
            return ConnectionListLock.RetryAfterDeadlock(() => ReadMetaData(databaseConnector));
        }

        /// <summary>For a tblRoot without a row, which does not say the version.</summary>
        internal static void AddMissingColumns(IDatabaseConnector databaseConnector)
        {
            SqlVersion331To332Upgrader.AddMissingColumns(databaseConnector);
            SqlVersion332To333Upgrader.AddMissingColumns(databaseConnector);
            SqlVersion333To334Upgrader.AddMissingColumns(databaseConnector);
        }

        /// <summary>Whether tblCons is recent enough for <see cref="AddMissingColumns"/>, for the case that tblRoot does not say it.</summary>
        internal bool HasCurrentTables(IDatabaseConnector databaseConnector)
        {
            using DbCommand command = databaseConnector.ParameterizedCommand(
                BuildTableExistsQuery(databaseConnector).Replace("information_schema.tables where", "information_schema.columns where column_name = @ColumnName and"),
                ("@ColumnName", NewestColumn),
                ("@TableName", "tblCons"),
                ("@DatabaseName", ResolveDatabaseName(databaseConnector)));
            return Convert.ToInt32(ConnectionListLock.RetryAfterDeadlock(command.ExecuteScalar), CultureInfo.InvariantCulture) == 1;
        }

        /// <param name="transaction">The transaction of the connection, if it has one.</param>
        internal static SqlConnectionListMetaData ReadMetaData(IDatabaseConnector databaseConnector, DbTransaction transaction = null)
        {
            using DbCommand dbCommand = databaseConnector.DbCommand("SELECT * FROM tblRoot");
            dbCommand.Transaction = transaction;
            using DbDataReader dbDataReader = dbCommand.ExecuteReader();
            if (!dbDataReader.Read())
                return null;

            // Tables of earlier versions do not have all of them.
            HashSet<string> columns = Enumerable.Range(0, dbDataReader.FieldCount).Select(dbDataReader.GetName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return new SqlConnectionListMetaData
            {
                Name = dbDataReader["Name"] as string ?? "",
                Protected = dbDataReader["Protected"] as string ?? "",
                Export = dbDataReader["Export"].Equals(1),
                ConfVersion = new Version(Convert.ToString(dbDataReader["confVersion"], CultureInfo.InvariantCulture) ?? string.Empty),
                KdfAlgorithm = Text("KdfAlgorithm"),
                KdfIterations = columns.Contains("KdfIterations") && dbDataReader["KdfIterations"] is int iterations ? iterations : 0,
                KdfSalt = Text("KdfSalt"),
                CipherMode = Text("CipherMode")
            };

            string Text(string column) => columns.Contains(column) ? dbDataReader[column] as string ?? "" : "";
        }

        /// <param name="table">Our own name of a table, never a value from outside.</param>
        private static bool HasRows(IDatabaseConnector databaseConnector, string table, DbTransaction transaction = null)
        {
            using DbCommand command = databaseConnector.DbCommand($"SELECT COUNT(*) FROM {table}");
            command.Transaction = transaction;
            return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
        }

        /// <param name="cryptographyProvider">What the passwords in tblCons are encrypted with.</param>
        /// <param name="transaction">The transaction of the connection, if it has one.</param>
        public void WriteDatabaseMetaData(RootNodeInfo rootTreeNode, IDatabaseConnector databaseConnector, ICryptographyProvider cryptographyProvider, DbTransaction transaction = null, string mark = "")
        {
            ArgumentNullException.ThrowIfNull(rootTreeNode);

            // Without a password of its own, PasswordString is the default one.
            using SecureString password = rootTreeNode.PasswordString.ConvertToSecureString();
            string strProtected = cryptographyProvider.Encrypt(rootTreeNode.Password ? XmlConnectionsDecryptor.ProtectedMarker + mark : XmlConnectionsDecryptor.NotProtectedMarker, password);

            string version = SqlDatabaseVersionVerifier.VersionFor(rootTreeNode.PersonalLoginsDatabaseId != null).ToString();

            databaseConnector.ClearTable("tblRoot", transaction);

            SqlCryptographyProvider current = cryptographyProvider as SqlCryptographyProvider;
            using DbCommand cmd = current == null
                ? databaseConnector.ParameterizedCommand("INSERT INTO tblRoot (Name, Export, Protected, ConfVersion) VALUES(@Name, 0, @Protected, @ConfVersion)",
                    ("@Name", rootTreeNode.Name),
                    ("@Protected", strProtected),
                    ("@ConfVersion", version))
                : databaseConnector.ParameterizedCommand(
                    "INSERT INTO tblRoot (Name, Export, Protected, ConfVersion, KdfAlgorithm, KdfIterations, KdfSalt, CipherMode) VALUES(@Name, 0, @Protected, @ConfVersion, @KdfAlgorithm, @KdfIterations, @KdfSalt, @CipherMode)",
                    ("@Name", rootTreeNode.Name),
                    ("@Protected", strProtected),
                    ("@ConfVersion", version),
                    ("@KdfAlgorithm", SqlCryptographyProvider.KdfAlgorithm),
                    ("@KdfIterations", current.KeyDerivationIterations),
                    ("@KdfSalt", current.Salt),
                    ("@CipherMode", current.CipherMode.ToString()));
            cmd.Transaction = transaction;
            cmd.ExecuteNonQuery();
        }

        /// <summary>
        /// Builds the information_schema lookup used to decide whether one of our tables exists.
        /// </summary>
        /// <remarks>
        /// information_schema names the database differently per provider: SQL Server puts it in
        /// table_catalog (table_schema holds the schema, e.g. dbo), while MySQL puts it in
        /// table_schema and reports table_catalog as the constant 'def'. Matching table_schema
        /// against the database name therefore never matched on SQL Server, so every load treated
        /// the tables as missing and re-initialized, dropping the user's connections. SQL Server
        /// also has to pin the schema to the one <see cref="CreateTablesSql"/> creates,
        /// otherwise a same-named table in another schema would be mistaken for ours.
        /// </remarks>
        /// <summary>
        /// The database the connection actually landed in, which is not always the one in
        /// settings: with the Database field left blank the server falls back to the login's
        /// default database. Comparing against a name that never matches makes the table check
        /// report our tables as missing, and the initializer then drops and recreates them,
        /// destroying whatever was stored there.
        /// </summary>
        internal static string ResolveDatabaseName(IDatabaseConnector databaseConnector)
        {
            string catalog = databaseConnector.DbConnection()?.Database;
            return string.IsNullOrEmpty(catalog)
                ? Properties.OptionsDBsPage.Default.SQLDatabaseName
                : catalog;
        }

        internal static string BuildTableExistsQuery(IDatabaseConnector databaseConnector)
        {
            return databaseConnector is MSSqlDatabaseConnector
                ? "select case when exists((select * from information_schema.tables where table_name = @TableName and table_catalog = @DatabaseName and table_schema = 'dbo')) then 1 else 0 end"
                : "select case when exists((select * from information_schema.tables where table_name = @TableName and table_schema = @DatabaseName)) then 1 else 0 end";
        }

        /// <summary>
        /// Every error is passed on: a table that cannot be looked for is not a table that does not exist. The servers do not
        /// show a table to a user without any permission for it, so even the answer "no" does not allow to delete anything.
        /// </summary>
        internal static bool DoesDbTableExist(IDatabaseConnector databaseConnector, string tableName)
        {
            using DbCommand cmd = databaseConnector.ParameterizedCommand(BuildTableExistsQuery(databaseConnector),
                ("@TableName", tableName),
                ("@DatabaseName", ResolveDatabaseName(databaseConnector)));
            return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture) == 1;
        }

        private void CreateTables(IDatabaseConnector databaseConnector)
        {
            using DatabaseSetupLock setupLock = new(databaseConnector);
            // The rows of tblCons are looked for before tblRoot: another client adds them only after tblRoot is there.
            bool hasConnectionsTable = DoesDbTableExist(databaseConnector, "tblCons");
            bool isIncomplete = hasConnectionsTable && (HasRows(databaseConnector, "tblCons") || !HasCurrentTables(databaseConnector));
            if (DoesDbTableExist(databaseConnector, "tblRoot"))
                return;
            if (isIncomplete)
                throw new InvalidOperationException(Language.ErrorDatabaseIncomplete);

            try
            {
                // In SQL Server all tables or none. MySQL has no transactions for tables, so tblRoot comes last: an attempt that
                // was interrupted is completed by the next one.
                using DbTransaction transaction = databaseConnector.DbConnection().BeginTransaction();
                using DbCommand command = databaseConnector.DbCommand(CreateTablesSql(databaseConnector));
                command.Transaction = transaction;
                command.ExecuteNonQuery();
                transaction.Commit();
            }
            catch (DbException)
            {
                // Not an error if an earlier version, which does not know the lock, was faster. Not in a filter, which would
                // run before the transaction has ended.
                if (!databaseConnector.IsConnected || !DoesDbTableExist(databaseConnector, "tblRoot"))
                    throw;
            }
        }

        /// <summary>Only ever adds tables that are missing.</summary>
        internal static string CreateTablesSql(IDatabaseConnector databaseConnector)
        {
            string sql;
            
            if (databaseConnector.GetType() == typeof(MSSqlDatabaseConnector))
            {
                // *********************************
                // ********* MICROSOFT SQL *********
                // *********************************

                sql = @"
if object_id(N'[dbo].[tblUpdate]') is null
CREATE TABLE [dbo].[tblUpdate] (
        [LastUpdate] [datetime] NULL
) ON [PRIMARY]

if object_id(N'[dbo].[tblCons]') is null
CREATE TABLE [dbo].[tblCons] (
    [ID] int NOT NULL IDENTITY(1,1),
    [ConstantID] varchar(128) NOT NULL PRIMARY KEY,
    [PositionID] int NOT NULL,
    [ParentID] varchar(128),
    [LastChange] datetime NOT NULL,
    [Name] varchar(128) NOT NULL,
    [Type] varchar(32) NOT NULL,
    [Expanded] bit NOT NULL,
    [AutomaticResize] bit NOT NULL DEFAULT ((1)),
    [CacheBitmaps] bit NOT NULL,
    [Colors] varchar(32) NOT NULL,
    [ConnectToConsole] bit NOT NULL,
    [Connected] bit NOT NULL,
    [Description] varchar(1024),
    [DisableCursorBlinking] bit NOT NULL,
    [DisableCursorShadow] bit NOT NULL,
    [DisableFullWindowDrag] bit NOT NULL,
    [DisableMenuAnimations] bit NOT NULL,
    [DisplayThemes] bit NOT NULL,
    [DisplayWallpaper] bit NOT NULL,
    [Domain] varchar(512),
    [EnableDesktopComposition] bit NOT NULL,
    [EnableFontSmoothing] bit NOT NULL,
    [ExtApp] varchar(256),
    [Favorite] tinyint NOT NULL,
    [Hostname] varchar(512),
    [Icon] varchar(128) NOT NULL,
    [LoadBalanceInfo] varchar(1024),
    [MacAddress] varchar(32),
    [OpeningCommand] varchar(512),
    [Panel] varchar(128) NOT NULL,
    [Password] varchar(1024),
    [Port] int NOT NULL,
    [PostExtApp] varchar(256),
    [PreExtApp] varchar(256),
    [Protocol] varchar(32) NOT NULL,
    [PuttySession] varchar(128),
    [RDGatewayDomain] varchar(512),
    [RDGatewayHostname] varchar(512),
    [RDGatewayPassword] varchar(1024),
    [RDGatewayUsageMethod] varchar(32) NOT NULL,
    [RDGatewayUseConnectionCredentials] varchar(32) NOT NULL,
    [RDGatewayUsername] varchar(512),
    [RDPAlertIdleTimeout] bit NOT NULL,
    [RDPAuthenticationLevel] varchar(32) NOT NULL,
    [RDPMinutesToIdleTimeout] int NOT NULL,
    [RdpVersion] varchar(10) NULL,
    [RedirectAudioCapture] bit NOT NULL,
    [RedirectClipboard] bit NOT NULL,
    [RedirectDiskDrives] varchar(32) DEFAULT NULL,
    [RedirectDiskDrivesCustom] varchar(32) DEFAULT NULL,
    [RedirectKeys] bit NOT NULL,
    [RedirectPorts] bit NOT NULL,
    [RedirectPrinters] bit NOT NULL,
    [RedirectSmartCards] bit NOT NULL,
    [RedirectWebAuthn] bit NOT NULL,
    [RedirectSound] varchar(64) NOT NULL,
    [RenderingEngine] varchar(32) NULL,
    [TerminalBackend] varchar(32) NULL,
    [Resolution] varchar(32) NOT NULL,
    [SSHOptions] varchar(1024) NOT NULL,
    [SSHTunnelConnectionName] varchar(128) NOT NULL,
    [SoundQuality] varchar(20) NOT NULL,
    [UseCredSsp] bit NOT NULL,
    [UseEnhancedMode] bit NOT NULL,
    [UseVmId] bit NOT NULL,
    [UserField] varchar(256) NULL,
    [Username] varchar(512) NULL,
    [VNCAuthMode] varchar(10) NULL,
    [VNCColors] varchar(10) NULL,
    [VNCCompression] varchar(10) NULL,
    [VNCEncoding] varchar(20) NULL,
    [VNCProxyIP] varchar(128) NULL,
    [VNCProxyPassword] varchar(1024) NULL,
    [VNCProxyPort] int NULL,
    [VNCProxyType] varchar(20) NULL,
    [VNCProxyUsername] varchar(512) NULL,
    [VNCSmartSizeMode] varchar(20) NULL,
    [VNCViewOnly] bit NOT NULL,
    [VmId] varchar(100) NULL,
    [ICAEncryptionStrength] varchar(32) NOT NULL,
    [InheritAutomaticResize] bit NOT NULL,
    [InheritCacheBitmaps] bit NOT NULL,
    [InheritColors] bit NOT NULL,
    [InheritDescription] bit NOT NULL,
    [InheritDisableCursorBlinking] bit NOT NULL,
    [InheritDisableCursorShadow] bit NOT NULL,
    [InheritDisableFullWindowDrag] bit NOT NULL,
    [InheritDisableMenuAnimations] bit NOT NULL,
    [InheritDisplayThemes] bit NOT NULL,
    [InheritDisplayWallpaper] bit NOT NULL,
    [InheritDomain] bit NOT NULL,
    [InheritEnableDesktopComposition] bit NOT NULL,
    [InheritEnableFontSmoothing] bit NOT NULL,
    [InheritExtApp] bit NOT NULL,
    [InheritFavorite] bit NOT NULL,
    [InheritICAEncryptionStrength] bit NOT NULL,
    [InheritIcon] bit NOT NULL,
    [InheritLoadBalanceInfo] bit NOT NULL,
    [InheritMacAddress] bit NOT NULL,
    [InheritOpeningCommand] bit NOT NULL,
    [InheritPanel] bit NOT NULL,
    [InheritPassword] bit NOT NULL,
    [InheritPort] bit NOT NULL,
    [InheritPostExtApp] bit NOT NULL,
    [InheritPreExtApp] bit NOT NULL,
    [InheritProtocol] bit NOT NULL,
    [InheritPuttySession] bit NOT NULL,
    [InheritRDGatewayDomain] bit NOT NULL,
    [InheritRDGatewayHostname] bit NOT NULL,
    [InheritRDGatewayPassword] bit NOT NULL,
    [InheritRDGatewayUsageMethod] bit NOT NULL,
    [InheritRDGatewayUseConnectionCredentials] bit NOT NULL,
    [InheritRDGatewayExternalCredentialProvider] bit NOT NULL,
    [InheritRDGatewayUsername] bit NOT NULL,
    [InheritRDGatewayUserViaAPI] bit NOT NULL,
    [InheritRDPAlertIdleTimeout] bit NOT NULL,
    [InheritRDPAuthenticationLevel] bit NOT NULL,
    [InheritRDPMinutesToIdleTimeout] bit NOT NULL,
    [InheritRdpVersion] bit NOT NULL,
    [InheritRedirectAudioCapture] bit NOT NULL,
    [InheritRedirectClipboard] bit NOT NULL,
    [InheritRedirectDiskDrives] bit NOT NULL,
    [InheritRedirectDiskDrivesCustom] bit NOT NULL,
    [InheritRedirectKeys] bit NOT NULL,
    [InheritRedirectPorts] bit NOT NULL,
    [InheritRedirectPrinters] bit NOT NULL,
    [InheritRedirectSmartCards] bit NOT NULL,
    [InheritRedirectWebAuthn] bit NOT NULL,
    [InheritRedirectSound] bit NOT NULL,
    [InheritRenderingEngine] bit NOT NULL,
    [InheritTerminalBackend] bit NOT NULL,
    [InheritResolution] bit NOT NULL,
    [InheritSSHOptions] bit NOT NULL,
    [InheritSSHTunnelConnectionName] bit NOT NULL,
    [InheritSoundQuality] bit NOT NULL,
    [InheritUseConsoleSession] bit NOT NULL,
    [InheritUseCredSsp] bit NOT NULL,
    [InheritUseRestrictedAdmin] bit NOT NULL,
    [InheritUseRCG] bit NOT NULL,
    [InheritExternalCredentialProvider] bit NOT NULL,
    [InheritUserViaAPI] bit NOT NULL,
    [UseRestrictedAdmin] bit NOT NULL,
    [UseRCG] bit NOT NULL,
    [InheritUseEnhancedMode] bit NOT NULL,
    [InheritUseVmId] bit,
    [InheritUserField] bit NOT NULL,
    [InheritUsername] bit NOT NULL,
    [InheritVNCAuthMode] bit NOT NULL,
    [InheritVNCColors] bit NOT NULL,
    [InheritVNCCompression] bit NOT NULL,
    [InheritVNCEncoding] bit NOT NULL,
    [InheritVNCProxyIP] bit NOT NULL,
    [InheritVNCProxyPassword] bit NOT NULL,
    [InheritVNCProxyPort] bit NOT NULL,
    [InheritVNCProxyType] bit NOT NULL,
    [InheritVNCProxyUsername] bit NOT NULL,
    [InheritVNCSmartSizeMode] bit NOT NULL,
    [InheritVNCViewOnly] bit NOT NULL,
    [InheritVmId] bit NOT NULL,
    [StartProgram] varchar(512) NULL,
    [StartProgramWorkDir] varchar(512) NULL,
    [EC2Region] varchar(32) NULL,
    [EC2InstanceId] varchar(32) NULL,
    [ExternalCredentialProvider] varchar(256) NULL,
    [ExternalAddressProvider] varchar(256) NULL,
    [UserViaAPI] varchar(512) NOT NULL,
    [PluginData] varchar(max) NULL,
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
    [InheritVNCRedirectClipboard] bit NULL,
    [UserFields] varchar(max) NULL,
    [InheritUserFields] bit NOT NULL DEFAULT 0,
    [UseEntraSso] bit NULL,
    [InheritUseEntraSso] bit NOT NULL DEFAULT 0,
) ON [PRIMARY]

if object_id(N'[dbo].[tblRoot]') is null
CREATE TABLE [dbo].[tblRoot] (
        [Name] [varchar] (2048) NOT NULL,
        [Export] [bit] NOT NULL,
        [Protected] [varchar] (4048) NOT NULL,
        [ConfVersion] [varchar] (15) NOT NULL,
        [KdfAlgorithm] [varchar] (32) NULL,
        [KdfIterations] [int] NULL,
        [KdfSalt] [varchar] (64) NULL,
        [CipherMode] [varchar] (16) NULL
) ON [PRIMARY]

";
            }
            else if (databaseConnector.GetType() == typeof(MySqlDatabaseConnector))
            {
                // **************************
                // ********* MY SQL *********
                // **************************

                sql = @"
/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!40101 SET NAMES utf8 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;

--
-- Table structure for table `tblUpdate`
--

/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8 */;
CREATE TABLE IF NOT EXISTS `tblUpdate` (
    `LastUpdate` datetime(3) DEFAULT NULL
) ENGINE=InnoDB DEFAULT CHARSET=latin1;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `tblCons`
--

/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8 */;
CREATE TABLE IF NOT EXISTS `tblCons` (
    `ID` int NOT NULL AUTO_INCREMENT,
    `ConstantID` varchar(128) NOT NULL,
    `PositionID` int NOT NULL,
    `ParentID` varchar(128) DEFAULT NULL,
    `LastChange` datetime NOT NULL,
    `Name` varchar(128) NOT NULL,
    `Type` varchar(32) NOT NULL,
    `Expanded` tinyint NOT NULL,
    `AutomaticResize` tinyint NOT NULL DEFAULT 1,
    `CacheBitmaps` tinyint NOT NULL,
    `Colors` varchar(32) NOT NULL,
    `ConnectToConsole` tinyint NOT NULL,
    `Connected` tinyint NOT NULL,
    `Description` varchar(1024) DEFAULT NULL,
    `DisableCursorBlinking` tinyint NOT NULL,
    `DisableCursorShadow` tinyint NOT NULL,
    `DisableFullWindowDrag` tinyint NOT NULL,
    `DisableMenuAnimations` tinyint NOT NULL,
    `DisplayThemes` tinyint NOT NULL,
    `DisplayWallpaper` tinyint NOT NULL,
    `Domain` varchar(512) DEFAULT NULL,
    `EnableDesktopComposition` tinyint NOT NULL,
    `EnableFontSmoothing` tinyint NOT NULL,
    `ExtApp` varchar(256) DEFAULT NULL,
    `Favorite` tinyint NOT NULL,
    `Hostname` varchar(512) DEFAULT NULL,
    `Icon` varchar(128) NOT NULL,
    `LoadBalanceInfo` varchar(1024) DEFAULT NULL,
    `MacAddress` varchar(32) DEFAULT NULL,
    `OpeningCommand` varchar(512) DEFAULT NULL,
    `Panel` varchar(128) NOT NULL,
    `Password` varchar(1024) DEFAULT NULL,
    `Port` int NOT NULL,
    `PluginData` longtext,
    `PostExtApp` varchar(256) DEFAULT NULL,
    `PreExtApp` varchar(256) DEFAULT NULL,
    `Protocol` varchar(32) NOT NULL,
    `PuttySession` varchar(128) DEFAULT NULL,
    `RDGatewayDomain` varchar(512) DEFAULT NULL,
    `RDGatewayHostname` varchar(512) DEFAULT NULL,
    `RDGatewayPassword` varchar(1024) DEFAULT NULL,
    `RDGatewayUsageMethod` varchar(32) NOT NULL,
    `RDGatewayUseConnectionCredentials` varchar(32) NOT NULL,
    `RDGatewayUsername` varchar(512) DEFAULT NULL,
    `RDPAlertIdleTimeout` tinyint NOT NULL,
    `RDPAuthenticationLevel` varchar(32) NOT NULL,
    `RDPMinutesToIdleTimeout` int(11) NOT NULL,
    `RdpVersion` varchar(10) DEFAULT NULL,
    `RedirectAudioCapture` tinyint NOT NULL,
    `RedirectClipboard` tinyint NOT NULL,
    `RedirectDiskDrives` varchar(32) DEFAULT NULL,
    `RedirectDiskDrivesCustom` varchar(32) DEFAULT NULL,
    `RedirectKeys` tinyint NOT NULL,
    `RedirectPorts` tinyint NOT NULL,
    `RedirectPrinters` tinyint NOT NULL,
    `RedirectSmartCards` tinyint NOT NULL,
    `RedirectWebAuthn` tinyint NOT NULL,
    `RedirectSound` varchar(64) NOT NULL,
    `RenderingEngine` varchar(32) DEFAULT NULL,
    `TerminalBackend` varchar(32) DEFAULT NULL,
    `Resolution` varchar(32) NOT NULL,
    `SSHOptions` varchar(1024) NOT NULL,
    `SSHTunnelConnectionName` varchar(128) NOT NULL,
    `SoundQuality` varchar(20) NOT NULL,
    `UseCredSsp` tinyint NOT NULL,
    `UseEnhancedMode` tinyint NOT NULL,
    `UseVmId` tinyint NOT NULL,
    `UserField` varchar(256) DEFAULT NULL,
    `Username` varchar(512) DEFAULT NULL,
    `VNCAuthMode` varchar(10) DEFAULT NULL,
    `VNCColors` varchar(10) DEFAULT NULL,
    `VNCCompression` varchar(10) DEFAULT NULL,
    `VNCEncoding` varchar(20) DEFAULT NULL,
    `VNCProxyIP` varchar(128) DEFAULT NULL,
    `VNCProxyPassword` varchar(1024) DEFAULT NULL,
    `VNCProxyPort` int DEFAULT NULL,
    `VNCProxyType` varchar(20) DEFAULT NULL,
    `VNCProxyUsername` varchar(512) DEFAULT NULL,
    `VNCSmartSizeMode` varchar(20) DEFAULT NULL,
    `VNCViewOnly` tinyint NOT NULL,
    `VmId` varchar(512) DEFAULT NULL,
    `ICAEncryptionStrength` varchar(32) NOT NULL,
    `InheritAutomaticResize` tinyint NOT NULL,
    `InheritCacheBitmaps` tinyint NOT NULL,
    `InheritColors` tinyint NOT NULL,
    `InheritDescription` tinyint NOT NULL,
    `InheritDisableCursorBlinking` tinyint NOT NULL,
    `InheritDisableCursorShadow` tinyint NOT NULL,
    `InheritDisableFullWindowDrag` tinyint NOT NULL,
    `InheritDisableMenuAnimations` tinyint NOT NULL,
    `InheritDisplayThemes` tinyint NOT NULL,
    `InheritDisplayWallpaper` tinyint NOT NULL,
    `InheritDomain` tinyint NOT NULL,
    `InheritEnableDesktopComposition` tinyint NOT NULL,
    `InheritEnableFontSmoothing` tinyint NOT NULL,
    `InheritExtApp` tinyint NOT NULL,
    `InheritFavorite` tinyint NOT NULL,
    `InheritICAEncryptionStrength` tinyint NOT NULL,
    `InheritIcon` tinyint NOT NULL,
    `InheritLoadBalanceInfo` tinyint NOT NULL,
    `InheritMacAddress` tinyint NOT NULL,
    `InheritOpeningCommand` tinyint NOT NULL,
    `InheritPanel` tinyint NOT NULL,
    `InheritPassword` tinyint NOT NULL,
    `InheritPort` tinyint NOT NULL,
    `InheritPostExtApp` tinyint NOT NULL,
    `InheritPreExtApp` tinyint NOT NULL,
    `InheritProtocol` tinyint NOT NULL,
    `InheritPuttySession` tinyint NOT NULL,
    `InheritRDGatewayDomain` tinyint NOT NULL,
    `InheritRDGatewayHostname` tinyint NOT NULL,
    `InheritRDGatewayPassword` tinyint NOT NULL,
    `InheritRDGatewayUsageMethod` tinyint NOT NULL,
    `InheritRDGatewayUseConnectionCredentials` tinyint NOT NULL,
    `InheritRDGatewayExternalCredentialProvider` tinyint NOT NULL,
    `InheritRDGatewayUsername` tinyint NOT NULL,
    `InheritRDGatewayUserViaAPI` tinyint NOT NULL,
    `InheritRDPAlertIdleTimeout` tinyint NOT NULL,
    `InheritRDPAuthenticationLevel` tinyint NOT NULL,
    `InheritRDPMinutesToIdleTimeout` tinyint NOT NULL,
    `InheritRdpVersion` tinyint NOT NULL,
    `InheritRedirectAudioCapture` tinyint NOT NULL,
    `InheritRedirectClipboard` tinyint NOT NULL,
    `InheritRedirectDiskDrives` tinyint NOT NULL,
    `InheritRedirectDiskDrivesCustom` tinyint NOT NULL,
    `InheritRedirectKeys` tinyint NOT NULL,
    `InheritRedirectPorts` tinyint NOT NULL,
    `InheritRedirectPrinters` tinyint NOT NULL,
    `InheritRedirectSmartCards` tinyint NOT NULL,
    `InheritRedirectWebAuthn` tinyint NOT NULL,
    `InheritRedirectSound` tinyint NOT NULL,
    `InheritRenderingEngine` tinyint NOT NULL,
    `InheritTerminalBackend` tinyint NOT NULL,
    `InheritResolution` tinyint NOT NULL,
    `InheritSSHOptions` tinyint NOT NULL,
    `InheritSSHTunnelConnectionName` tinyint NOT NULL,
    `InheritSoundQuality` tinyint NOT NULL,
    `InheritUseConsoleSession` tinyint NOT NULL,
    `InheritUseCredSsp` tinyint NOT NULL,
    `InheritUseRestrictedAdmin` tinyint NOT NULL,
    `InheritUseRCG` tinyint NOT NULL,
    `InheritExternalCredentialProvider` tinyint NOT NULL,
    `InheritUserViaAPI` tinyint NOT NULL,
    `UseRestrictedAdmin` tinyint NOT NULL,
    `UseRCG` tinyint NOT NULL,
    `InheritUseEnhancedMode` tinyint DEFAULT NULL,
    `InheritUseVmId` tinyint DEFAULT NULL,
    `InheritUserField` tinyint NOT NULL,
    `InheritUsername` tinyint NOT NULL,
    `InheritVNCAuthMode` tinyint NOT NULL,
    `InheritVNCColors` tinyint NOT NULL,
    `InheritVNCCompression` tinyint NOT NULL,
    `InheritVNCEncoding` tinyint NOT NULL,
    `InheritVNCProxyIP` tinyint NOT NULL,
    `InheritVNCProxyPassword` tinyint NOT NULL,
    `InheritVNCProxyPort` tinyint NOT NULL,
    `InheritVNCProxyType` tinyint NOT NULL,
    `InheritVNCProxyUsername` tinyint NOT NULL,
    `InheritVNCSmartSizeMode` tinyint NOT NULL,
    `InheritVNCViewOnly` tinyint NOT NULL,
    `InheritVmId` tinyint NOT NULL,
    `StartProgram` varchar(512) DEFAULT NULL,
    `StartProgramWorkDir` varchar(512) DEFAULT NULL,
    `EC2Region` varchar(32) DEFAULT NULL,
    `EC2InstanceId` varchar(32) DEFAULT NULL,
    `ExternalCredentialProvider` varchar(256) DEFAULT NULL,
    `ExternalAddressProvider` varchar(256) DEFAULT NULL,
    `UserViaAPI` varchar(512) NOT NULL,
    `Color` varchar(32) DEFAULT NULL,
    `TabColor` varchar(32) DEFAULT NULL,
    `ConnectionFrameColor` varchar(32) DEFAULT NULL,
    `VaultOpenbaoMount` text,
    `VaultOpenbaoRole` text,
    `VaultOpenbaoSecretEngine` varchar(32) DEFAULT NULL,
    `UseRedirectionServerName` tinyint DEFAULT NULL,
    `RDGatewayAccessToken` longtext,
    `RDGatewayExternalCredentialProvider` varchar(256) DEFAULT NULL,
    `RDGatewayUserViaAPI` text,
    `NetworkConnectionType` varchar(32) DEFAULT NULL,
    `EnvironmentTags` varchar(1024) NOT NULL DEFAULT '',
    `VNCRedirectClipboard` tinyint DEFAULT NULL,
    `InheritColor` tinyint NOT NULL DEFAULT 0,
    `InheritTabColor` tinyint NOT NULL DEFAULT 0,
    `InheritConnectionFrameColor` tinyint NOT NULL DEFAULT 0,
    `InheritUseRedirectionServerName` tinyint NOT NULL DEFAULT 0,
    `InheritRDGatewayAccessToken` tinyint NOT NULL DEFAULT 0,
    `InheritNetworkConnectionType` tinyint NOT NULL DEFAULT 0,
    `InheritEnvironmentTags` tinyint NOT NULL DEFAULT 0,
    `InheritVNCRedirectClipboard` tinyint DEFAULT NULL,
    `UserFields` longtext,
    `InheritUserFields` tinyint NOT NULL DEFAULT 0,
    `UseEntraSso` tinyint DEFAULT NULL,
    `InheritUseEntraSso` tinyint NOT NULL DEFAULT 0,
    PRIMARY KEY (`ConstantID`),
    UNIQUE KEY `ID_UNIQUE` (`ID`),
    UNIQUE KEY `ConstantID_UNIQUE` (`ConstantID`)
) ENGINE=InnoDB AUTO_INCREMENT=3324 DEFAULT CHARSET=latin1;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Table structure for table `tblRoot`
--

/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!40101 SET character_set_client = utf8 */;
CREATE TABLE IF NOT EXISTS `tblRoot` (
    `Name` varchar(2048) NOT NULL,
    `Export` tinyint NOT NULL,
    `Protected` varchar(4048) NOT NULL,
    `ConfVersion` varchar(15) NOT NULL,
    `KdfAlgorithm` varchar(32) DEFAULT NULL,
    `KdfIterations` int DEFAULT NULL,
    `KdfSalt` varchar(64) DEFAULT NULL,
    `CipherMode` varchar(16) DEFAULT NULL
) ENGINE=InnoDB DEFAULT CHARSET=latin1;
/*!40101 SET character_set_client = @saved_cs_client */;

/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;
";
            }
            else
            {
                throw new Exception("Unknown database backend");
            }

            return sql;
        }
        
    }
}
