using System;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.Versioning;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.Versioning;

public class SqlVersion334To335UpgraderTests
{
    private static readonly MSSqlDatabaseConnector Connector = new("", "", "", "");

    [TestCase("3.3.4", true)]
    [TestCase("3.3.4.1", true)]
    [TestCase("3.3.5", false)]
    [TestCase("3.3.5.1", false)]
    [TestCase("3.4", false)]
    public void UpgradesOnlyEarlierVersions(string version, bool expected) =>
        Assert.That(new SqlVersion334To335Upgrader(Connector).CanUpgrade(new Version(version)), Is.EqualTo(expected));

    // Otherwise clients for 3.3.4 would save to the database, and the list would not fit its mark any more.
    [Test]
    public void TheEarlierUpgraderDoesNotTouchTheCurrentVersion() =>
        Assert.That(new SqlVersion333To334Upgrader(Connector).CanUpgrade(SqlDatabaseVersionVerifier.CurrentVersion), Is.False);
}
