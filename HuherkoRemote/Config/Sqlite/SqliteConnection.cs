#nullable enable
using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HuherkoRemote.Config.Sqlite
{
    public enum SqliteOpenMode
    {
        ReadWriteCreate,
        ReadWrite
    }

    /// <summary>
    /// A connection to a SQLite database file. Closing it releases the file at once: there is no pool.
    /// Several threads can use one connection, but only one of them can have a transaction.
    /// </summary>
    public sealed class SqliteConnection : IDisposable
    {
        private readonly string _path;
        private readonly SqliteOpenMode _mode;
        private readonly bool _sharedCache;
        private readonly bool _hasPassword;
        private DatabaseHandle? _database;

        /// <param name="path">Path of the database file.</param>
        /// <param name="mode">Whether a missing file is created.</param>
        /// <param name="sharedCache">Whether connections of this process to the same file share their cache.</param>
        /// <param name="password">For databases encrypted by SQLite itself, which the library of the application cannot open.</param>
        public SqliteConnection(string path, SqliteOpenMode mode = SqliteOpenMode.ReadWriteCreate, bool sharedCache = false, string? password = null)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
            if (path.Contains('\0')) throw new ArgumentException("The path contains a null character.", nameof(path));
            _mode = mode;
            _sharedCache = sharedCache;
            _hasPassword = !string.IsNullOrEmpty(password);
        }

        /// <summary>The version of the native library.</summary>
        public static Version LibraryVersion => Version.Parse(Marshal.PtrToStringUTF8(NativeSqlite.sqlite3_libversion())!);

        internal DatabaseHandle Database => _database ?? throw new InvalidOperationException("The SQLite connection is not open.");

        /// <summary>
        /// Held for each step of a statement, because SQLite keeps the last error and the number of changed rows per connection.
        /// </summary>
        internal Lock Gate { get; } = new();

        internal SqliteTransaction? Transaction { get; set; }

        public void Open()
        {
            if (_database != null) throw new InvalidOperationException("The SQLite connection is open already.");
            // Without this check the data would be written in plain text although a password was given.
            if (_hasPassword) throw new InvalidOperationException("The SQLite library of this application does not support encrypted databases.");

            int flags = NativeSqlite.OpenReadWrite | NativeSqlite.OpenFullMutex;
            if (_mode == SqliteOpenMode.ReadWriteCreate) flags |= NativeSqlite.OpenCreate;
            if (_sharedCache) flags |= NativeSqlite.OpenSharedCache;

            int result = NativeSqlite.sqlite3_open_v2(Encoding.UTF8.GetBytes(_path + '\0'), out DatabaseHandle database, flags, IntPtr.Zero);
            try
            {
                Check(database, result);
                Check(database, NativeSqlite.sqlite3_extended_result_codes(database, 1));
            }
            catch
            {
                database.Dispose();
                throw;
            }

            _database = database;
        }

        public SqliteCommand CreateCommand() => new(this);

        /// <summary>Begins a transaction that takes the write lock at once, so that it cannot fail for it in the middle.</summary>
        public SqliteTransaction BeginTransaction() => new(this);

        public void Dispose()
        {
            _database?.Dispose();
            _database = null;
        }

        internal static void Check(DatabaseHandle database, int result)
        {
            if (result is NativeSqlite.Ok or NativeSqlite.Row or NativeSqlite.Done) return;

            // SQLite has no message of its own if it could not even allocate the connection.
            bool hasMessage = !database.IsInvalid && NativeSqlite.sqlite3_extended_errcode(database) == result;
            IntPtr message = hasMessage ? NativeSqlite.sqlite3_errmsg(database) : NativeSqlite.sqlite3_errstr(result);
            throw new SqliteException(Marshal.PtrToStringUTF8(message) ?? "unknown error", result);
        }
    }

    /// <summary>A transaction that is rolled back when it is disposed without a commit.</summary>
    public sealed class SqliteTransaction : IDisposable
    {
        private readonly SqliteConnection _connection;
        private bool _completed;

        internal SqliteTransaction(SqliteConnection connection)
        {
            _connection = connection;
            lock (connection.Gate)
            {
                if (connection.Transaction != null) throw new InvalidOperationException("The SQLite connection has a transaction already.");
                connection.Transaction = this;
            }

            try
            {
                Execute("BEGIN IMMEDIATE;");
            }
            catch
            {
                connection.Transaction = null;
                throw;
            }
        }

        public void Commit()
        {
            if (_completed) throw new InvalidOperationException("The transaction is completed already.");
            Execute("COMMIT;");
            Complete();
        }

        public void Dispose()
        {
            if (_completed) return;
            try
            {
                // After some errors, such as a full disk, SQLite has rolled back already.
                if (NativeSqlite.sqlite3_get_autocommit(_connection.Database) == 0) Execute("ROLLBACK;");
            }
            finally
            {
                Complete();
            }
        }

        private void Complete()
        {
            _completed = true;
            _connection.Transaction = null;
        }

        private void Execute(string sql)
        {
            using SqliteCommand command = _connection.CreateCommand();
            command.Transaction = this;
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }
}
