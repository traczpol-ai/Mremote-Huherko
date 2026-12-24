using System;
using System.Globalization;
using System.Runtime.Versioning;
using System.Xml.Linq;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Security.SymmetricEncryption;

namespace HuherkoRemote.Security.Factories
{
    [SupportedOSPlatform("windows")]
    public class CryptoProviderFactoryFromXml : ICryptoProviderFactory
    {
        /// <summary>
        /// The highest iteration count accepted in a file up to format 2.9. The program never wrote more than
        /// 50,000. The count is read before the file can be authenticated and applies to every single value,
        /// so without a limit a changed file could keep the program busy without end.
        /// </summary>
        public const int MaximumKeyDerivationIterations = 1_000_000;

        private readonly XElement _element;

        public CryptoProviderFactoryFromXml(XElement element)
        {
            if (element == null)
                throw new ArgumentNullException(nameof(element));

            _element = element;
        }

        /// <exception cref="ConnectionFileFormatException">
        /// The element is the root of a connections file in format 3.0 with invalid settings.
        /// </exception>
        /// <exception cref="EncryptionException">
        /// The element names encryption settings, but they are damaged or unknown.
        /// </exception>
        public ICryptographyProvider Build()
        {
            // Format 3.0 is read exactly as it says, or not at all.
            Func<string, string?> attribute = name => _element.Attribute(name)?.Value;
            if (XmlConnectionsFileFormat30.IsClaimedBy(attribute))
                return XmlConnectionsFileFormat30.CreateCryptographyProvider(attribute);

            string? engineName = attribute("EncryptionEngine");
            string? modeName = attribute("BlockCipherMode");
            string? iterationCount = attribute("KdfIterations");

            // Only files from before these settings existed use the old encryption. Taking damaged settings
            // for such a file would silently choose the weaker one.
            if (engineName == null && modeName == null && iterationCount == null)
                return new LegacyRijndaelCryptographyProvider();

            if (!Enum.TryParse(engineName, out BlockCipherEngines engine) || !Enum.IsDefined(engine)
                || !Enum.TryParse(modeName, out BlockCipherModes mode) || !Enum.IsDefined(mode)
                || !int.TryParse(iterationCount, NumberStyles.None, CultureInfo.InvariantCulture, out int iterations)
                || iterations is < 1 or > MaximumKeyDerivationIterations)
                throw new EncryptionException("The encryption settings of the file are damaged or not supported.");

            ICryptographyProvider cryptoProvider = new CryptoProviderFactory(engine, mode).Build();
            cryptoProvider.KeyDerivationIterations = iterations;
            return cryptoProvider;
        }
    }
}