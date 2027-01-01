using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml
{
    /// <summary>
    /// Shows whether a connections file was changed without its master password. The passwords in it are encrypted, but the servers
    /// they are sent to are not, unless the whole file is encrypted. The Protected value of the root element therefore contains the
    /// hash of everything else in the file. That value is encrypted and authenticated, so the hash can neither be replaced nor taken
    /// out without the key of the file.
    /// <para>
    /// The value begins with the earlier text, so versions that do not know the hash still open the file. They save it without one.
    /// </para>
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class ConnectionsFileMark
    {
        private const string ProtectedAttribute = "Protected";
        private const string HashPrefix = "|sha256:";

        // The user has not accepted the changed file yet. Without this, the next save would make it look like an unchanged one.
        private const string UnconfirmedSuffix = "|unconfirmed";

        /// <param name="marker">The earlier text of the value.</param>
        /// <param name="root">The root element with all connections, as it is before the whole file is encrypted.</param>
        internal static string Create(string marker, XmlReader root, ConnectionListContent content) =>
            marker + HashPrefix + HashOf(root) + (content == ConnectionListContent.Changed ? UnconfirmedSuffix : "");

        /// <param name="value">The decrypted value.</param>
        /// <param name="root">The root element as it was read, with the content decrypted if the whole file was encrypted.</param>
        internal static ConnectionListContent Check(string value, XmlReader root)
        {
            int mark = value.IndexOf('|');
            if (mark < 0) return ConnectionListContent.NotMarked;
            return value[mark..] == HashPrefix + HashOf(root) ? ConnectionListContent.Unchanged : ConnectionListContent.Changed;
        }

        /// <summary>The earlier text of the value.</summary>
        internal static string MarkerOf(string value) => value.Split('|')[0];

        /// <summary>
        /// The same for the same content, however it is written: the order of the attributes, line breaks and the spaces between the
        /// elements do not count.
        /// </summary>
        internal static string HashOf(XmlReader reader)
        {
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            StringBuilder text = new();
            reader.MoveToContent();
            do
            {
                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        AddText();
                        Add('<', reader.LocalName);
                        bool isRoot = reader.Depth == 0;
                        bool isEmpty = reader.IsEmptyElement;
                        foreach ((string name, string value) in Attributes(reader, isRoot).OrderBy(attribute => attribute.Name, StringComparer.Ordinal))
                        {
                            Add('@', name);
                            Add('=', value);
                        }

                        reader.MoveToElement();
                        if (isEmpty) Add('>', "");
                        break;
                    case XmlNodeType.EndElement:
                        AddText();
                        Add('>', "");
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                        text.Append(reader.Value);
                        break;
                }
            } while (reader.Read());

            return Convert.ToHexString(hash.GetHashAndReset());

            void AddText()
            {
                string content = text.ToString();
                text.Clear();
                if (!string.IsNullOrWhiteSpace(content)) Add('#', content.Replace("\r\n", "\n").Replace('\r', '\n'));
            }

            // With its kind and length, so that no content can look like another structure.
            void Add(char kind, string value)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(value);
                hash.AppendData([(byte)kind, .. BitConverter.GetBytes(bytes.Length)]);
                hash.AppendData(bytes);
            }
        }

        private static List<(string Name, string Value)> Attributes(XmlReader reader, bool isRoot)
        {
            List<(string, string)> attributes = [];
            while (reader.MoveToNextAttribute())
            {
                if (reader.Prefix == "xmlns" || reader.Name == "xmlns" || (isRoot && reader.Name == ProtectedAttribute)) continue;
                attributes.Add((reader.Name, reader.Value));
            }

            return attributes;
        }
    }
}
