using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Xml;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.SymmetricEncryption;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml
{
    /// <summary>
    /// The root element of a connections file in format 3.0. Its encryption settings are read before
    /// the file can be authenticated, so anything missing or invalid refuses the file here: before a
    /// password is asked for, before a key is derived, and without trying an earlier format's
    /// cryptography.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class XmlConnectionsFileFormat30
    {
        internal const double VersionNumber = 3.0;
        private const double NewestEarlierVersionNumber = 2.9;
        private const int MaxSaltTextLength = 64;

        internal static Version Version { get; } = new(3, 0);

        /// <summary>Whether this version of the application reads a file that says it is in this format.</summary>
        internal static bool IsSupportedVersion(double confVersion) =>
            double.IsFinite(confVersion)
            && (confVersion <= NewestEarlierVersionNumber || confVersion == VersionNumber);

        /// <summary>
        /// True when the root element says it is newer than 2.9, or carries an attribute that only
        /// format 3.0 has. Such a file is never read with an earlier format's cryptography.
        /// </summary>
        /// <param name="attribute">The value of a root attribute, or null when the root has none.</param>
        internal static bool IsClaimedBy(Func<string, string?> attribute) =>
            attribute("KdfAlgorithm") != null
            || attribute("KdfSalt") != null
            || VersionOf(attribute) > NewestEarlierVersionNumber;

        /// <summary>
        /// <see cref="IsClaimedBy"/> for a document that has not been loaded yet. False for content
        /// that is not XML, such as a file an old version encrypted whole.
        /// </summary>
        internal static bool IsClaimedByDocument(string content)
        {
            XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
            try
            {
                using XmlReader reader = XmlReader.Create(new StringReader(content), settings);
                return reader.MoveToContent() == XmlNodeType.Element && IsClaimedBy(name => reader.GetAttribute(name));
            }
            catch (XmlException)
            {
                return false;
            }
        }

        /// <summary>Builds the provider that reads the file from its root attributes.</summary>
        /// <param name="attribute">The value of a root attribute, or null when the root has none.</param>
        /// <exception cref="ConnectionFileFormatException">An attribute is missing or invalid.</exception>
        internal static DerivedKeyCryptographyProvider CreateCryptographyProvider(Func<string, string?> attribute)
        {
            if (VersionOf(attribute) != VersionNumber)
                throw new ConnectionFileFormatException("The KdfAlgorithm and KdfSalt attributes belong to connections file format 3.0, which this file does not say it is in.");

            if (attribute("KeyProtection") != null)
                throw Invalid("KeyProtection");

            // Files of format 3.0 made before the algorithm was written out have a salt and an
            // iteration count only; both are still required below.
            string? algorithm = attribute("KdfAlgorithm");
            if (algorithm != null && algorithm != DerivedKeyCryptographyProvider.KdfAlgorithmName)
                throw Invalid("KdfAlgorithm");

            string? saltText = attribute("KdfSalt");
            if (saltText == null || saltText.Length > MaxSaltTextLength
                || !TryDecodeBase64(saltText, out byte[] salt)
                || salt.Length != DerivedKeyCryptographyProvider.SaltSizeInBytes)
                throw Invalid("KdfSalt");

            if (!int.TryParse(attribute("KdfIterations"), NumberStyles.None, CultureInfo.InvariantCulture, out int iterations)
                || iterations < DerivedKeyCryptographyProvider.MinimumIterations
                || iterations > DerivedKeyCryptographyProvider.MaximumIterations)
                throw new ConnectionFileFormatException(
                    $"The KdfIterations attribute of the connections file must be a number from {DerivedKeyCryptographyProvider.MinimumIterations} to {DerivedKeyCryptographyProvider.MaximumIterations}.");

            BlockCipherEngines engine = ParseName<BlockCipherEngines>(attribute, "EncryptionEngine");
            BlockCipherModes mode = ParseName<BlockCipherModes>(attribute, "BlockCipherMode");

            return new CryptoProviderFactory(engine, mode).BuildWithKeyDerivedOnce(salt, iterations);
        }

        /// <summary>
        /// Checks what the root element holds against its attributes: the Protected value, and either
        /// nodes or, with full file encryption, the encrypted text.
        /// </summary>
        /// <exception cref="ConnectionFileFormatException">The root element is not consistent.</exception>
        internal static void ValidateContent(XmlElement root, BlockCipherModes mode)
        {
            int shortestValue = DerivedKeyCryptographyProvider.NonceSizeInBytes(mode)
                                + DerivedKeyCryptographyProvider.MacSizeInBytes + 1;
            if (!TryDecodeBase64(root.GetAttribute("Protected"), out byte[] protectedValue)
                || protectedValue.Length < shortestValue)
                throw Invalid("Protected");

            if (!bool.TryParse(root.GetAttribute("FullFileEncryption"), out bool fullFileEncryption))
                throw Invalid("FullFileEncryption");

            bool hasElements = root.ChildNodes.OfType<XmlElement>().Any();
            bool hasText = root.ChildNodes.OfType<XmlCharacterData>().Any(node => node is XmlText or XmlCDataSection);
            if (fullFileEncryption ? hasElements : hasText)
                throw new ConnectionFileFormatException("The content of the connections file does not match its FullFileEncryption attribute.");
        }

        // NaN when there is no version or it is not a number.
        private static double VersionOf(Func<string, string?> attribute) =>
            double.TryParse(attribute("ConfVersion")?.Replace(",", "."), NumberStyles.Float, CultureInfo.InvariantCulture, out double version)
                ? version
                : double.NaN;

        private static T ParseName<T>(Func<string, string?> attribute, string attributeName) where T : struct, Enum
        {
            // Enum.Parse would also take a number, so only the names are accepted.
            string? value = attribute(attributeName);
            if (value == null || !Enum.GetNames<T>().Contains(value, StringComparer.Ordinal))
                throw Invalid(attributeName);
            return Enum.Parse<T>(value);
        }

        private static bool TryDecodeBase64(string text, out byte[] bytes)
        {
            try
            {
                bytes = Convert.FromBase64String(text);
                return true;
            }
            catch (FormatException)
            {
                bytes = Array.Empty<byte>();
                return false;
            }
        }

        // The value is left out: the message goes to the log.
        private static ConnectionFileFormatException Invalid(string attributeName) =>
            new($"The {attributeName} attribute of the connections file is missing or not valid for format 3.0.");
    }
}
