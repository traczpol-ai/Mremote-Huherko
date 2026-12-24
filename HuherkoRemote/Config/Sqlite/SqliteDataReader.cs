#nullable enable
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace HuherkoRemote.Config.Sqlite
{
    /// <summary>Reads the rows of a query one after the other. The file stays locked for writing until it is disposed.</summary>
    public sealed class SqliteDataReader : IDisposable
    {
        private readonly SqliteCommand _command;
        private readonly StatementHandle _statement;
        private Stopwatch? _waiting;
        private bool _hasRow;
        private bool _finished;

        internal SqliteDataReader(SqliteCommand command, StatementHandle statement, Stopwatch waiting)
        {
            _command = command;
            _statement = statement;
            _waiting = waiting;
        }

        public object this[int column] => ReadValue(Existing(column), column);

        // Otherwise SQLite would start the query again after its last row.
        private StatementHandle Row => _hasRow ? _statement : throw new InvalidOperationException("The reader is not at a row.");

        public bool Read()
        {
            ObjectDisposedException.ThrowIf(_statement.IsClosed, this);
            if (_finished) return false;

            _hasRow = false;
            _hasRow = _command.Step(_statement, _waiting) == NativeSqlite.Row;
            _waiting = null;
            _finished = !_hasRow;
            return _hasRow;
        }

        public bool IsDBNull(int column) => NativeSqlite.sqlite3_column_type(Existing(column), column) == NativeSqlite.TypeNull;

        public string GetString(int column) => ReadText(NotNull(column), column);

        public int GetInt32(int column) => checked((int)NativeSqlite.sqlite3_column_int64(NotNull(column), column));

        public bool GetBoolean(int column) => NativeSqlite.sqlite3_column_int64(NotNull(column), column) != 0;

        public void Dispose()
        {
            _hasRow = false;
            _statement.Dispose();
        }

        internal static object ReadValue(StatementHandle statement, int column) =>
            NativeSqlite.sqlite3_column_type(statement, column) switch
            {
                NativeSqlite.TypeInteger => NativeSqlite.sqlite3_column_int64(statement, column),
                NativeSqlite.TypeFloat => NativeSqlite.sqlite3_column_double(statement, column),
                NativeSqlite.TypeText => ReadText(statement, column),
                NativeSqlite.TypeBlob => ReadBlob(statement, column),
                _ => DBNull.Value
            };

        private static string ReadText(StatementHandle statement, int column)
        {
            // The number of bytes is that of the UTF-8 text only after the text was asked for.
            IntPtr text = NativeSqlite.sqlite3_column_text(statement, column);
            if (text == IntPtr.Zero) throw new OutOfMemoryException("SQLite could not read a text.");
            return Encoding.UTF8.GetString(Copy(text, NativeSqlite.sqlite3_column_bytes(statement, column)));
        }

        private static byte[] ReadBlob(StatementHandle statement, int column)
        {
            // Null for an empty value.
            IntPtr blob = NativeSqlite.sqlite3_column_blob(statement, column);
            return blob == IntPtr.Zero ? [] : Copy(blob, NativeSqlite.sqlite3_column_bytes(statement, column));
        }

        private static byte[] Copy(IntPtr source, int length)
        {
            byte[] bytes = new byte[length];
            Marshal.Copy(source, bytes, 0, length);
            return bytes;
        }

        private StatementHandle Existing(int column)
        {
            StatementHandle row = Row;
            // For a column that does not exist, SQLite would only return NULL.
            if (column < 0 || column >= NativeSqlite.sqlite3_column_count(row)) throw new ArgumentOutOfRangeException(nameof(column));
            return row;
        }

        private StatementHandle NotNull(int column) =>
            IsDBNull(column) ? throw new InvalidOperationException($"The value in column {column} is NULL.") : _statement;
    }
}
