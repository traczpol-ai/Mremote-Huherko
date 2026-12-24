using System;
using System.Threading;
using NUnit.Framework;

namespace HuherkoRemote.Plugins.SshTransfer.Tests;

/// <summary>The limits of a silent upload.</summary>
[TestFixture]
public class TransferWatchTests
{
    private const long Gibibyte = 1024L * 1024 * 1024;

    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(10);

    private static void LetTimePass() => Assert.That(SpinWait.SpinUntil(() => false, Short * 3), Is.False);

    [Test]
    public void TheLimitsHaveTheAgreedValues()
    {
        Assert.That(TransferLimits.KeepAliveInterval, Is.EqualTo(TimeSpan.FromSeconds(15)));
        Assert.That(TransferLimits.SendingIdle, Is.EqualTo(TimeSpan.FromMinutes(2)));
    }

    [TestCase(0L, 5)]
    [TestCase(Gibibyte, 7)]
    [TestCase(10 * Gibibyte, 25)]
    public void TheConfirmationLimitGrowsWithTheFile(long length, int minutes) =>
        Assert.That(TransferLimits.Confirmation(length), Is.EqualTo(TimeSpan.FromMinutes(minutes)));

    [Test]
    public void TheConfirmationLimitOfAHugeFileIsStillAValidTimeout() =>
        Assert.That(TransferLimits.Confirmation(long.MaxValue).TotalMilliseconds, Is.EqualTo(int.MaxValue));

    [Test]
    public void AnUploadWithinItsLimitGoesOn()
    {
        TransferWatch watch = new(100, Long, Long);

        Assert.That(watch.Check(0), Is.Null);
        Assert.That(watch.Check(100), Is.Null);
    }

    [Test]
    public void AnUploadWithoutProgressIsGivenUp()
    {
        TransferWatch watch = new(100, Short, Long);
        Assert.That(watch.Check(10), Is.Null);

        LetTimePass();

        Assert.That(watch.Check(10)?.Message, Does.StartWith("No data was transferred for 0.02 s."));
    }

    [Test]
    public void ProgressStartsTheLimitAgain()
    {
        TransferWatch watch = new(100, Short, Long);
        Assert.That(watch.Check(10), Is.Null);

        LetTimePass();

        Assert.That(watch.Check(20), Is.Null);
    }

    [Test]
    public void AfterAllDataTheConfirmationLimitApplies()
    {
        TransferWatch watch = new(100, Short, Long);
        Assert.That(watch.Check(100), Is.Null);

        LetTimePass();

        Assert.That(watch.Check(100), Is.Null);
    }

    [Test]
    public void AMissingConfirmationIsGivenUp()
    {
        TransferWatch watch = new(100, Long, Short);
        Assert.That(watch.Check(100), Is.Null);

        LetTimePass();

        Assert.That(watch.Check(100)?.Message, Does.StartWith("The server did not confirm the upload within 0.02 s."));
    }

    [Test]
    public void AnEmptyFileOnlyWaitsForTheConfirmation()
    {
        TransferWatch watch = new(0, Short, Long);

        LetTimePass();

        Assert.That(watch.Check(0), Is.Null);
    }
}
