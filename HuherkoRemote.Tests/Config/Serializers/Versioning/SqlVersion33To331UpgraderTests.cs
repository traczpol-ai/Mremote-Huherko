using System;
using System.Linq;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.Versioning;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.Versioning;

public class SqlVersion33To331UpgraderTests
{
    private static readonly MSSqlDatabaseConnector Connector = new("", "", "", "");

    [TestCase("3.3", true)]
    [TestCase("3.3.1", false)]
    [TestCase("3.4", false)]
    public void UpgradesOnlyEarlierVersions(string version, bool expected) =>
        Assert.That(new SqlVersion33To331Upgrader(Connector).CanUpgrade(new Version(version)), Is.EqualTo(expected));

    // Clients for 3.3 have these upgraders. If none of them takes the version, they do not save to the database.
    [Test]
    public void EarlierUpgradersDoNotTouchTheCurrentVersion()
    {
        IVersionUpgrader[] earlier =
        [
            new SqlVersion22To23Upgrader(Connector), new SqlVersion23To24Upgrader(Connector), new SqlVersion24To25Upgrader(Connector),
            new SqlVersion25To26Upgrader(Connector), new SqlVersion26To27Upgrader(Connector), new SqlVersion27To28Upgrader(Connector),
            new SqlVersion28To29Upgrader(Connector), new SqlVersion29To30Upgrader(Connector), new SqlVersion30To31Upgrader(Connector),
            new SqlVersion31To32Upgrader(Connector), new SqlVersion32To33Upgrader(Connector)
        ];

        Assert.That(earlier.Any(upgrader => upgrader.CanUpgrade(SqlDatabaseVersionVerifier.CurrentVersion)), Is.False);
    }
}
