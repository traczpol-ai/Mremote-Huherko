#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HuherkoRemote.Config.Sqlite
{
    public sealed class SqliteParameters
    {
        private readonly Dictionary<string, object?> _values = new(StringComparer.Ordinal);

        /// <param name="name">The name with its prefix, for example @id.</param>
        /// <param name="value">A string, number, bool or byte array, or DBNull.</param>
        public void AddWithValue(string name, object? value) => _values.Add(name, value);

        internal void Bind(DatabaseHandle database, StatementHandle statement)
        {
            int count = NativeSqlite.sqlite3_bind_parameter_count(statement);
            for (int index = 1; index <= count; index++)
            {
                string? name = Marshal.PtrToStringUTF8(NativeSqlite.sqlite3_bind_parameter_name(statement, index));
                if (name == null || !_values.TryGetValue(name, out object? value) || value == null)
                    throw new InvalidOperationException($"The SQL command needs a value for the parameter {name ?? "?"}.");
                SqliteConnection.Check(database, Bind(statement, index, value));
            }
        }

        private static int Bind(StatementHandle statement, int index, object value)
        {
            switch (value)
            {
                case DBNull:
                    return NativeSqlite.sqlite3_bind_null(statement, index);
                case string text:
                    // The terminator keeps the array from being empty, which SQLite would take for NULL.
                    byte[] bytes = Encoding.UTF8.GetBytes(text + '\0');
                    return NativeSqlite.sqlite3_bind_text(statement, index, bytes, bytes.Length - 1, NativeSqlite.Transient);
                case byte[] { Length: 0 }:
                    return NativeSqlite.sqlite3_bind_zeroblob(statement, index, 0);
                case byte[] blob:
                    return NativeSqlite.sqlite3_bind_blob(statement, index, blob, blob.Length, NativeSqlite.Transient);
                case bool flag:
                    return NativeSqlite.sqlite3_bind_int64(statement, index, flag ? 1 : 0);
                case int number:
                    return NativeSqlite.sqlite3_bind_int64(statement, index, number);
                case long number:
                    return NativeSqlite.sqlite3_bind_int64(statement, index, number);
                default:
                    throw new NotSupportedException($"Values of the type {value.GetType()} cannot be stored in SQLite.");
            }
        }
    }

    /// <summary>One or more SQL statements with parameters.</summary>
    public sealed class SqliteCommand : IDisposable
    {
        /// <summary>
        /// How long a statement is repeated while another connection has the database locked. This also covers locks
        /// between connections with a shared cache, for which SQLite ignores PRAGMA busy_timeout.
        /// </summary>
        private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(100);

        private readonly SqliteConnection _connection;

        internal SqliteCommand(SqliteConnection connection)
        {
            _connection = connection;
        }

        public string CommandText { get; set; } = string.Empty;

        public SqliteParameters Parameters { get; } = new();

        /// <summary>Has to be set while the connection has a transaction, so that no other thread gets into it by accident.</summary>
        public SqliteTransaction? Transaction { get; set; }

        internal TimeSpan Timeout { get; set; } = DefaultTimeout;

        /// <summary>Runs all statements.</summary>
        /// <returns>The number of rows that INSERT, UPDATE and DELETE changed.</returns>
        public int ExecuteNonQuery()
        {
            int changes = 0;
            Execute((statement, waiting) =>
            {
                changes += RunToEnd(statement, waiting);
                return true;
            });
            return changes;
        }

        /// <summary>Runs all statements.</summary>
        /// <returns>The first value of the first row, DBNull for NULL, or null if there was no row.</returns>
        public object? ExecuteScalar()
        {
            object? value = null;
            bool found = false;
            Execute((statement, waiting) =>
            {
                if (found || NativeSqlite.sqlite3_column_count(statement) == 0)
                {
                    RunToEnd(statement, waiting);
                    return true;
                }

                found = true;
                if (Step(statement, waiting) != NativeSqlite.Row) return true;
                value = SqliteDataReader.ReadValue(statement, 0);
                while (Step(statement, null) == NativeSqlite.Row)
                {
                    // A statement that also writes is complete only after its last row.
                }

                return true;
            });
            return value;
        }

        /// <summary>Runs the statements up to the one that returns rows, which has to be the last one.</summary>
        public SqliteDataReader ExecuteReader()
        {
            SqliteDataReader? reader = null;
            try
            {
                Execute((statement, waiting) =>
                {
                    if (reader != null) throw new InvalidOperationException("Only the last SQL statement can return rows.");
                    if (NativeSqlite.sqlite3_column_count(statement) == 0)
                    {
                        RunToEnd(statement, waiting);
                        return true;
                    }

                    reader = new SqliteDataReader(this, statement, waiting);
                    return false;
                });
                return reader ?? throw new InvalidOperationException("The SQL command returns no rows.");
            }
            catch
            {
                reader?.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            // The statements are released after each execution, or by the reader.
        }

        /// <summary>Steps to the next row.</summary>
        /// <param name="waiting">
        /// The time since the first attempt, or null if a row was returned before: starting again would return it twice.
        /// </param>
        internal int Step(StatementHandle statement, Stopwatch? waiting)
        {
            while (true)
            {
                lock (_connection.Gate)
                {
                    int result = NativeSqlite.sqlite3_step(statement);
                    if (!MustWait(result, waiting))
                    {
                        SqliteConnection.Check(_connection.Database, result);
                        return result;
                    }

                    _ = NativeSqlite.sqlite3_reset(statement);
                }

                Thread.Sleep(RetryDelay);
            }
        }

        private bool MustWait(int result, Stopwatch? waiting) =>
            waiting != null && (result & 0xFF) is NativeSqlite.Busy or NativeSqlite.Locked && waiting.Elapsed < Timeout;

        private int RunToEnd(StatementHandle statement, Stopwatch waiting)
        {
            while (true)
            {
                lock (_connection.Gate)
                {
                    DatabaseHandle database = _connection.Database;
                    int before = NativeSqlite.sqlite3_total_changes(database);
                    bool returnedRow = false;
                    int result;
                    while ((result = NativeSqlite.sqlite3_step(statement)) == NativeSqlite.Row) returnedRow = true;
                    if (!MustWait(result, returnedRow ? null : waiting))
                    {
                        SqliteConnection.Check(database, result);
                        // sqlite3_changes keeps its value over statements that change nothing.
                        return NativeSqlite.sqlite3_total_changes(database) == before ? 0 : NativeSqlite.sqlite3_changes(database);
                    }

                    _ = NativeSqlite.sqlite3_reset(statement);
                }

                Thread.Sleep(RetryDelay);
            }
        }

        /// <param name="run">Runs a statement and returns whether it is no longer needed.</param>
        private void Execute(Func<StatementHandle, Stopwatch, bool> run)
        {
            if (_connection.Transaction != Transaction)
                throw new InvalidOperationException("The SQLite connection has a transaction that this command does not belong to.");
            // SQLite would silently leave out what follows.
            if (CommandText.Contains('\0')) throw new InvalidOperationException("The SQL command contains a null character.");

            IntPtr sql = Marshal.StringToCoTaskMemUTF8(CommandText);
            try
            {
                IntPtr next = sql;
                while (Marshal.ReadByte(next) != 0)
                {
                    Stopwatch waiting = Stopwatch.StartNew();
                    StatementHandle statement = Prepare(next, waiting, out next);
                    bool finished = true;
                    try
                    {
                        // Comments and white space after the last statement.
                        if (statement.IsInvalid) continue;
                        Parameters.Bind(_connection.Database, statement);
                        finished = run(statement, waiting);
                    }
                    finally
                    {
                        if (finished) statement.Dispose();
                    }
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(sql);
            }
        }

        private StatementHandle Prepare(IntPtr sql, Stopwatch waiting, out IntPtr next)
        {
            while (true)
            {
                lock (_connection.Gate)
                {
                    int result = NativeSqlite.sqlite3_prepare_v2(_connection.Database, sql, -1, out StatementHandle statement, out next);
                    if (result == NativeSqlite.Ok) return statement;
                    statement.Dispose();
                    if (!MustWait(result, waiting)) SqliteConnection.Check(_connection.Database, result);
                }

                Thread.Sleep(RetryDelay);
            }
        }
    }
}
