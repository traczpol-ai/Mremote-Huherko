using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using HuherkoRemote.App;
using HuherkoRemote.Config.Serializers;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Connection;
using HuherkoRemote.Security;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.Tests.Properties;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.ConnectionSerializers.Xml;

// The cipher of the formats up to 2.5 (AES-CBC) has no authentication: about 1 in 256 wrong passwords
// leaves a valid padding and decrypts to nonsense without an error. The values below were searched for,
// outside this code, so that a known wrong password does exactly that.
[NonParallelizable]
public class LegacyPasswordFalseAcceptTests
{
    private const string CorrectPassword = "Password";
    private const string DefaultPassword = "mR3m";

    // Fails the padding check of every value here.
    private const string RejectedPassword = "notThePassword";

    // The first of "wrong0", "wrong1", ... that passes the padding check of
    // confCons_v2_5_passwordis_Password_fullencryption.
    private const string PasswordPassingTheFixture = "wrong156";

    // "ThisIsProtected" under "Password", with an IV for which "mR3m" passes the padding check too.
    private const string MarkerPassingTheDefaultPassword = "vKqMGZfOawF0RPw5ZjpJm69SkakxESgvtVwgnJET2lc=";

    // The same for "wrong294".
    private const string PasswordPassingTheMarker = "wrong294";

    // "synthetic-secret" under "Password".
    private const string SyntheticSecret = "Xr4ilOzQ4PCOq3aQ0qbuaePAi/efoUN5Wju1rvpU3AKoYvYGMAPsf3pn3jmKlijz";

    // A whole 2.5 file with one connection, encrypted with "Password", with an IV for which "mR3m"
    // passes the padding check too.
    private const string FilePassingTheDefaultPassword =
        "qXSiLiX4p2iba3rJzy0Vt4CxOOn7iTUixCGbXttUbDJNhDEwPIbcuBpqZDya2ZXD9mR5lQIdcM0dY2SBEdLMXgqwP3Y1ffltu/Nx" +
        "FlzPtex4MEt92W3Tuk2K39jY5hV/CMHjcti9JmPi5f+cdYn66v0jzRDpLDvCC4vcXSTtgQMYjCGpnKIh0PKWdjSDU7al++FDB7GM" +
        "WIjLRuAwCGBWoJqCKH8UX8aYzJeLBkot62xlMBWKf3ck0v8hWmjeH0Ej4jWbLe3J+0EAcZo8SiqU0Lq6x5USexgjMdZk6yeYdS1J" +
        "mt4itmRnHq0f3cCibCkQUrV6Y0nNVyO5zhXJdrpoGXL+mVyUzQfVNMuZskgTzKYmnmYQwPJc0q6WffyiDq9c0YKR8yeXC86iv7df" +
        "9PxrDSY/Px9q8EH3MZx2eRFa34jiP3RU0LLfoF77KpAikiuZHnrFfUAq3iJ7AU9HQQKdz+lKi0b+3nbB78O4G6n5nNmi2KygdVHj" +
        "lvy8NnDvI0tn";

    private bool _wasLoaded;
    private int _prompts;

    [SetUp]
    public void Setup()
    {
        _wasLoaded = Runtime.ConnectionsService.IsConnectionsFileLoaded;
        Runtime.ConnectionsService.IsConnectionsFileLoaded = true;
        _prompts = 0;
    }

    [TearDown]
    public void Teardown()
    {
        Runtime.ConnectionsService.IsConnectionsFileLoaded = _wasLoaded;
    }

    // Without this the other tests here would pass for the wrong reason.
    [Test]
    public void TheWrongPasswordsUsedHereDecryptWithoutAnError()
    {
        LegacyRijndaelCryptographyProvider provider = new();

        Assert.Multiple(() =>
        {
            AssertDecryptsToSomethingElse(Properties.Resources.confCons_v2_5_passwordis_Password_fullencryption, PasswordPassingTheFixture);
            AssertDecryptsToSomethingElse(FilePassingTheDefaultPassword, DefaultPassword);
            AssertDecryptsToSomethingElse(MarkerPassingTheDefaultPassword, DefaultPassword);
            AssertDecryptsToSomethingElse(MarkerPassingTheDefaultPassword, PasswordPassingTheMarker);
        });

        void AssertDecryptsToSomethingElse(string cipherText, string password)
        {
            string content = provider.Decrypt(cipherText, password.ConvertToSecureString());
            Assert.That(content, Is.Not.EqualTo(provider.Decrypt(cipherText, CorrectPassword.ConvertToSecureString())));
        }
    }

    [Test]
    public void AFullyEncryptedFileIsNotOpenedWithAWrongPasswordThatDecrypts()
    {
        ConnectionTreeModel loaded = Deserializer(PasswordPassingTheFixture)
            .Deserialize(Properties.Resources.confCons_v2_5_passwordis_Password_fullencryption);

        Assert.That(loaded, Is.Null);
        Assert.That(_prompts, Is.EqualTo(2));
        Assert.That(Runtime.ConnectionsService.IsConnectionsFileLoaded, Is.True);
    }

    [Test]
    public void TheCorrectPasswordAfterAWrongOneThatDecryptsOpensTheFullyEncryptedFile()
    {
        ConnectionTreeModel loaded = Deserializer(PasswordPassingTheFixture, CorrectPassword)
            .Deserialize(Properties.Resources.confCons_v2_5_passwordis_Password_fullencryption);

        Assert.That(loaded.RootNodes.Single().Children, Has.Count.EqualTo(3));
        Assert.That(_prompts, Is.EqualTo(2));
    }

    [Test]
    public void ThePasswordOfAFullyEncryptedFileIsAskedForWhenTheDefaultOneDecrypts()
    {
        AssertIsTheSyntheticFile(Deserializer(CorrectPassword).Deserialize(FilePassingTheDefaultPassword));
        Assert.That(_prompts, Is.EqualTo(1));
    }

    [Test]
    public void ThePasswordOfTheRootIsAskedForWhenTheDefaultOneDecrypts()
    {
        AssertIsTheSyntheticFile(Deserializer(CorrectPassword).Deserialize(PlainFile()));
        Assert.That(_prompts, Is.EqualTo(1));
    }

    [TestCase(PasswordPassingTheMarker)]
    [TestCase(RejectedPassword)]
    public void AProtectedRootIsNotOpenedWithAWrongPassword(string password)
    {
        Assert.That(Deserializer(password, password, password).Deserialize(PlainFile()), Is.Null);
        Assert.That(_prompts, Is.EqualTo(3));
    }

    [Test]
    public void WithNobodyToAskAProtectedRootIsNotOpened()
    {
        Assert.That(new XmlConnectionsDeserializer().Deserialize(PlainFile()), Is.Null);
    }

    [TestCase("ThisIsProtected")]
    [TestCase("ThisIsNotProtected")]
    public void BothMarkersAreAcceptedWithTheDefaultAndWithAnotherPassword(string marker)
    {
        LegacyRijndaelCryptographyProvider provider = new();

        foreach (string password in new[] { DefaultPassword, CorrectPassword })
        {
            RootNodeInfo root = new(RootNodeType.Connection);
            XmlConnectionsDecryptor decryptor = new(root) { AuthenticationRequestor = Answers(CorrectPassword) };
            string protectedString = provider.Encrypt(marker, password.ConvertToSecureString());

            Assert.That(decryptor.ConnectionsFileIsAuthentic(protectedString, DefaultPassword.ConvertToSecureString()), Is.True);
            Assert.That(root.PasswordString, Is.EqualTo(password));
        }
    }

    // The later formats authenticate the value, so its text is still not looked at there.
    [Test]
    public void AnotherTextIsStillAcceptedFromACipherWithAuthentication()
    {
        AeadCryptographyProvider provider = new() { KeyDerivationIterations = 1000 };
        RootNodeInfo root = new(RootNodeType.Connection);
        string protectedString = provider.Encrypt("another text", DefaultPassword.ConvertToSecureString());

        Assert.That(new XmlConnectionsDecryptor(provider, root)
                        .ConnectionsFileIsAuthentic(protectedString, DefaultPassword.ConvertToSecureString()), Is.True);
    }

    private static string PlainFile() =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" +
        $"<Connections Name=\"Connections\" Export=\"False\" Protected=\"{MarkerPassingTheDefaultPassword}\" ConfVersion=\"2.5\">\r\n" +
        "    <Node Name=\"synthetic\" Type=\"Connection\" Hostname=\"synthetic.example.invalid\" " +
        $"Password=\"{SyntheticSecret}\" Protocol=\"RDP\" Port=\"3389\" />\r\n" +
        "</Connections>";

    private static void AssertIsTheSyntheticFile(ConnectionTreeModel loaded)
    {
        Assert.That(loaded, Is.Not.Null);
        ConnectionInfo connection = loaded.GetRecursiveChildList().Single();
        Assert.That(connection.Hostname, Is.EqualTo("synthetic.example.invalid"));
        Assert.That(connection.Password, Is.EqualTo("synthetic-secret"));
        Assert.That(loaded.RootNodes.OfType<RootNodeInfo>().Single().PasswordString, Is.EqualTo(CorrectPassword));
    }

    private XmlConnectionsDeserializer Deserializer(params string[] answers) => new(Answers(answers));

    // Answers the prompts in turn; once out of answers, the prompt is cancelled.
    private Func<Optional<SecureString>> Answers(params string[] answers)
    {
        Queue<string> remaining = new(answers);
        return () =>
        {
            _prompts++;
            return remaining.Count > 0
                ? new Optional<SecureString>(remaining.Dequeue().ConvertToSecureString())
                : Optional<SecureString>.Empty;
        };
    }
}
