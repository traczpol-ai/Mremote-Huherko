using System;
using System.Runtime.Versioning;
using System.Xml.Linq;
using mRemoteNG.Config.Serializers.ConnectionSerializers.Xml;
using mRemoteNG.Security.SymmetricEncryption;

namespace mRemoteNG.Security.Factories
{
    [SupportedOSPlatform("windows")]
    public class CryptoProviderFactoryFromXml : ICryptoProviderFactory
    {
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
        public ICryptographyProvider Build()
        {
            // Format 3.0 is read exactly as it says, or not at all.
            Func<string, string?> attribute = name => _element.Attribute(name)?.Value;
            if (XmlConnectionsFileFormat30.IsClaimedBy(attribute))
                return XmlConnectionsFileFormat30.CreateCryptographyProvider(attribute);

            ICryptographyProvider cryptoProvider;
            try
            {
                BlockCipherEngines engine = (BlockCipherEngines)Enum.Parse(typeof(BlockCipherEngines),
                                                            _element?.Attribute("EncryptionEngine")?.Value ?? "");
                BlockCipherModes mode = (BlockCipherModes)Enum.Parse(typeof(BlockCipherModes),
                                                        _element?.Attribute("BlockCipherMode")?.Value ?? "");
                cryptoProvider = new CryptoProviderFactory(engine, mode).Build();

                int keyDerivationIterations = int.Parse(_element?.Attribute("KdfIterations")?.Value ?? "");
                cryptoProvider.KeyDerivationIterations = keyDerivationIterations;
            }
            catch (Exception)
            {
                return new LegacyRijndaelCryptographyProvider();
            }

            return cryptoProvider;
        }
    }
}