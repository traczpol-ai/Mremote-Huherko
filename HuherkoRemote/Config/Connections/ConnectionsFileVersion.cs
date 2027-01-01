using System;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml;
using HuherkoRemote.Security;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Config.Connections
{
    /// <summary>
    /// What was in a connections file when its list was loaded from it or last saved to it. Another program, computer or a
    /// synchronized folder has changed the file since then if something else is in it now.
    /// <para>
    /// The content decides and not the time of the file, which a synchronized folder or a network share can change on its own.
    /// </para>
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class ConnectionsFileVersion(string path, byte[] content)
    {
        private const int ReadAttempts = 5;
        private const int MillisecondsBetweenAttempts = 100;

        public byte[] Content { get; } = content;

        /// <summary>The text of the file, as <see cref="File.ReadAllText(string)"/> reads it.</summary>
        public string Text
        {
            get
            {
                using StreamReader reader = new(new MemoryStream(Content, false), Encoding.UTF8, true);
                return reader.ReadToEnd();
            }
        }

        /// <returns>Null if there is no file.</returns>
        /// <exception cref="IOException">The file cannot be read now, so nothing is known about it.</exception>
        public static ConnectionsFileVersion Read(string path)
        {
            for (int attempt = 1;; attempt++)
            {
                try
                {
                    using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using MemoryStream content = new();
                    stream.CopyTo(content);
                    return new ConnectionsFileVersion(path, content.ToArray());
                }
                catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
                {
                    return null;
                }
                catch (IOException) when (attempt < ReadAttempts)
                {
                    // Another program saves or synchronizes it at this moment.
                    Thread.Sleep(MillisecondsBetweenAttempts);
                }
            }
        }

        public bool IsOf(string otherPath) => string.Equals(Path.GetFullPath(path), Path.GetFullPath(otherPath), StringComparison.OrdinalIgnoreCase);

        public bool HasSameBytes(ConnectionsFileVersion other) => Content.AsSpan().SequenceEqual(other.Content);

        /// <summary>
        /// Whether the connections are the same, although the files differ: every save encrypts the passwords anew. Which folders are
        /// expanded does not count.
        /// </summary>
        /// <param name="password">The password of the list that is open.</param>
        public bool HasSameConnections(ConnectionsFileVersion other, SecureString password)
        {
            try
            {
                return ReadPlain(password) is { } mine && other.ReadPlain(password) is { } theirs && XNode.DeepEquals(mine, theirs);
            }
            catch (Exception)
            {
                // A damaged file, one in another format or for another Windows account. The reader has logged the details.
                return false;
            }
        }

        private XElement ReadPlain(SecureString password)
        {
            // A newer format would only show a message that this program cannot open it.
            using (StringReader text = new(Text))
                if (ConnectionsFileFormatCopy.ReadVersion(text) is not { } version || version > XmlConnectionsFileFormat30.Version) return null;

            bool isTried = false;
            ConnectionTreeModel connections = new XmlConnectionsDeserializer(TryPassword).Deserialize(Text, true);
            if (connections == null) return null;

            RootNodeInfo root = connections.RootNodes.OfType<RootNodeInfo>().First();
            // Somebody without the password has changed it. The user is asked about such a file when it is opened.
            if (root.Content == ConnectionListContent.Changed) return null;

            PlainText plainText = new();
            XDocument document = new XmlConnectionsDocumentCompiler(plainText, new XmlConnectionNodeSerializer29(plainText, password, new SaveFilter()))
                .CompileDocument(connections, false);
            foreach (XElement element in document.Descendants()) element.SetAttributeValue("Expanded", null);
            document.Root!.SetAttributeValue("Protected", root.PasswordString);
            return document.Root;

            Optional<SecureString> TryPassword()
            {
                if (isTried) return Optional<SecureString>.Empty;
                isTried = true;
                return password;
            }
        }

        // Only for comparing in memory.
        private sealed class PlainText : ICryptographyProvider
        {
            public int BlockSizeInBytes => 0;
            public BlockCipherEngines CipherEngine => BlockCipherEngines.AES;
            public BlockCipherModes CipherMode => BlockCipherModes.GCM;
            public int KeyDerivationIterations { get; set; }
            public string Encrypt(string plainText, SecureString encryptionKey) => plainText;
            public string Decrypt(string cipherText, SecureString decryptionKey) => cipherText;
        }
    }

    /// <summary>The file was not saved, because another program has changed it since it was opened.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class ConnectionsFileChangedException(string path, ConnectionsFileVersion current)
        : IOException($"{path} was changed by another program")
    {
        /// <summary>What is in the file now.</summary>
        public ConnectionsFileVersion Current { get; } = current;
    }
}
