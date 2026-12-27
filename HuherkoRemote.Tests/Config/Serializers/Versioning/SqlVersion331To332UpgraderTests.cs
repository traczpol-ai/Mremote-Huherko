using System;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.Versioning;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.Versioning;

public class SqlVersion331To332UpgraderTests
{
    private static readonly MSSqlDatabaseConnector Connector = new("", "", "", "");

    [TestCase("3.3.1", true)]
    [TestCase("3.3.2", false)]
    [TestCase("3.4", false)]
    public void UpgradesOnlyEarlierVersions(string version, bool expected) =>
        Assert.That(new SqlVersion331To332Upgrader(Connector).CanUpgrade(new Version(version)), Is.EqualTo(expected));

    // So clients for 3.3.1 do not save to the database.
    [Test]
    public void TheEarlierUpgraderDoesNotTouchTheCurrentVersion() =>
        Assert.That(new SqlVersion33To331Upgrader(Connector).CanUpgrade(SqlDatabaseVersionVerifier.CurrentVersion), Is.False);
}
