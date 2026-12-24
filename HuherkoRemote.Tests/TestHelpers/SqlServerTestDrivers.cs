using System;
using System.Collections.Generic;
using System.Linq;
using HuherkoRemote.Config.DatabaseConnectors;
using NUnit.Framework;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>The ODBC drivers for SQL Server on this computer: the tests run once with each of them.</summary>
internal static class SqlServerTestDrivers
{
    /// <summary>The supported drivers that are installed, or one empty name, with which the tests are ignored.</summary>
    public static IEnumerable<string> Installed =>
        SqlServerOdbcDriver.Names.Where(SqlServerOdbcDriver.IsRegistered).DefaultIfEmpty("");

    /// <summary>Makes the application use only this driver until the result is disposed.</summary>
    public static IDisposable Use(string driver)
    {
        if (driver.Length == 0)
            Assert.Ignore("No ODBC driver for SQL Server is installed.");

        Func<string, bool> previous = SqlServerOdbcDriver.IsInstalled;
        SqlServerOdbcDriver.IsInstalled = name => name == driver;
        return new Restore(previous);
    }

    private sealed class Restore(Func<string, bool> previous) : IDisposable
    {
        public void Dispose() => SqlServerOdbcDriver.IsInstalled = previous;
    }
}
