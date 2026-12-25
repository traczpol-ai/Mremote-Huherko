#nullable enable
using System;
using System.Runtime.InteropServices;

namespace HuherkoRemote.Config.Sqlite
{
    /// <summary>The functions of the C interface of SQLite that the application uses, see https://sqlite.org/c3ref/funclist.html.</summary>
    internal static class NativeSqlite
    {
        private const string Library = "e_sqlite3";
        // The folder of the application only, so that no library of the current directory is loaded.
        private const DllImportSearchPath SearchPath = DllImportSearchPath.AssemblyDirectory;
        private const CallingConvention Convention = CallingConvention.Cdecl;

        internal const int Ok = 0;
        internal const int Busy = 5;
        internal const int Locked = 6;
        internal const int Row = 100;
        internal const int Done = 101;

        internal const int OpenReadWrite = 0x2;
        internal const int OpenCreate = 0x4;
        internal const int OpenFullMutex = 0x10000;
        internal const int OpenSharedCache = 0x20000;

        internal const int TypeInteger = 1;
        internal const int TypeFloat = 2;
        internal const int TypeText = 3;
        internal const int TypeBlob = 4;
        internal const int TypeNull = 5;

        /// <summary>Makes SQLite copy a bound value, because the array may move after the call.</summary>
        internal static readonly IntPtr Transient = new(-1);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern IntPtr sqlite3_libversion();

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_open_v2(byte[] fileName, out DatabaseHandle database, int flags, IntPtr vfs);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_close_v2(IntPtr database);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_extended_result_codes(DatabaseHandle database, int enable);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_extended_errcode(DatabaseHandle database);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern IntPtr sqlite3_errmsg(DatabaseHandle database);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern IntPtr sqlite3_errstr(int code);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_get_autocommit(DatabaseHandle database);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_changes(DatabaseHandle database);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_total_changes(DatabaseHandle database);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_prepare_v2(DatabaseHandle database, IntPtr sql, int length, out StatementHandle statement, out IntPtr tail);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_finalize(IntPtr statement);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_step(StatementHandle statement);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_reset(StatementHandle statement);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_bind_parameter_count(StatementHandle statement);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern IntPtr sqlite3_bind_parameter_name(StatementHandle statement, int index);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_bind_null(StatementHandle statement, int index);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_bind_int64(StatementHandle statement, int index, long value);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_bind_text(StatementHandle statement, int index, byte[] value, int length, IntPtr destructor);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_bind_blob(StatementHandle statement, int index, byte[] value, int length, IntPtr destructor);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_bind_zeroblob(StatementHandle statement, int index, int length);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_column_count(StatementHandle statement);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_column_type(StatementHandle statement, int column);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern long sqlite3_column_int64(StatementHandle statement, int column);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern double sqlite3_column_double(StatementHandle statement, int column);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern IntPtr sqlite3_column_text(StatementHandle statement, int column);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern IntPtr sqlite3_column_blob(StatementHandle statement, int column);

        [DllImport(Library, CallingConvention = Convention), DefaultDllImportSearchPaths(SearchPath)]
        internal static extern int sqlite3_column_bytes(StatementHandle statement, int column);
    }

    internal sealed class DatabaseHandle : SafeHandle
    {
        public DatabaseHandle() : base(IntPtr.Zero, true)
        {
        }

        public override bool IsInvalid => handle == IntPtr.Zero;

        // Unlike sqlite3_close, this closes the file later if a statement is still in use.
        protected override bool ReleaseHandle() => NativeSqlite.sqlite3_close_v2(handle) == NativeSqlite.Ok;
    }

    internal sealed class StatementHandle : SafeHandle
    {
        public StatementHandle() : base(IntPtr.Zero, true)
        {
        }

        public override bool IsInvalid => handle == IntPtr.Zero;

        protected override bool ReleaseHandle()
        {
            // The result repeats the error of the last step, which was reported then.
            _ = NativeSqlite.sqlite3_finalize(handle);
            return true;
        }
    }
}
