using System;
using System.Xml.Linq;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.SymmetricEncryption;
using NUnit.Framework;


namespace HuherkoRemote.Tests.Security
{
    public class XmlCryptoProviderBuilderTests
    {
        [Test]
        public void BuildsCorrectEncryptionEngine()
        {
            var element = BuildValidElement();
            var builder = new CryptoProviderFactoryFromXml(element);
            var cryptoProvider = builder.Build();
            Assert.That(cryptoProvider.CipherEngine, Is.EqualTo(BlockCipherEngines.Serpent));
        }

        [Test]
        public void BuildsCorrectCipherMode()
        {
            var element = BuildValidElement();
            var builder = new CryptoProviderFactoryFromXml(element);
            var cryptoProvider = builder.Build();
            Assert.That(cryptoProvider.CipherMode, Is.EqualTo(BlockCipherModes.EAX));
        }

        [Test]
        public void BuildsCorrectKdfIterations()
        {
            var element = BuildValidElement();
            var builder = new CryptoProviderFactoryFromXml(element);
            var cryptoProvider = builder.Build();
            Assert.That(cryptoProvider.KeyDerivationIterations, Is.EqualTo(1234));
        }

        [Test]
        public void CantPassNullIntoConstructor()
        {
            Assert.Throws<ArgumentNullException>(() =>
            {
                // ReSharper disable once ObjectCreationAsStatement
                new CryptoProviderFactoryFromXml(null);
            });
        }

        [Test]
        public void ReturnsOldProviderTypeIfXmlIsntValid()
        {
            var badElement = new XElement("BadElement");
            var builder = new CryptoProviderFactoryFromXml(badElement);
            var cryptoProvider = builder.Build();
            Assert.That(cryptoProvider, Is.TypeOf<LegacyRijndaelCryptographyProvider>());
        }

        [TestCase("EncryptionEngine", "Unknown")]
        [TestCase("EncryptionEngine", "99")]
        [TestCase("EncryptionEngine", null)]
        [TestCase("BlockCipherMode", "Unknown")]
        [TestCase("BlockCipherMode", null)]
        [TestCase("KdfIterations", "many")]
        [TestCase("KdfIterations", "-1")]
        [TestCase("KdfIterations", "0")]
        [TestCase("KdfIterations", "1000001")]
        [TestCase("KdfIterations", "2147483647")]
        [TestCase("KdfIterations", null)]
        public void DamagedSettingsAreNotTakenForTheOldEncryption(string attribute, string value)
        {
            XElement element = BuildValidElement();
            element.SetAttributeValue(attribute, value);
            CryptoProviderFactoryFromXml builder = new(element);

            Assert.That(() => builder.Build(), Throws.TypeOf<EncryptionException>());
        }

        [Test]
        public void TheHighestIterationCountIsAccepted()
        {
            XElement element = BuildValidElement();
            element.SetAttributeValue("KdfIterations", CryptoProviderFactoryFromXml.MaximumKeyDerivationIterations);

            ICryptographyProvider provider = new CryptoProviderFactoryFromXml(element).Build();

            Assert.That(provider.KeyDerivationIterations, Is.EqualTo(1_000_000));
        }

        // Without the limit this would not end within hours.
        [Test]
        public void AConnectionsFileWithAnEndlessKeyDerivationIsRefused()
        {
            string xml = HuherkoRemote.Tests.Properties.Resources.confCons_v2_6.Replace("KdfIterations=\"1000\"", "KdfIterations=\"2147483647\"");
            Assume.That(xml, Does.Contain("2147483647"));
            XmlConnectionsDeserializer deserializer = new();

            Assert.That(() => deserializer.Deserialize(xml, true), Throws.TypeOf<ConnectionFileFormatException>());
        }

        // Found by fuzzing.
        [TestCase("EncryptionEngine=\"AES\"", "EncryptionEngine=\"2147483647\"")]
        [TestCase("BlockCipherMode=\"GCM\"", "BlockCipherMode=\"99\"")]
        public void AConnectionsFileWithAnUnknownCipherNumberIsRefusedWithAReason(string known, string unknown)
        {
            string xml = HuherkoRemote.Tests.Properties.Resources.confCons_v2_6.Replace(known, unknown);
            Assume.That(xml, Does.Contain(unknown));

            Assert.That(() => new XmlConnectionsDeserializer().Deserialize(xml, true), Throws.TypeOf<ConnectionFileFormatException>());
        }

        [Test]
        public void BuildsTheKeyOncePerFileProviderForFormat30()
        {
            XElement element = BuildFormat30Element();

            using DerivedKeyCryptographyProvider provider = (DerivedKeyCryptographyProvider)new CryptoProviderFactoryFromXml(element).Build();

            Assert.That(provider.CipherEngine, Is.EqualTo(BlockCipherEngines.Serpent));
            Assert.That(provider.CipherMode, Is.EqualTo(BlockCipherModes.EAX));
            Assert.That(provider.KeyDerivationIterations, Is.EqualTo(700_000));
            Assert.That(Convert.ToBase64String(provider.GetSalt()), Is.EqualTo(element.Attribute("KdfSalt")!.Value));
        }

        [TestCase("KdfAlgorithm", "Pbkdf2Sha1")]
        [TestCase("KdfSalt", null)]
        [TestCase("KdfIterations", "1234")]
        [TestCase("EncryptionEngine", "Unknown")]
        [TestCase("ConfVersion", null)]
        [TestCase("ConfVersion", "2.9")]
        public void InvalidFormat30SettingsAreNotReplacedByAnotherProvider(string attribute, string value)
        {
            XElement element = BuildFormat30Element();
            element.SetAttributeValue(attribute, value);
            CryptoProviderFactoryFromXml builder = new(element);

            Assert.That(() => builder.Build(), Throws.TypeOf<ConnectionFileFormatException>());
        }

        private static XElement BuildFormat30Element()
        {
            return new XElement("TestElement",
                new XAttribute("EncryptionEngine", "Serpent"),
                new XAttribute("BlockCipherMode", "EAX"),
                new XAttribute("KdfIterations", "700000"),
                new XAttribute("KdfAlgorithm", "Pbkdf2Sha256"),
                new XAttribute("KdfSalt", Convert.ToBase64String(DerivedKeyCryptographyProvider.NewSalt())),
                new XAttribute("ConfVersion", "3.0"));
        }

        private static XElement BuildValidElement()
        {
            return new XElement("TestElement",
                new XAttribute("EncryptionEngine", "Serpent"),
                new XAttribute("BlockCipherMode", "EAX"),
                new XAttribute("KdfIterations", "1234"));
        }
    }
}