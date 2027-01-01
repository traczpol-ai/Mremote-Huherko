using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Config.DatabaseConnectors
{
    /// <summary>
    /// The ODBC driver for Microsoft SQL Server. It comes under a license of Microsoft that does not fit the GPL,
    /// so it is neither part of the application nor downloaded by it: the user installs it from Microsoft.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlServerOdbcDriver
    {
        internal const string DownloadUrl = "https://learn.microsoft.com/sql/connect/odbc/download-odbc-driver-for-sql-server";

        /// <summary>The supported drivers, the preferred one first.</summary>
        internal static readonly string[] Names = ["ODBC Driver 18 for SQL Server", "ODBC Driver 17 for SQL Server"];

        /// <summary>Whether a driver of this name is installed. Replaced by tests.</summary>
        internal static Func<string, bool> IsInstalled { get; set; } = IsRegistered;

        /// <summary>The driver to use, or null when none of the supported ones is installed.</summary>
        internal static string? Find() => Names.FirstOrDefault(name => IsInstalled(name));

        /// <summary>The version of the driver that is used, or null if it cannot be told.</summary>
        internal static Version? FindVersion()
        {
            try
            {
                using RegistryKey? key = Registry.LocalMachine.OpenSubKey($@"SOFTWARE\ODBC\ODBCINST.INI\{Find()}");
                string? path = key?.GetValue("Driver") as string;
                return path != null && File.Exists(path) && Version.TryParse(FileVersionInfo.GetVersionInfo(path).ProductVersion, out Version? version) ? version : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
            {
                return null;
            }
        }

        // Read from the view of this process: a driver only for 32-bit programs cannot be used.
        internal static bool IsRegistered(string name)
        {
            using RegistryKey? drivers = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ODBC\ODBCINST.INI\ODBC Drivers");
            return string.Equals(drivers?.GetValue(name) as string, "Installed", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>No supported ODBC driver for Microsoft SQL Server can be used. The message says where to get it.</summary>
    [SupportedOSPlatform("windows")]
    public class SqlServerOdbcDriverMissingException(Exception? innerException = null)
        : Exception(string.Format(Language.SqlServerOdbcDriverMissing, SqlServerOdbcDriver.DownloadUrl), innerException);
}
