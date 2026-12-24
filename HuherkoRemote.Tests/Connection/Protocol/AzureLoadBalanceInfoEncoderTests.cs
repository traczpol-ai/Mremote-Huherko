using System.Text;
using HuherkoRemote.Connection.Protocol.RDP;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Connection.Protocol;

public class AzureLoadBalanceInfoEncoderTests
{
    [TestCase("Cookie: ab", "Cookie: ab\r\n")]
    [TestCase("Cookie: a", "Cookie: a \r\n")]
    [TestCase("Cookie: \u0105", "Cookie: \u0105\r\n")]
    [TestCase("Cookie:\u0105", "Cookie:\u0105 \r\n")]
    public void TheControlReceivesTheSettingAsUtf8WithALineBreak(string setting, string expected)
    {
        byte[] bytes = Encoding.Unicode.GetBytes(new AzureLoadBalanceInfoEncoder().Encode(setting));

        Assert.That(Encoding.UTF8.GetString(bytes), Is.EqualTo(expected));
    }
}
