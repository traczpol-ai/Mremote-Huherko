using System;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.Versioning;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.Versioning;

public class SqlVersion332To333UpgraderTests
{
    private static readonly MSSqlDatabaseConnector Connector = new("", "", "", "");

    [TestCase("3.3.2", true)]
    [TestCase("3.3.2.1", true)]
    [TestCase("3.3.3", false)]
    [TestCase("3.3.3.1", false)]
    [TestCase("3.4", false)]
    public void UpgradesOnlyEarlierVersions(string version, bool expected) =>
        Assert.That(new SqlVersion332To333Upgrader(Connector).CanUpgrade(new Version(version)), Is.EqualTo(expected));

    // Otherwise clients for 3.3.2 would save to the database, and the fields would be lost.
    [Test]
    public void TheEarlierUpgraderDoesNotTouchTheCurrentVersion() =>
        Assert.That(new SqlVersion331To332Upgrader(Connector).CanUpgrade(SqlDatabaseVersionVerifier.CurrentVersion), Is.False);
}
