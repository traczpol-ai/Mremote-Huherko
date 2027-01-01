using System;
using System.IO;
using System.Xml;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Security
{
    /// <summary>
    /// Helper class for securely loading XML documents to prevent XXE (XML External Entity) attacks
    /// </summary>
    public static class SecureXmlHelper
    {
        /// <summary>
        /// The deepest nesting of elements that is read. The folders of a document are walked recursively, and a
        /// stack overflow would end the program with all its sessions.
        /// </summary>
        internal const int MaxDepth = 256;

        /// <summary>
        /// Creates an XmlDocument with secure settings that prevent XXE attacks
        /// </summary>
        /// <returns>A new XmlDocument with secure settings</returns>
        public static XmlDocument CreateSecureXmlDocument()
        {
            XmlDocument xmlDocument = new XmlDocument
            {
                XmlResolver = null // Disable external entity resolution
            };
            return xmlDocument;
        }

        /// <summary>
        /// Safely loads XML content from a string into an XmlDocument with XXE protection
        /// </summary>
        /// <param name="xmlContent">The XML content to load</param>
        /// <returns>An XmlDocument with the loaded content</returns>
        /// <exception cref="XmlException">The content is not XML, or its elements are nested too deeply.</exception>
        public static XmlDocument LoadXmlFromString(string xmlContent)
        {
            ThrowIfTooDeep(xmlContent, ConformanceLevel.Document);
            XmlReaderSettings settings = CreateSecureReaderSettings();
            using (StringReader stringReader = new StringReader(xmlContent))
            using (XmlReader reader = XmlReader.Create(stringReader, settings))
            {
                return Load(reader);
            }
        }

        /// <summary>
        /// Safely loads XML content from a file into an XmlDocument with XXE protection
        /// </summary>
        /// <param name="filePath">The path to the XML file</param>
        /// <returns>An XmlDocument with the loaded content</returns>
        /// <exception cref="XmlException">The content is not XML, or its elements are nested too deeply.</exception>
        public static XmlDocument LoadXmlFromFile(string filePath)
        {
            XmlReaderSettings settings = CreateSecureReaderSettings();
            using (XmlReader reader = XmlReader.Create(filePath, settings))
                ThrowIfTooDeep(reader);

            using (XmlReader reader = XmlReader.Create(filePath, settings))
            {
                return Load(reader);
            }
        }

        /// <summary>Reads no more of the file than its first element.</summary>
        /// <exception cref="XmlException">The content is not XML.</exception>
        internal static string ReadRootName(string filePath)
        {
            using XmlReader reader = XmlReader.Create(filePath, CreateSecureReaderSettings());
            return reader.MoveToContent() == XmlNodeType.Element ? reader.LocalName : "";
        }

        private static XmlDocument Load(XmlReader reader)
        {
            XmlDocument xmlDocument = CreateSecureXmlDocument();
            try
            {
                xmlDocument.Load(reader);
            }
            catch (ArgumentException ex)
            {
                // XmlDocument is stricter than the reader, for example with the version in the first line.
                throw new XmlException(ex.Message, ex);
            }

            return xmlDocument;
        }

        /// <summary>
        /// Checks content that is about to become a part of a document. It may have several top elements, or none.
        /// </summary>
        /// <exception cref="XmlException">The content is not XML, or its elements are nested too deeply.</exception>
        internal static void ThrowIfFragmentTooDeep(string xmlContent) => ThrowIfTooDeep(xmlContent, ConformanceLevel.Fragment);

        private static void ThrowIfTooDeep(string xmlContent, ConformanceLevel conformanceLevel)
        {
            XmlReaderSettings settings = CreateSecureReaderSettings();
            settings.ConformanceLevel = conformanceLevel;
            using StringReader stringReader = new(xmlContent);
            using XmlReader reader = XmlReader.Create(stringReader, settings);
            ThrowIfTooDeep(reader);
        }

        private static void ThrowIfTooDeep(XmlReader reader)
        {
            while (reader.Read())
            {
                if (reader.Depth > MaxDepth)
                    throw new XmlException(string.Format(Language.XmlTooDeep, MaxDepth));
            }
        }

        /// <summary>
        /// Creates XmlReaderSettings with secure defaults to prevent XXE attacks
        /// </summary>
        /// <returns>XmlReaderSettings configured for security</returns>
        private static XmlReaderSettings CreateSecureReaderSettings()
        {
            return new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, // Prohibit DTD processing
                XmlResolver = null, // Disable external entity resolution
                MaxCharactersFromEntities = 0, // Don't allow entity expansion
                IgnoreProcessingInstructions = true, // Ignore processing instructions
                IgnoreComments = true // Ignore comments
            };
        }
    }
}
