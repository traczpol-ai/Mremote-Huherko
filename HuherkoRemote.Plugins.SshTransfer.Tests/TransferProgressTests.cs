using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

[TestFixture]
public class TransferProgressTests
{
    [TestCase(0UL, 0UL, 0)]
    [TestCase(10UL, 0UL, 0)]
    [TestCase(0UL, 100UL, 0)]
    [TestCase(1UL, 100UL, 1)]
    [TestCase(50UL, 100UL, 50)]
    [TestCase(99UL, 100UL, 99)]
    [TestCase(100UL, 100UL, 99)]
    [TestCase(101UL, 100UL, 99)]
    [TestCase(ulong.MaxValue, 1UL, 99)]
    [TestCase(5_000_000_000UL, 10_000_000_000UL, 50)]
    [TestCase(ulong.MaxValue / 2, ulong.MaxValue, 49)]
    [TestCase(ulong.MaxValue, ulong.MaxValue, 99)]
    public void ARunningTransferShowsFromZeroToNinetyNinePercent(ulong transferred, ulong total, int expected)
    {
        Assert.That(TransferProgress.WhileRunning(transferred, total), Is.EqualTo(expected));
    }
}
