#nullable enable
using System.Data.Common;

namespace HuherkoRemote.Config.Sqlite
{
    /// <summary>An error that SQLite reported. The codes are listed at https://sqlite.org/rescode.html.</summary>
    public sealed class SqliteException : DbException
    {
        internal SqliteException(string message, int extendedErrorCode)
            : base($"SQLite Error {extendedErrorCode & 0xFF}: '{message}'.", extendedErrorCode & 0xFF)
        {
            SqliteExtendedErrorCode = extendedErrorCode;
        }

        public int SqliteErrorCode => SqliteExtendedErrorCode & 0xFF;

        public int SqliteExtendedErrorCode { get; }
    }
}
