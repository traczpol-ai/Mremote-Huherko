using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.Config.Settings.Store;
using HuherkoRemote.Config.Sqlite;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Sqlite;

public class SqliteConnectionTests
{
    private const int BusyError = 5;
    private const int CantOpenError = 14;
    private const int ConstraintError = 19;
    private const int UniqueConstraintError = 2067;

    private string _file;

    [SetUp]
    public void SetUp()
    {
        _file = Path.Combine(Path.GetTempPath(), $"huherko_sqlite_ż_{Guid.NewGuid()}.db");
        using SqliteConnection connection = Open();
        Execute(connection, "PRAGMA journal_mode = WAL; CREATE TABLE data (id INTEGER PRIMARY KEY, value UNIQUE);");
    }

    // Also proves that every connection released its file.
    [TearDown]
    public void TearDown()
    {
        foreach (string suffix in new[] { "", "-wal", "-shm" }) File.Delete(_file + suffix);
    }

    [Test]
    public void TheLibraryIsNotOlderThanTheOneOfEarlierVersions() =>
        Assert.That(SqliteConnection.LibraryVersion, Is.GreaterThanOrEqualTo(new Version(3, 55, 0)));

    private static readonly object[] Values =
    [
        "", "Zażółć 🔑", "a\0b", "it's; -- @value", 0L, long.MinValue, long.MaxValue, DBNull.Value, new byte[] { 0, 255, 1 }, Array.Empty<byte>()
    ];

    [TestCaseSource(nameof(Values))]
    public void ValuesStayTheSame(object value)
    {
        using SqliteConnection connection = Open();
        Insert(connection, value);
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM data;";

        Assert.That(command.ExecuteScalar(), Is.EqualTo(value));
        using SqliteDataReader reader = command.ExecuteReader();
        Assert.That(reader.Read(), Is.True);
        Assert.That(reader[0], Is.EqualTo(value));
        Assert.That(reader.IsDBNull(0), Is.EqualTo(value is DBNull));
        Assert.That(reader.Read(), Is.False);
        Assert.That(reader.Read(), Is.False);
    }

    [Test]
    public void AMissingValueIsReported()
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "INSERT INTO data (value) VALUES (@value);";

        Assert.Throws<InvalidOperationException>(() => command.ExecuteNonQuery());
        command.Parameters.AddWithValue("@value", null);
        Assert.Throws<InvalidOperationException>(() => command.ExecuteNonQuery());
        Assert.That(Count(connection), Is.Zero);
    }

    [Test]
    public void ReadingNullAsAValueIsReported()
    {
        using SqliteConnection connection = Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT NULL;";
        using SqliteDataReader reader = command.ExecuteReader();

        Assert.Throws<InvalidOperationException>(() => reader.GetString(0));
        reader.Read();
        Assert.Throws<InvalidOperationException>(() => reader.GetString(0));
        Assert.Throws<InvalidOperationException>(() => reader.GetInt32(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => reader.IsDBNull(1));
    }

    [Test]
    public void TheNumberOfChangedRowsCoversAllStatements()
    {
        using SqliteConnection connection = Open();

        Assert.That(Execute(connection, "INSERT INTO data (value) VALUES (1), (2); SELECT * FROM data; INSERT INTO data (value) VALUES (3); -- end"), Is.EqualTo(3));
        Assert.That(Execute(connection, "UPDATE data SET value = 4 WHERE value = 9;"), Is.Zero);
        Assert.That(Execute(connection, "CREATE TABLE other (id);"), Is.Zero);
    }

    [Test]
    public void ErrorsHaveTheCodeAndTheMessageOfSqlite()
    {
        using SqliteConnection connection = Open();
        Insert(connection, "same");

        SqliteException error = Assert.Throws<SqliteException>(() => Insert(connection, "same"));

        Assert.That(error.SqliteErrorCode, Is.EqualTo(ConstraintError));
        Assert.That(error.SqliteExtendedErrorCode, Is.EqualTo(UniqueConstraintError));
        Assert.That(error.Message, Is.EqualTo("SQLite Error 19: 'UNIQUE constraint failed: data.value'."));
        Assert.That(Assert.Throws<SqliteException>(() => Execute(connection, "SELECT * FROM missing;")).Message, Does.Contain("no such table: missing"));
    }

    [Test]
    public void AMissingFileIsOnlyCreatedOnRequest()
    {
        using SqliteConnection connection = new(_file + ".missing", SqliteOpenMode.ReadWrite);

        Assert.That(Assert.Throws<SqliteException>(connection.Open).SqliteErrorCode, Is.EqualTo(CantOpenError));
        Assert.That(File.Exists(_file + ".missing"), Is.False);
    }

    [Test]
    public void AKeyIsRefusedInsteadOfStoringPlainText()
    {
        using SqliteSettingsStore store = new(_file + ".encrypted", "00112233");

        Assert.Throws<InvalidOperationException>(store.Initialize);
        Assert.That(File.Exists(_file + ".encrypted"), Is.False);
    }

    [Test]
    public void ATransactionIsKeptOnlyAfterItsCommit()
    {
        using SqliteConnection connection = Open();
        using (SqliteTransaction transaction = connection.BeginTransaction())
        {
            Assert.Throws<InvalidOperationException>(() => Execute(connection, "DELETE FROM data;"));
            Insert(connection, "lost", transaction);
        }

        Assert.That(Count(connection), Is.Zero);

        using (SqliteTransaction transaction = connection.BeginTransaction())
        {
            Insert(connection, "kept", transaction);
            transaction.Commit();
        }

        using SqliteConnection other = Open();
        Assert.That(Count(other), Is.EqualTo(1));
    }

    [Test]
    public void AWriterWaitsForTheLockOfAnotherConnection([Values] bool sharedCache)
    {
        using SqliteConnection first = Open(sharedCache);
        using SqliteConnection second = Open(sharedCache);
        SqliteTransaction transaction = first.BeginTransaction();
        Insert(first, "first", transaction);

        Task writer = Task.Run(() => Insert(second, "second"));
        Assert.That(writer.Wait(500), Is.False);
        transaction.Commit();

        Assert.That(writer.Wait(TimeSpan.FromSeconds(20)), Is.True);
        Assert.That(Count(first), Is.EqualTo(2));
    }

    [Test]
    public void ALockThatStaysIsReported()
    {
        using SqliteConnection first = Open();
        using SqliteConnection second = Open();
        using SqliteTransaction transaction = first.BeginTransaction();
        using SqliteCommand command = second.CreateCommand();
        command.CommandText = "INSERT INTO data (value) VALUES (1);";
        command.Timeout = TimeSpan.FromMilliseconds(300);

        Assert.That(Assert.Throws<SqliteException>(() => command.ExecuteNonQuery()).SqliteErrorCode, Is.EqualTo(BusyError));
    }

    [Test]
    public void ThreadsCanShareAConnection()
    {
        using SqliteConnection connection = Open();
        int changed = 0;

        Parallel.For(0, 200, number =>
        {
            Interlocked.Add(ref changed, Insert(connection, (long)number));
            Assert.That(Count(connection), Is.Positive);
        });

        Assert.That(changed, Is.EqualTo(200));
        Assert.That(Count(connection), Is.EqualTo(200));
    }

    [Test]
    public void ConnectionsCanWriteAtTheSameTime()
    {
        Task[] writers = Enumerable.Range(0, 4).Select(writer => Task.Run(() =>
        {
            using SqliteConnection connection = Open();
            for (int number = 0; number < 25; number++) Insert(connection, $"{writer}-{number}");
        })).ToArray();
        Task.WaitAll(writers);

        using SqliteConnection connection = Open();
        Assert.That(Count(connection), Is.EqualTo(100));
    }

    private SqliteConnection Open(bool sharedCache = false)
    {
        SqliteConnection connection = new(_file, sharedCache: sharedCache);
        connection.Open();
        return connection;
    }

    private static int Execute(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteNonQuery();
    }

    private static int Insert(SqliteConnection connection, object value, SqliteTransaction transaction = null)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO data (value) VALUES (@value);";
        command.Parameters.AddWithValue("@value", value);
        return command.ExecuteNonQuery();
    }

    private static long Count(SqliteConnection connection)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM data;";
        return (long)command.ExecuteScalar()!;
    }
}
