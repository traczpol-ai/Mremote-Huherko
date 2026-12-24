using System;
using System.Collections.Generic;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.KeyDerivation;
using HuherkoRemote.Security.SymmetricEncryption;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Security;

public class DerivedKeyCryptographyProviderTests
{
    private const string PlainText = "synthetic secret łą 漢字 \U0001F600";

    // Latin-1, Latin Extended-A, CJK and a character outside the BMP.
    private const string UnicodePassword = "pässwörd ł ą 漢字 \U0001F600";

    private static readonly byte[] Salt = Encoding.ASCII.GetBytes("0123456789abcdef");

    private static IEnumerable<TestCaseData> EngineAndModeCombinations()
    {
        foreach (BlockCipherEngines engine in Enum.GetValues<BlockCipherEngines>())
        foreach (BlockCipherModes mode in Enum.GetValues<BlockCipherModes>())
            yield return new TestCaseData(engine, mode);
    }

    private static DerivedKeyCryptographyProvider Build(BlockCipherEngines engine = BlockCipherEngines.AES,
                                                        BlockCipherModes mode = BlockCipherModes.GCM) =>
        new CryptoProviderFactory(engine, mode).BuildWithKeyDerivedOnce(Salt, DerivedKeyCryptographyProvider.DefaultIterations);

    private static SecureString Password(string text = "synthetic-password") => text.ConvertToSecureString();

    private static string FlipByte(string value, int index)
    {
        byte[] bytes = Convert.FromBase64String(value);
        bytes[index] ^= 0x01;
        return Convert.ToBase64String(bytes);
    }

    [Test]
    public void IterationBoundsAreTheOnesOfTheFileFormat()
    {
        Assert.That(DerivedKeyCryptographyProvider.MinimumIterations, Is.EqualTo(600_000));
        Assert.That(DerivedKeyCryptographyProvider.DefaultIterations, Is.EqualTo(600_000));
        Assert.That(DerivedKeyCryptographyProvider.MaximumIterations,
                    Is.GreaterThanOrEqualTo(DerivedKeyCryptographyProvider.DefaultIterations));
        Assert.That(Build().KeyDerivationIterations, Is.EqualTo(600_000));
    }

    [Test]
    public void KeyDerivationMatchesThePublishedPbkdf2Sha256Vector()
    {
        // RFC 7914, section 11: P = "passwd", S = "salt", c = 1; the first 32 bytes.
        byte[] key = DerivedKeyCryptographyProvider.DeriveKey(Encoding.ASCII.GetBytes("passwd"), Encoding.ASCII.GetBytes("salt"), 1);

        Assert.That(Convert.ToHexString(key),
                    Is.EqualTo("55AC046E56E3089FEC1691C22544B605F94185216DDE0465E68B9D57C20DACBC"));
    }

    [Test]
    public void ValueIsNonceCipherTextAndTagUnderTheKeyOfTheUtf8Password()
    {
        using DerivedKeyCryptographyProvider provider = Build();

        byte[] value = Convert.FromBase64String(provider.Encrypt(PlainText, Password(UnicodePassword)));

        // Read with .NET's own primitives, so this does not depend on the code under test.
        byte[] key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(UnicodePassword), Salt, 600_000, HashAlgorithmName.SHA256, 32);
        byte[] plainText = new byte[value.Length - 12 - 16];
        using AesGcm aes = new(key, 16);
        aes.Decrypt(value.AsSpan(0, 12), value.AsSpan(12, plainText.Length), value.AsSpan(value.Length - 16), plainText);
        Assert.That(Encoding.UTF8.GetString(plainText), Is.EqualTo(PlainText));
    }

    [TestCaseSource(nameof(EngineAndModeCombinations))]
    public void DecryptsWhatItEncrypted(BlockCipherEngines engine, BlockCipherModes mode)
    {
        using DerivedKeyCryptographyProvider provider = Build(engine, mode);

        string value = provider.Encrypt(PlainText, Password(UnicodePassword));

        Assert.That(provider.CipherEngine, Is.EqualTo(engine));
        Assert.That(provider.CipherMode, Is.EqualTo(mode));
        Assert.That(provider.Decrypt(value, Password(UnicodePassword)), Is.EqualTo(PlainText));
        int nonceSize = mode == BlockCipherModes.CCM ? 11 : 12;
        Assert.That(Convert.FromBase64String(value), Has.Length.EqualTo(nonceSize + Encoding.UTF8.GetByteCount(PlainText) + 16));
    }

    [TestCaseSource(nameof(EngineAndModeCombinations))]
    public void ChangedNonceCipherTextOrTagIsRejected(BlockCipherEngines engine, BlockCipherModes mode)
    {
        using DerivedKeyCryptographyProvider provider = Build(engine, mode);
        string value = provider.Encrypt(PlainText, Password());
        int nonceSize = mode == BlockCipherModes.CCM ? 11 : 12;
        int length = Convert.FromBase64String(value).Length;

        foreach (int index in new[] { 0, nonceSize - 1, nonceSize, length - 17, length - 16, length - 1 })
            Assert.That(() => provider.Decrypt(FlipByte(value, index), Password()),
                        Throws.TypeOf<HuherkoRemote.Security.EncryptionException>(), $"Byte {index} was changed.");

        Assert.That(provider.Decrypt(value, Password()), Is.EqualTo(PlainText));
    }

    [TestCase("pašš", "pass")]
    [TestCase("ł", "B")] // U+0142 and U+0042 have the same low byte.
    [TestCase("pässword", "password")]
    [TestCase("漢字", "漢")]
    [TestCase("key \U0001F600", "key \U0001F601")]
    public void PasswordsThatOnlyLookAlikeDoNotOpenEachOthersValues(string password, string similarPassword)
    {
        using DerivedKeyCryptographyProvider provider = Build();
        string value = provider.Encrypt(PlainText, Password(password));

        Assert.That(provider.Decrypt(value, Password(password)), Is.EqualTo(PlainText));
        Assert.That(() => provider.Decrypt(value, Password(similarPassword)),
                    Throws.TypeOf<HuherkoRemote.Security.EncryptionException>());
    }

    [Test]
    public void WrongPasswordIsRejectedWithoutNamingIt()
    {
        using DerivedKeyCryptographyProvider provider = Build();
        string value = provider.Encrypt(PlainText, Password("synthetic-right-password"));

        HuherkoRemote.Security.EncryptionException exception = Assert.Throws<HuherkoRemote.Security.EncryptionException>(
            () => provider.Decrypt(value, Password("synthetic-wrong-password")));

        Assert.That(exception.ToString(), Does.Not.Contain("synthetic-right-password")
                                              .And.Not.Contain("synthetic-wrong-password")
                                              .And.Not.Contain(PlainText));
    }

    [Test]
    public void ValueMadeUnderAnotherSaltIsRejected()
    {
        using DerivedKeyCryptographyProvider provider = Build();
        using DerivedKeyCryptographyProvider otherSalt = new(DerivedKeyCryptographyProvider.NewSalt());
        string value = provider.Encrypt(PlainText, Password());

        Assert.That(() => otherSalt.Decrypt(value, Password()), Throws.TypeOf<HuherkoRemote.Security.EncryptionException>());
    }

    [TestCase("not base64 at all!")]
    [TestCase("AAA")]
    [TestCase("AAAA")]
    [TestCase("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // 27 bytes: shorter than a nonce and a tag.
    public void MalformedValueIsRejectedBeforeAnyKeyIsDerived(string value)
    {
        using DerivedKeyCryptographyProvider provider = Build();

        Assert.That(() => provider.Decrypt(value, Password()), Throws.TypeOf<HuherkoRemote.Security.EncryptionException>());
        Assert.That(provider.KeyDerivationCount, Is.Zero);
    }

    [Test]
    public void EveryValueGetsANonceOfItsOwn()
    {
        using DerivedKeyCryptographyProvider provider = Build();

        HashSet<string> nonces = new();
        for (int i = 0; i < 50; i++)
            nonces.Add(Convert.ToHexString(Convert.FromBase64String(provider.Encrypt(PlainText, Password())), 0, 12));

        Assert.That(nonces, Has.Count.EqualTo(50));
    }

    [Test]
    public void OneKeyIsDerivedForAllTheValuesOfAPassword()
    {
        using DerivedKeyCryptographyProvider provider = Build();

        for (int i = 0; i < 20; i++)
            provider.Decrypt(provider.Encrypt(PlainText, Password("synthetic-first-password")), Password("synthetic-first-password"));
        Assert.That(provider.KeyDerivationCount, Is.EqualTo(1));

        string value = provider.Encrypt(PlainText, Password("synthetic-second-password"));
        Assert.That(provider.Decrypt(value, Password("synthetic-second-password")), Is.EqualTo(PlainText));
        Assert.That(provider.KeyDerivationCount, Is.EqualTo(2));
        Assert.That(() => provider.Decrypt(value, Password("synthetic-first-password")),
                    Throws.TypeOf<HuherkoRemote.Security.EncryptionException>());
    }

    [Test]
    public void DisposeForgetsTheKeyAndTheNextUseDerivesItAgain()
    {
        DerivedKeyCryptographyProvider provider = Build();
        string value = provider.Encrypt(PlainText, Password());

        provider.Dispose();

        Assert.That(provider.Decrypt(value, Password()), Is.EqualTo(PlainText));
        Assert.That(provider.KeyDerivationCount, Is.EqualTo(2));
        provider.Dispose();
    }

    [Test]
    public void EmptyValuesStayEmpty()
    {
        using DerivedKeyCryptographyProvider provider = Build();

        Assert.That(provider.Encrypt("", Password()), Is.Empty);
        Assert.That(provider.Decrypt("", Password()), Is.Empty);
        Assert.That(provider.KeyDerivationCount, Is.Zero);
    }

    [Test]
    public void APasswordIsRequired()
    {
        using DerivedKeyCryptographyProvider provider = Build();

        Assert.That(() => provider.Encrypt(PlainText, new SecureString()), Throws.ArgumentException);
        Assert.That(() => provider.Encrypt(PlainText, null), Throws.ArgumentException);
    }

    [TestCase(0)]
    [TestCase(8)]
    [TestCase(15)]
    [TestCase(17)]
    [TestCase(32)]
    public void SaltMustBeSixteenBytes(int length)
    {
        Assert.That(() => new DerivedKeyCryptographyProvider(new byte[length]), Throws.ArgumentException);
    }

    [Test]
    public void SaltIsRequired()
    {
        Assert.That(() => new DerivedKeyCryptographyProvider((byte[])null), Throws.ArgumentNullException);
    }

    [TestCase(int.MinValue)]
    [TestCase(-1)]
    [TestCase(0)]
    [TestCase(1000)]
    [TestCase(599_999)]
    [TestCase(int.MaxValue)]
    public void IterationCountOutsideTheBoundsIsRefused(int iterations)
    {
        using DerivedKeyCryptographyProvider provider = Build();

        Assert.That(() => new DerivedKeyCryptographyProvider(Salt, iterations), Throws.TypeOf<ArgumentOutOfRangeException>());
        Assert.That(() => provider.KeyDerivationIterations = iterations, Throws.TypeOf<ArgumentOutOfRangeException>());
        Assert.That(provider.KeyDerivationIterations, Is.EqualTo(600_000));
    }

    [Test]
    public void IterationCountJustAboveTheMaximumIsRefused()
    {
        Assert.That(() => new DerivedKeyCryptographyProvider(Salt, DerivedKeyCryptographyProvider.MaximumIterations + 1),
                    Throws.TypeOf<ArgumentOutOfRangeException>());
        using DerivedKeyCryptographyProvider atTheMaximum = new(Salt, DerivedKeyCryptographyProvider.MaximumIterations);
        Assert.That(atTheMaximum.KeyDerivationIterations, Is.EqualTo(DerivedKeyCryptographyProvider.MaximumIterations));
    }

    [Test]
    public void ChangingTheIterationCountChangesTheKey()
    {
        using DerivedKeyCryptographyProvider provider = Build();
        string value = provider.Encrypt(PlainText, Password());

        provider.KeyDerivationIterations = 600_001;

        Assert.That(() => provider.Decrypt(value, Password()), Throws.TypeOf<HuherkoRemote.Security.EncryptionException>());
    }

    [Test]
    public void TheSaltCannotBeChangedFromOutside()
    {
        byte[] salt = (byte[])Salt.Clone();
        using DerivedKeyCryptographyProvider provider = new(salt);

        salt[0] ^= 0x01;
        provider.GetSalt()[1] ^= 0x01;

        Assert.That(provider.GetSalt(), Is.EqualTo(Salt));
    }

    [Test]
    public void NewSaltsAreSixteenBytesAndDifferent()
    {
        byte[] first = DerivedKeyCryptographyProvider.NewSalt();
        byte[] second = DerivedKeyCryptographyProvider.NewSalt();

        Assert.That(first, Has.Length.EqualTo(16));
        Assert.That(second, Has.Length.EqualTo(16));
        Assert.That(second, Is.Not.EqualTo(first));
    }

    /// <summary>
    /// The formats up to 2.9 turn the password into one byte per character. Their files have to keep
    /// opening, so that stays as it is.
    /// </summary>
    [Test]
    public void EarlierFormatsStillDeriveTheirKeyFromOneBytePerCharacter()
    {
        const string password = "pässwörd-éÿ";

        byte[] key = new Pkcs5S2KeyGenerator(256, 1000).DeriveKey(password, Salt);

        byte[] expected = Rfc2898DeriveBytes.Pbkdf2(Encoding.Latin1.GetBytes(password), Salt, 1000, HashAlgorithmName.SHA1, 32);
        Assert.That(key, Is.EqualTo(expected));
    }
}
