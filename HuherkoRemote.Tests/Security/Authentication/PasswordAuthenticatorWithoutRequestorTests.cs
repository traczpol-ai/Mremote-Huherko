using System.Security;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Authentication;
using HuherkoRemote.Security.SymmetricEncryption;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Security.Authentication;

public class PasswordAuthenticatorWithoutRequestorTests
{
    private readonly SecureString _correctPassword = "9theCorrectPass#5".ConvertToSecureString();
    private readonly SecureString _wrongPassword = "wrongPassword".ConvertToSecureString();
    private PasswordAuthenticator _authenticator;

    [SetUp]
    public void Setup()
    {
        AeadCryptographyProvider cryptographyProvider = new() { KeyDerivationIterations = 1000 };
        string cipherText = cryptographyProvider.Encrypt("ThisIsNotProtected", _correctPassword);
        _authenticator = new PasswordAuthenticator(cryptographyProvider, cipherText, null);
    }

    [Test]
    public void TheCorrectPasswordIsAccepted()
    {
        Assert.That(_authenticator.Authenticate(_correctPassword), Is.True);
        Assert.That(_authenticator.LastAuthenticatedPassword, Is.SameAs(_correctPassword));
    }

    [Test]
    public void AWrongPasswordIsRefused()
    {
        Assert.That(_authenticator.Authenticate(_wrongPassword), Is.False);
        Assert.That(_authenticator.LastAuthenticatedPassword, Is.Null);
    }
}
