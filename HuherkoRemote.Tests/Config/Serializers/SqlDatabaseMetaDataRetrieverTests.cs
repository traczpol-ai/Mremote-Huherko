using System;
using System.Collections.Generic;
using System.Linq;
using System.Data.Common;
using System.Threading.Tasks;
using MySql.Data.MySqlClient;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Tests.TestHelpers;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers;

/// <summary>
/// Regression cover for the table lookup that decides whether Huherko Remote's tables already exist.
/// Getting this wrong is destructive: a false "missing" answer makes the retriever re-initialize
/// the schema, which in earlier versions dropped tblCons/tblRoot/tblUpdate and with them the user's connections.
/// </summary>
public class SqlDatabaseMetaDataRetrieverTests
{
    // On SQL Server the database name is table_catalog; table_schema holds the schema (dbo).
    // Matching table_schema against the database name never matched, so every load re-initialized
    // the schema and wiped the stored connections. See issue #3498.
    [Test]
    public void SqlServerLookupMatchesTheDatabaseOnCatalogNotSchema()
    {
        string query = SqlDatabaseMetaDataRetriever.BuildTableExistsQuery(
            new MSSqlDatabaseConnector("localhost", "someCatalog", "user", "password"));

        Assert.That(query, Does.Contain("table_catalog = @DatabaseName"));
        Assert.That(query, Does.Not.Contain("table_schema = @DatabaseName"));
    }

    // Without pinning the schema, a same-named table in another schema (audit.tblRoot) would be
    // mistaken for ours, skipping initialization and leaving the unqualified reads to fail.
    [Test]
    public void SqlServerLookupIsPinnedToTheSchemaWeCreate()
    {
        string query = SqlDatabaseMetaDataRetriever.BuildTableExistsQuery(
            new MSSqlDatabaseConnector("localhost", "someCatalog", "user", "password"));

        Assert.That(query, Does.Contain("table_schema = 'dbo'"));
    }

    // MySQL is the mirror image: table_schema is the database name and table_catalog is the
    // constant 'def', so matching the catalog there would never work.
    [Test]
    public void MySqlLookupMatchesTheDatabaseOnSchema()
    {
        string query = SqlDatabaseMetaDataRetriever.BuildTableExistsQuery(
            new MySqlDatabaseConnector("localhost", "someDatabase", "user", "password"));

        Assert.That(query, Does.Contain("table_schema = @DatabaseName"));
        Assert.That(query, Does.Not.Contain("table_catalog"));
    }

    // With the Database field left blank the server falls back to the login's default
    // database, so the setting names a database the connection is not in. Comparing against
    // it never matches, the table check reports our tables as missing, and the initializer
    // drops and recreates them - destroying the connections stored there.
    [Test]
    public void DatabaseNameComesFromTheOpenConnection()
    {
        var connector = new StubDatabaseConnector("TheDatabaseWeActuallyLandedIn");

        string resolved = SqlDatabaseMetaDataRetriever.ResolveDatabaseName(connector);

        Assert.That(resolved, Is.EqualTo("TheDatabaseWeActuallyLandedIn"));
    }

    [Test]
    public void DatabaseNameFallsBackToTheSettingWhenTheConnectionReportsNone()
    {
        HuherkoRemote.Properties.OptionsDBsPage.Default.SQLDatabaseName = "FromSettings";
        var connector = new StubDatabaseConnector(string.Empty);

        string resolved = SqlDatabaseMetaDataRetriever.ResolveDatabaseName(connector);

        Assert.That(resolved, Is.EqualTo("FromSettings"));
    }

    private sealed class StubDatabaseConnector(string database) : IDatabaseConnector
    {
        private readonly MySqlConnection _connection = new($"Server=unused;Database={database};");

        public DbConnection DbConnection() => _connection;
        public List<string> Commands { get; } = [];
        public DbCommand DbCommand(string dbCommand)
        {
            Commands.Add(dbCommand);
            MySqlCommand command = _connection.CreateCommand();
            command.CommandText = dbCommand;
            return command;
        }
        public bool IsConnected => false;
        public void Connect() { }
        public Task ConnectAsync() => Task.CompletedTask;
        public void Disconnect() { }
        public void AssociateItemToThisConnector(DbCommand dbCommand) { }
        public void Dispose() => _connection.Dispose();
    }

    [Test]
    public void AnErrorWhileLookingForTheTablesIsNotTakenForAnEmptyDatabase()
    {
        // The connection is closed, so every command fails.
        var connector = new StubDatabaseConnector("someDatabase");

        Assert.Catch<Exception>(() => new SqlDatabaseMetaDataRetriever().GetDatabaseMetaData(connector));

        Assert.That(connector.Commands, Has.Count.EqualTo(1));
        Assert.That(connector.Commands[0], Does.Contain("information_schema"));
    }

    [Test]
    public void TheTablesHaveAColumnForEveryProperty()
    {
        var renamed = new Dictionary<string, string>
        {
            ["UseConsoleSession"] = "ConnectToConsole", ["RDPStartProgram"] = "StartProgram", ["RDPStartProgramWorkDir"] = "StartProgramWorkDir"
        };
        List<string> columns = ConnectionInfoSamples.Properties.Select(p => renamed.GetValueOrDefault(p.Name, p.Name))
            .Concat(ConnectionInfoSamples.InheritanceFlags.Select(p => "Inherit" + p.Name)).ToList();
        string sqlServer = SqlDatabaseMetaDataRetriever.CreateTablesSql(new MSSqlDatabaseConnector("localhost", "someCatalog", "user", "password"));
        string mySql = SqlDatabaseMetaDataRetriever.CreateTablesSql(new MySqlDatabaseConnector("localhost", "someDatabase", "user", "password"));

        Assert.That(columns.Where(column => !sqlServer.Contains($"[{column}] ")), Is.Empty);
        Assert.That(columns.Where(column => !mySql.Contains($"`{column}` ")), Is.Empty);
    }

    [Test]
    public void TheTablesAreCreatedWithoutDeletingAny()
    {
        IDatabaseConnector[] connectors =
        [
            new MSSqlDatabaseConnector("localhost", "someCatalog", "user", "password"),
            new MySqlDatabaseConnector("localhost", "someDatabase", "user", "password")
        ];

        foreach (IDatabaseConnector connector in connectors)
        {
            string sql = SqlDatabaseMetaDataRetriever.CreateTablesSql(connector);
            Assert.That(sql, Does.Not.Contain("DROP").IgnoreCase);
            // Last, because it says that all are there.
            Assert.That(sql.LastIndexOf("CREATE TABLE", StringComparison.Ordinal), Is.EqualTo(sql.IndexOf("CREATE TABLE", sql.IndexOf("ConstantID", StringComparison.Ordinal), StringComparison.Ordinal)));
            Assert.That(sql[sql.LastIndexOf("CREATE TABLE", StringComparison.Ordinal)..], Does.Contain("tblRoot"));
        }
    }

    [Test]
    public void BothLookupsFilterByTableName()
    {
        string sqlServerQuery = SqlDatabaseMetaDataRetriever.BuildTableExistsQuery(
            new MSSqlDatabaseConnector("localhost", "someCatalog", "user", "password"));
        string mySqlQuery = SqlDatabaseMetaDataRetriever.BuildTableExistsQuery(
            new MySqlDatabaseConnector("localhost", "someDatabase", "user", "password"));

        Assert.That(sqlServerQuery, Does.Contain("table_name = @TableName"));
        Assert.That(mySqlQuery, Does.Contain("table_name = @TableName"));
    }
}
