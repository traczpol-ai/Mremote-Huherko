using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security;
using System.Windows.Forms;
using System.Xml;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.Http;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Connection.Protocol.Terminal;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Plugins;
using HuherkoRemote.Security;
using HuherkoRemote.Security.Factories;
using HuherkoRemote.Security.KeyDerivation;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Dialogs;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security.SymmetricEncryption;
using System.Runtime.Versioning;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Xml
{
    [SupportedOSPlatform("windows")]
    public class XmlConnectionsDeserializer(Func<Optional<SecureString>>? authenticationRequestor = null) : IDeserializer<string, ConnectionTreeModel>
    {
        // Marker written to the root element's KeyProtection attribute by XmlRootNodeSerializer when
        // the file was saved with DPAPI protection.
        private const string DpapiKeyProtectionMarker = "Dpapi";
        private const string PluginDataElement = "PluginData";

        private XmlDocument _xmlDocument;
        private double _confVersion;
        private XmlConnectionsDecryptor _decryptor;
        private bool _isDpapiProtected;
        // The key of a file in format 3.0, kept only while that file is being read.
        private DerivedKeyCryptographyProvider? _fileKeyProvider;

        /// <summary>True when the file just read is protected with DPAPI instead of a key derived from a password.</summary>
        internal bool IsDpapiProtected => _isDpapiProtected;
        private readonly string ConnectionFileName = "";
        // Must match the newest version written by XmlConnectionSerializerFactory,
        // otherwise the app refuses to open files it saved itself
        internal const double MaxSupportedConfVersion = XmlConnectionsFileFormat30.VersionNumber;
        private readonly RootNodeInfo _rootNodeInfo = new(RootNodeType.Connection);
        // Ids handed out while reading the current file, to keep each one unique.
        private readonly HashSet<string> _connectionIds = new(StringComparer.Ordinal);

        // The nodes whose options for checking the RDP server were missing or not valid.
        private readonly HashSet<XmlNode> _withoutServerCheck = [];

        public Func<Optional<SecureString>>? AuthenticationRequestor { get; set; } = authenticationRequestor;

        public ConnectionTreeModel Deserialize(string xml)
        {
            return Deserialize(xml, false);
        }

        public ConnectionTreeModel Deserialize(string xml, bool import)
        {
            if (string.IsNullOrEmpty(xml)) return null;
            try
            {
                _connectionIds.Clear();
                _withoutServerCheck.Clear();
                _confVersion = 0;
                // Without the password there is nothing to read, as in later formats.
                if (!LoadXmlConnectionData(xml))
                    return null;
                ValidateConnectionFileVersion();

                XmlElement rootXmlElement = _xmlDocument.DocumentElement;
                InitializeRootNode(rootXmlElement);
                CreateDecryptor(_rootNodeInfo, rootXmlElement);
                ConnectionTreeModel connectionTreeModel = new();
                connectionTreeModel.AddRootNode(_rootNodeInfo);

                if (_isDpapiProtected)
                {
                    string dpapiProtectedString = _xmlDocument.DocumentElement?.Attributes["Protected"]?.Value;
                    _decryptor.VerifyDpapiProtectedRoot(dpapiProtectedString);
                }
                else if (_confVersion > 1.3)
                {
                    string protectedString = _xmlDocument.DocumentElement?.Attributes["Protected"]?.Value;
                    if (!_decryptor.ConnectionsFileIsAuthentic(protectedString, _rootNodeInfo.PasswordString.ConvertToSecureString()))
                    {
                        return null;
                    }
                }

                if (_confVersion >= 2.6)
                {
                    bool fullFileEncryptionValue = rootXmlElement.GetAttributeAsBool("FullFileEncryption");
                    if (fullFileEncryptionValue)
                    {
                        string decryptedContent = _decryptor.Decrypt(rootXmlElement.InnerText);
                        SecureXmlHelper.ThrowIfFragmentTooDeep(decryptedContent);
                        rootXmlElement.InnerXml = decryptedContent;
                    }
                }

                _rootNodeInfo.Content = CheckMark(rootXmlElement);
                AddNodesFromXmlRecursive(_xmlDocument.DocumentElement, _rootNodeInfo);
                if (_withoutServerCheck.Count > 0)
                    Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.XmlRdpServerCheckMissing, _withoutServerCheck.Count));

                if (!import)
                    Runtime.ConnectionsService.IsConnectionsFileLoaded = true;

                return connectionTreeModel;
            }
            catch (Exception ex)
            {
                // A file that cannot be imported leaves the loaded one as it was, so edits to it
                // keep being saved.
                if (!import)
                    Runtime.ConnectionsService.IsConnectionsFileLoaded = false;
                Runtime.MessageCollector.AddExceptionStackTrace(Language.LoadFromXmlFailed, ex);
                throw;
            }
            finally
            {
                _fileKeyProvider?.Dispose();
                _fileKeyProvider = null;
            }
        }

        /// <summary>Whether the file is as this program saved it, once its password is known.</summary>
        private ConnectionListContent CheckMark(XmlElement root)
        {
            // Earlier formats have no mark and no encryption that would protect one.
            if (_confVersion < 2.6) return ConnectionListContent.NotMarked;
            string value = _decryptor.Decrypt(root.GetAttribute("Protected"));
            using XmlNodeReader reader = new(root);
            return ConnectionsFileMark.Check(value, reader);
        }

        /// <summary>False when the whole file is encrypted and was not decrypted.</summary>
        private bool LoadXmlConnectionData(string connections)
        {
            CreateDecryptor(new RootNodeInfo(RootNodeType.Connection));
            // Formats up to 2.5 could encrypt the whole file, which is found out by trying to
            // decrypt content that has no XML declaration. A file of format 3.0 is never tried.
            if (!XmlConnectionsFileFormat30.IsClaimedByDocument(connections))
                connections = _decryptor.LegacyFullFileDecrypt(connections);
            if (connections == "")
                return false;

            _xmlDocument = SecureXmlHelper.LoadXmlFromString(connections);
            return true;
        }

        private void ValidateConnectionFileVersion()
        {
            if (_xmlDocument.DocumentElement != null && _xmlDocument.DocumentElement.HasAttribute("ConfVersion"))
                _confVersion = Convert.ToDouble(_xmlDocument.DocumentElement.Attributes["ConfVersion"]?.Value.Replace(",", "."), CultureInfo.InvariantCulture);
            else
                Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.OldConffile);

            if (XmlConnectionsFileFormat30.IsSupportedVersion(_confVersion)) return;
            ShowIncompatibleVersionDialogBox();
            throw new Exception($"Incompatible connection file format (file format version {_confVersion}).");
        }

        private void ShowIncompatibleVersionDialogBox()
        {
            new TaskPrompt("Incompatible connection file format")
            {
                Content = $"The format of this connection file is not supported. Please upgrade to a newer version of {Application.ProductName}.",
                Details = string.Join(Environment.NewLine, ConnectionFileName, $"File Format Version: {_confVersion}", $"Highest Supported Version: {MaxSupportedConfVersion}"),
                Icon = MessageBoxIcon.Error
            }.Show(FrmMain.Default);
        }

        private void InitializeRootNode(XmlElement connectionsRootElement)
        {
            _rootNodeInfo.Name = connectionsRootElement?.Attributes["Name"]?.Value.Trim();
        }

        private void CreateDecryptor(RootNodeInfo rootNodeInfo, XmlElement? connectionsRootElement = null)
        {
            _isDpapiProtected = false;
            if (connectionsRootElement != null)
            {
                Func<string, string?> attribute = name => connectionsRootElement.Attributes[name]?.Value;
                if (XmlConnectionsFileFormat30.IsClaimedBy(attribute))
                {
                    _fileKeyProvider = XmlConnectionsFileFormat30.CreateCryptographyProvider(attribute);
                    XmlConnectionsFileFormat30.ValidateContent(connectionsRootElement, _fileKeyProvider.CipherMode);
                    _decryptor = new XmlConnectionsDecryptor(_fileKeyProvider, rootNodeInfo)
                    {
                        AuthenticationRequestor = AuthenticationRequestor
                    };
                    return;
                }
            }

            _isDpapiProtected = connectionsRootElement?.GetAttributeAsString("KeyProtection") == DpapiKeyProtectionMarker;

            if (_isDpapiProtected)
            {
                _decryptor = new XmlConnectionsDecryptor(new DpapiCryptographyProvider(), rootNodeInfo)
                {
                    AuthenticationRequestor = AuthenticationRequestor
                };
            }
            else if (_confVersion >= 2.6)
            {
                BlockCipherEngines engine = connectionsRootElement.GetAttributeAsEnum<BlockCipherEngines>("EncryptionEngine");
                BlockCipherModes mode = connectionsRootElement.GetAttributeAsEnum<BlockCipherModes>("BlockCipherMode");
                // A number is accepted as a value even if no name belongs to it.
                if (!Enum.IsDefined(engine))
                    throw new ConnectionFileFormatException("The EncryptionEngine attribute of the connections file is not known.");
                if (!Enum.IsDefined(mode))
                    throw new ConnectionFileFormatException("The BlockCipherMode attribute of the connections file is not known.");
                int keyDerivationIterations = connectionsRootElement.GetAttributeAsInt("KdfIterations");
                if (keyDerivationIterations < Pkcs5S2KeyGenerator.MinimumIterations)
                    throw new ConnectionFileFormatException(
                        $"The KdfIterations attribute of the connections file must be a number of at least {Pkcs5S2KeyGenerator.MinimumIterations}.");
                if (keyDerivationIterations > CryptoProviderFactoryFromXml.MaximumKeyDerivationIterations)
                    throw new ConnectionFileFormatException(
                        $"The KdfIterations attribute of the connections file must not be higher than {CryptoProviderFactoryFromXml.MaximumKeyDerivationIterations}.");

                _decryptor = new XmlConnectionsDecryptor(engine, mode, rootNodeInfo)
                {
                    AuthenticationRequestor = AuthenticationRequestor,
                    KeyDerivationIterations = keyDerivationIterations
                };
            }
            else
            {
                _decryptor = new XmlConnectionsDecryptor(_rootNodeInfo)
                {
                    AuthenticationRequestor = AuthenticationRequestor
                };
            }
        }

        private void AddNodesFromXmlRecursive(XmlNode parentXmlNode, ContainerInfo parentContainer)
        {
            try
            {
                if (!parentXmlNode.HasChildNodes) return;
                foreach (XmlNode xmlNode in parentXmlNode.ChildNodes)
                {
                    // Belongs to the folder itself and is read with it.
                    if (xmlNode.Name == PluginDataElement) continue;

                    TreeNodeType nodeType = ReadNodeType(xmlNode);
                    switch (nodeType)
                    {
                        case TreeNodeType.Connection:
                            ConnectionInfo connectionInfo = GetConnectionInfoFromXml(xmlNode);
                            parentContainer.AddChild(connectionInfo);
                            break;
                        case TreeNodeType.Container:
                            ContainerInfo containerInfo;

                            if (_confVersion >= 0.9)
                            {
                                // Built with the Id from the file: CopyFrom cannot carry the read-only
                                // ConstantID, so a folder created first and filled in afterwards got a
                                // new Id on every load.
                                ConnectionInfo folderInfo = GetConnectionInfoFromXml(xmlNode);
                                containerInfo = new ContainerInfo(folderInfo.ConstantID);
                                containerInfo.CopyFrom(folderInfo);
                            }
                            else
                            {
                                containerInfo = new ContainerInfo();
                            }
                            if (_confVersion >= 0.8)
                            {
                                containerInfo.IsExpanded = xmlNode.GetAttributeAsBool("Expanded");
                                containerInfo.IsRootGroup = xmlNode.GetAttributeAsBool("IsRootGroup");
                            }

                            parentContainer.AddChild(containerInfo);
                            AddNodesFromXmlRecursive(xmlNode, containerInfo);
                            break;
                        default:
                            // Such as a PuTTY session, which belongs to PuTTY and not to the file.
                            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                                string.Format(Language.XmlNodeNotLoaded, xmlNode.GetAttributeAsString("Name"), nodeType));
                            break;
                    }
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionStackTrace(Language.AddNodeFromXmlFailed, ex);
                throw;
            }
        }

        /// <summary>
        /// The type of a node. Anything that would leave a part of the tree out fails the load: the next save
        /// would write the file without it.
        /// </summary>
        private static TreeNodeType ReadNodeType(XmlNode xmlNode)
        {
            if (xmlNode is not XmlElement)
                throw new ConnectionFileFormatException(Language.XmlTextBetweenNodes);

            string text = xmlNode.GetAttributeAsString("Type");
            TreeNodeType nodeType = TreeNodeType.Connection;
            if (!string.IsNullOrWhiteSpace(text) &&
                !(Enum.TryParse(text, true, out nodeType) && Enum.IsDefined(nodeType)))
                throw new ConnectionFileFormatException(string.Format(Language.XmlNodeTypeUnknown, xmlNode.GetAttributeAsString("Name"), text));

            if (nodeType == TreeNodeType.Connection && xmlNode.ChildNodes.OfType<XmlElement>().Any(child => child.Name != PluginDataElement))
                throw new ConnectionFileFormatException(string.Format(Language.XmlConnectionHasNodes, xmlNode.GetAttributeAsString("Name")));

            return nodeType;
        }

        private static RdpNetworkConnectionType ReadNetworkConnectionType(XmlNode xmlnode)
        {
            RdpNetworkConnectionType type = xmlnode.GetAttributeAsEnum("NetworkConnectionType", RdpNetworkConnectionType.Modem);
            return Enum.IsDefined(type) ? type : RdpNetworkConnectionType.Modem;
        }

        /// <summary>
        /// This program always writes the level, as did the one before it, so only a file that something else has written or changed
        /// lacks it. The first value of the enumeration would accept every server without a word.
        /// </summary>
        private AuthenticationLevel ReadAuthenticationLevel(XmlNode xmlnode)
        {
            if (Enum.TryParse(xmlnode.GetAttributeAsString("RDPAuthenticationLevel"), true, out AuthenticationLevel level) && Enum.IsDefined(level))
                return level;

            ReportWithoutServerCheck(xmlnode, "InheritRDPAuthenticationLevel");
            return AuthenticationLevel.WarnOnFailedAuth;
        }

        private bool ReadUseCredSsp(XmlNode xmlnode)
        {
            if (bool.TryParse(xmlnode.GetAttributeAsString("UseCredSsp"), out bool useCredSsp))
                return useCredSsp;

            ReportWithoutServerCheck(xmlnode, "InheritUseCredSsp");
            return true;
        }

        private void ReportWithoutServerCheck(XmlNode xmlnode, string inheritAttribute)
        {
            if (xmlnode.GetAttributeAsEnum<ProtocolType>("Protocol") == ProtocolType.RDP && !xmlnode.GetAttributeAsBool(inheritAttribute))
                _withoutServerCheck.Add(xmlnode);
        }

        private ConnectionInfo GetConnectionInfoFromXml(XmlNode xmlnode)
        {
            if (xmlnode?.Attributes == null)
                return null;

            string connectionId = xmlnode.GetAttributeAsString("Id");
            // A file can carry the same Id on two nodes, typically a copy that kept the original's
            // Id. Everything that looks a connection up by its Id would then only ever reach one of
            // them, so the later node gets a fresh Id, which the next save writes back.
            if (string.IsNullOrWhiteSpace(connectionId) || _connectionIds.Contains(connectionId))
                connectionId = Guid.NewGuid().ToString();
            _connectionIds.Add(connectionId);
            ConnectionInfo connectionInfo = new(connectionId);

            try
            {
                if (_confVersion >= 0.2)
                {
                    connectionInfo.Name = xmlnode.GetAttributeAsString("Name");
                    connectionInfo.Description = xmlnode.GetAttributeAsString("Descr");
                    connectionInfo.Hostname = xmlnode.GetAttributeAsString("Hostname");
                    connectionInfo.DisplayWallpaper = xmlnode.GetAttributeAsBool("DisplayWallpaper");
                    connectionInfo.DisplayThemes = xmlnode.GetAttributeAsBool("DisplayThemes");
                    connectionInfo.CacheBitmaps = xmlnode.GetAttributeAsBool("CacheBitmaps");

                    if (_confVersion < 1.1) //1.0 - 0.1
                    {
                        connectionInfo.Resolution = xmlnode.GetAttributeAsBool("Fullscreen")
                            ? RDPResolutions.Fullscreen
                            : RDPResolutions.SmartSize;
                    }

                    if (!Runtime.UseCredentialManager || _confVersion <= 2.6) // 0.2 - 2.6
                    {
                        connectionInfo.Username = xmlnode.GetAttributeAsString("Username");
                        connectionInfo.Password = _decryptor.Decrypt(xmlnode.GetAttributeAsString("Password"));
                        //connectionInfo.Password = _decryptor.Decrypt(xmlnode.GetAttributeAsString("Password")).ConvertToSecureString();
                        connectionInfo.Domain = xmlnode.GetAttributeAsString("Domain");
                    }
                }

                if (_confVersion >= 0.3)
                {
                    if (_confVersion < 0.7)
                    {
                        if (xmlnode.GetAttributeAsBool("UseVNC"))
                        {
                            connectionInfo.Protocol = ProtocolType.VNC;
                            connectionInfo.Port = xmlnode.GetAttributeAsInt("VNCPort");
                        }
                        else
                        {
                            connectionInfo.Protocol = ProtocolType.RDP;
                        }
                    }
                }
                else
                {
                    connectionInfo.Port = (int)RdpProtocol.Defaults.Port;
                    connectionInfo.Protocol = ProtocolType.RDP;
                }

                if (_confVersion >= 0.4)
                {
                    if (_confVersion < 0.7)
                    {
                        connectionInfo.Port = xmlnode.GetAttributeAsBool("UseVNC")
                            ? xmlnode.GetAttributeAsInt("VNCPort")
                            : xmlnode.GetAttributeAsInt("RDPPort");
                    }

                    connectionInfo.UseConsoleSession = xmlnode.GetAttributeAsBool("ConnectToConsole");
                }
                else
                {
                    if (_confVersion < 0.7)
                    {
                        if (xmlnode.GetAttributeAsBool("UseVNC"))
                            connectionInfo.Port = (int)ProtocolVNC.Defaults.Port;
                        else
                            connectionInfo.Port = (int)RdpProtocol.Defaults.Port;
                    }

                    connectionInfo.UseConsoleSession = false;
                }

                if (_confVersion >= 0.5)
                {
                    connectionInfo.RedirectPrinters = xmlnode.GetAttributeAsBool("RedirectPrinters");
                    connectionInfo.RedirectPorts = xmlnode.GetAttributeAsBool("RedirectPorts");
                    connectionInfo.RedirectSmartCards = xmlnode.GetAttributeAsBool("RedirectSmartCards");
                }
                else
                {
                    connectionInfo.RedirectDiskDrives = RDPDiskDrives.None;
                    connectionInfo.RedirectPrinters = false;
                    connectionInfo.RedirectPorts = false;
                    connectionInfo.RedirectSmartCards = false;
                }

                if (_confVersion >= 0.7)
                {
                    connectionInfo.Protocol = xmlnode.GetAttributeAsEnum<ProtocolType>("Protocol");
                    connectionInfo.Port = xmlnode.GetAttributeAsInt("Port");
                }

                if (_confVersion >= 1.0)
                {
                    connectionInfo.RedirectKeys = xmlnode.GetAttributeAsBool("RedirectKeys");
                }

                if (_confVersion >= 1.2)
                {
                    connectionInfo.PuttySession = xmlnode.GetAttributeAsString("PuttySession");
                }

                if (_confVersion >= 1.3)
                {
                    connectionInfo.Colors = xmlnode.GetAttributeAsEnum<RDPColors>("Colors");
                    connectionInfo.Resolution = xmlnode.GetAttributeAsEnum<RDPResolutions>("Resolution");
                    connectionInfo.RedirectSound = xmlnode.GetAttributeAsEnum<RDPSounds>("RedirectSound");
                    connectionInfo.RedirectAudioCapture = xmlnode.GetAttributeAsBool("RedirectAudioCapture");
                }
                else
                {
                    connectionInfo.Colors = xmlnode.GetAttributeAsInt("Colors") switch
                    {
                        0 => RDPColors.Colors256,
                        1 => RDPColors.Colors16Bit,
                        2 => RDPColors.Colors24Bit,
                        3 => RDPColors.Colors32Bit,
                        // ReSharper disable once RedundantCaseLabel
                        _ => RDPColors.Colors15Bit,
                    };
                    connectionInfo.RedirectSound = xmlnode.GetAttributeAsEnum<RDPSounds>("RedirectSound");
                    connectionInfo.RedirectAudioCapture = xmlnode.GetAttributeAsBool("RedirectAudioCapture");
                }

                if (_confVersion >= 1.3)
                {
                    connectionInfo.Inheritance.CacheBitmaps = xmlnode.GetAttributeAsBool("InheritCacheBitmaps");
                    connectionInfo.Inheritance.Colors = xmlnode.GetAttributeAsBool("InheritColors");
                    connectionInfo.Inheritance.Description = xmlnode.GetAttributeAsBool("InheritDescription");
                    connectionInfo.Inheritance.DisplayThemes = xmlnode.GetAttributeAsBool("InheritDisplayThemes");
                    connectionInfo.Inheritance.DisplayWallpaper = xmlnode.GetAttributeAsBool("InheritDisplayWallpaper");
                    connectionInfo.Inheritance.Icon = xmlnode.GetAttributeAsBool("InheritIcon");
                    connectionInfo.Inheritance.Panel = xmlnode.GetAttributeAsBool("InheritPanel");
                    connectionInfo.Inheritance.TabColor = xmlnode.GetAttributeAsBool("InheritTabColor");
                    connectionInfo.Inheritance.ConnectionFrameColor = xmlnode.GetAttributeAsBool("InheritConnectionFrameColor");
                    connectionInfo.Inheritance.Port = xmlnode.GetAttributeAsBool("InheritPort");
                    connectionInfo.Inheritance.Protocol = xmlnode.GetAttributeAsBool("InheritProtocol");
                    connectionInfo.Inheritance.PuttySession = xmlnode.GetAttributeAsBool("InheritPuttySession");
                    connectionInfo.Inheritance.RedirectDiskDrives = xmlnode.GetAttributeAsBool("InheritRedirectDiskDrives");
                    connectionInfo.Inheritance.RedirectKeys = xmlnode.GetAttributeAsBool("InheritRedirectKeys");
                    connectionInfo.Inheritance.RedirectPorts = xmlnode.GetAttributeAsBool("InheritRedirectPorts");
                    connectionInfo.Inheritance.RedirectPrinters = xmlnode.GetAttributeAsBool("InheritRedirectPrinters");
                    connectionInfo.Inheritance.RedirectSmartCards = xmlnode.GetAttributeAsBool("InheritRedirectSmartCards");
                    connectionInfo.Inheritance.RedirectSound = xmlnode.GetAttributeAsBool("InheritRedirectSound");
                    connectionInfo.Inheritance.RedirectAudioCapture = xmlnode.GetAttributeAsBool("InheritRedirectAudioCapture");
                    connectionInfo.Inheritance.Resolution = xmlnode.GetAttributeAsBool("InheritResolution");
                    connectionInfo.Inheritance.UseConsoleSession = xmlnode.GetAttributeAsBool("InheritUseConsoleSession");

                    if (!Runtime.UseCredentialManager || _confVersion <= 2.6) // 1.3 - 2.6
                    {
                        connectionInfo.Inheritance.Domain = xmlnode.GetAttributeAsBool("InheritDomain");
                        connectionInfo.Inheritance.Password = xmlnode.GetAttributeAsBool("InheritPassword");
                        connectionInfo.Inheritance.Username = xmlnode.GetAttributeAsBool("InheritUsername");
                    }

                    connectionInfo.Icon = xmlnode.GetAttributeAsString("Icon");
                    connectionInfo.Panel = xmlnode.GetAttributeAsString("Panel");
                    connectionInfo.TabColor = xmlnode.GetAttributeAsString("TabColor");
                    connectionInfo.ConnectionFrameColor = xmlnode.GetAttributeAsEnum<ConnectionFrameColor>("ConnectionFrameColor");
                }
                else
                {
                    if (xmlnode.GetAttributeAsBool("Inherit"))
                        connectionInfo.Inheritance.TurnOnInheritanceCompletely();
                    connectionInfo.Icon = xmlnode.GetAttributeAsString("Icon").Replace(".ico", "");
                    connectionInfo.Panel = Language.General;
                }

                if (_confVersion >= 1.5)
                {
                    connectionInfo.PleaseConnect = xmlnode.GetAttributeAsBool("Connected");
                }

                if (_confVersion >= 1.6)
                {
                    connectionInfo.PreExtApp = xmlnode.GetAttributeAsString("PreExtApp");
                    connectionInfo.PostExtApp = xmlnode.GetAttributeAsString("PostExtApp");
                    connectionInfo.Inheritance.PreExtApp = xmlnode.GetAttributeAsBool("InheritPreExtApp");
                    connectionInfo.Inheritance.PostExtApp = xmlnode.GetAttributeAsBool("InheritPostExtApp");
                }

                if (_confVersion >= 1.7)
                {
                    connectionInfo.VNCCompression = xmlnode.GetAttributeAsEnum<ProtocolVNC.Compression>("VNCCompression");
                    connectionInfo.VNCEncoding = xmlnode.GetAttributeAsEnum<ProtocolVNC.Encoding>("VNCEncoding");
                    connectionInfo.VNCAuthMode = xmlnode.GetAttributeAsEnum<ProtocolVNC.AuthMode>("VNCAuthMode");
                    connectionInfo.VNCProxyType = xmlnode.GetAttributeAsEnum<ProtocolVNC.ProxyType>("VNCProxyType");
                    connectionInfo.VNCProxyIP = xmlnode.GetAttributeAsString("VNCProxyIP");
                    connectionInfo.VNCProxyPort = xmlnode.GetAttributeAsInt("VNCProxyPort");
                    connectionInfo.VNCProxyUsername = xmlnode.GetAttributeAsString("VNCProxyUsername");
                    connectionInfo.VNCProxyPassword = _decryptor.Decrypt(xmlnode.GetAttributeAsString("VNCProxyPassword"));
                    connectionInfo.VNCColors = xmlnode.GetAttributeAsEnum<ProtocolVNC.Colors>("VNCColors");
                    connectionInfo.VNCSmartSizeMode = xmlnode.GetAttributeAsEnum<ProtocolVNC.SmartSizeMode>("VNCSmartSizeMode");
                    connectionInfo.VNCViewOnly = xmlnode.GetAttributeAsBool("VNCViewOnly");
                    connectionInfo.Inheritance.VNCCompression = xmlnode.GetAttributeAsBool("InheritVNCCompression");
                    connectionInfo.Inheritance.VNCEncoding = xmlnode.GetAttributeAsBool("InheritVNCEncoding");
                    connectionInfo.Inheritance.VNCAuthMode = xmlnode.GetAttributeAsBool("InheritVNCAuthMode");
                    connectionInfo.Inheritance.VNCProxyType = xmlnode.GetAttributeAsBool("InheritVNCProxyType");
                    connectionInfo.Inheritance.VNCProxyIP = xmlnode.GetAttributeAsBool("InheritVNCProxyIP");
                    connectionInfo.Inheritance.VNCProxyPort = xmlnode.GetAttributeAsBool("InheritVNCProxyPort");
                    connectionInfo.Inheritance.VNCProxyUsername = xmlnode.GetAttributeAsBool("InheritVNCProxyUsername");
                    connectionInfo.Inheritance.VNCProxyPassword = xmlnode.GetAttributeAsBool("InheritVNCProxyPassword");
                    connectionInfo.Inheritance.VNCColors = xmlnode.GetAttributeAsBool("InheritVNCColors");
                    connectionInfo.Inheritance.VNCSmartSizeMode = xmlnode.GetAttributeAsBool("InheritVNCSmartSizeMode");
                    connectionInfo.Inheritance.VNCViewOnly = xmlnode.GetAttributeAsBool("InheritVNCViewOnly");
                }

                if (_confVersion >= 1.8)
                {
                    connectionInfo.RDPAuthenticationLevel = ReadAuthenticationLevel(xmlnode);
                    connectionInfo.Inheritance.RDPAuthenticationLevel = xmlnode.GetAttributeAsBool("InheritRDPAuthenticationLevel");
                }

                if (_confVersion >= 1.9)
                {
                    connectionInfo.RenderingEngine = xmlnode.GetAttributeAsEnum<HTTPBase.RenderingEngine>("RenderingEngine");
                    connectionInfo.TerminalBackend = xmlnode.GetAttributeAsEnum<TerminalBackend>("TerminalBackend");
                    connectionInfo.MacAddress = xmlnode.GetAttributeAsString("MacAddress");
                    connectionInfo.Inheritance.RenderingEngine = xmlnode.GetAttributeAsBool("InheritRenderingEngine");
                    connectionInfo.Inheritance.TerminalBackend = xmlnode.GetAttributeAsBool("InheritTerminalBackend");
                    connectionInfo.Inheritance.MacAddress = xmlnode.GetAttributeAsBool("InheritMacAddress");
                }

                if (_confVersion >= 2.0)
                {
                    connectionInfo.UserField = xmlnode.GetAttributeAsString("UserField");
                    connectionInfo.Inheritance.UserField = xmlnode.GetAttributeAsBool("InheritUserField");
                }

                if (_confVersion >= 2.1)
                {
                    connectionInfo.ExtApp = xmlnode.GetAttributeAsString("ExtApp");
                    connectionInfo.Inheritance.ExtApp = xmlnode.GetAttributeAsBool("InheritExtApp");
                }

                if (_confVersion >= 2.2)
                {
                    // Get settings
                    connectionInfo.RDGatewayUsageMethod = xmlnode.GetAttributeAsEnum<RDGatewayUsageMethod>("RDGatewayUsageMethod");
                    connectionInfo.RDGatewayHostname = xmlnode.GetAttributeAsString("RDGatewayHostname");
                    connectionInfo.RDGatewayUseConnectionCredentials = xmlnode.GetAttributeAsEnum<RDGatewayUseConnectionCredentials>("RDGatewayUseConnectionCredentials");
                    connectionInfo.RDGatewayUsername = xmlnode.GetAttributeAsString("RDGatewayUsername");
                    connectionInfo.RDGatewayPassword = _decryptor.Decrypt(xmlnode.GetAttributeAsString("RDGatewayPassword"));
                    connectionInfo.RDGatewayAccessToken = _decryptor.Decrypt(xmlnode.GetAttributeAsString("RDGatewayAccessToken"));
                    connectionInfo.RDGatewayDomain = xmlnode.GetAttributeAsString("RDGatewayDomain");

                    // Get inheritance settings
                    connectionInfo.Inheritance.RDGatewayUsageMethod = xmlnode.GetAttributeAsBool("InheritRDGatewayUsageMethod");
                    connectionInfo.Inheritance.RDGatewayHostname = xmlnode.GetAttributeAsBool("InheritRDGatewayHostname");
                    connectionInfo.Inheritance.RDGatewayUseConnectionCredentials = xmlnode.GetAttributeAsBool("InheritRDGatewayUseConnectionCredentials");
                    connectionInfo.Inheritance.RDGatewayUsername = xmlnode.GetAttributeAsBool("InheritRDGatewayUsername");
                    connectionInfo.Inheritance.RDGatewayPassword = xmlnode.GetAttributeAsBool("InheritRDGatewayPassword");
                    connectionInfo.Inheritance.RDGatewayAccessToken = xmlnode.GetAttributeAsBool("InheritRDGatewayAccessToken");
                    connectionInfo.Inheritance.RDGatewayDomain = xmlnode.GetAttributeAsBool("InheritRDGatewayDomain");
                }

                if (_confVersion >= 2.3)
                {
                    // Get settings
                    connectionInfo.EnableFontSmoothing = xmlnode.GetAttributeAsBool("EnableFontSmoothing");
                    connectionInfo.EnableDesktopComposition = xmlnode.GetAttributeAsBool("EnableDesktopComposition");

                    // Get inheritance settings
                    connectionInfo.Inheritance.EnableFontSmoothing = xmlnode.GetAttributeAsBool("InheritEnableFontSmoothing");
                    connectionInfo.Inheritance.EnableDesktopComposition = xmlnode.GetAttributeAsBool("InheritEnableDesktopComposition");
                }

                if (_confVersion >= 2.4)
                {
                    connectionInfo.UseCredSsp = ReadUseCredSsp(xmlnode);
                    connectionInfo.Inheritance.UseCredSsp = xmlnode.GetAttributeAsBool("InheritUseCredSsp");
                }

                if (_confVersion >= 2.5)
                {
                    connectionInfo.LoadBalanceInfo = xmlnode.GetAttributeAsString("LoadBalanceInfo");
                    connectionInfo.AutomaticResize = xmlnode.GetAttributeAsBool("AutomaticResize");
                    connectionInfo.Inheritance.LoadBalanceInfo = xmlnode.GetAttributeAsBool("InheritLoadBalanceInfo");
                    connectionInfo.Inheritance.AutomaticResize = xmlnode.GetAttributeAsBool("InheritAutomaticResize");
                }

                if (_confVersion >= 2.6)
                {
                    connectionInfo.SoundQuality = xmlnode.GetAttributeAsEnum<RDPSoundQuality>("SoundQuality");
                    connectionInfo.Inheritance.SoundQuality = xmlnode.GetAttributeAsBool("InheritSoundQuality");
                    connectionInfo.RDPMinutesToIdleTimeout = xmlnode.GetAttributeAsInt("RDPMinutesToIdleTimeout");
                    connectionInfo.Inheritance.RDPMinutesToIdleTimeout = xmlnode.GetAttributeAsBool("InheritRDPMinutesToIdleTimeout");
                    connectionInfo.RDPAlertIdleTimeout = xmlnode.GetAttributeAsBool("RDPAlertIdleTimeout");
                    connectionInfo.Inheritance.RDPAlertIdleTimeout = xmlnode.GetAttributeAsBool("InheritRDPAlertIdleTimeout");
                }

                if (_confVersion >= 2.7)
                {
                    connectionInfo.RedirectClipboard = xmlnode.GetAttributeAsBool("RedirectClipboard");
                    connectionInfo.Favorite = xmlnode.GetAttributeAsBool("Favorite");
                    connectionInfo.UseVmId = xmlnode.GetAttributeAsBool("UseVmId");
                    connectionInfo.VmId = xmlnode.GetAttributeAsString("VmId");
                    connectionInfo.UseEnhancedMode = xmlnode.GetAttributeAsBool("UseEnhancedMode");
                    connectionInfo.RdpVersion = xmlnode.GetAttributeAsEnum("RdpVersion", RdpVersion.Highest);
                    connectionInfo.SSHTunnelConnectionName = xmlnode.GetAttributeAsString("SSHTunnelConnectionName");
                    connectionInfo.OpeningCommand = xmlnode.GetAttributeAsString("OpeningCommand");
                    connectionInfo.SSHOptions = xmlnode.GetAttributeAsString("SSHOptions");
                    connectionInfo.RDPStartProgram = xmlnode.GetAttributeAsString("StartProgram");
                    connectionInfo.RDPStartProgramWorkDir = xmlnode.GetAttributeAsString("StartProgramWorkDir");
                    connectionInfo.DisableFullWindowDrag = xmlnode.GetAttributeAsBool("DisableFullWindowDrag");
                    connectionInfo.DisableMenuAnimations = xmlnode.GetAttributeAsBool("DisableMenuAnimations");
                    connectionInfo.DisableCursorShadow = xmlnode.GetAttributeAsBool("DisableCursorShadow");
                    connectionInfo.DisableCursorBlinking = xmlnode.GetAttributeAsBool("DisableCursorBlinking");
                    connectionInfo.RDPStartProgram = xmlnode.GetAttributeAsString("StartProgram");
                    connectionInfo.RDPStartProgramWorkDir = xmlnode.GetAttributeAsString("StartProgramWorkDir");
                    connectionInfo.Inheritance.RedirectClipboard = xmlnode.GetAttributeAsBool("InheritRedirectClipboard");
                    connectionInfo.Inheritance.Favorite = xmlnode.GetAttributeAsBool("InheritFavorite");
                    connectionInfo.Inheritance.RdpVersion = xmlnode.GetAttributeAsBool("InheritRdpVersion");
                    connectionInfo.Inheritance.UseVmId = xmlnode.GetAttributeAsBool("InheritUseVmId");
                    connectionInfo.Inheritance.VmId = xmlnode.GetAttributeAsBool("InheritVmId");
                    connectionInfo.Inheritance.UseEnhancedMode = xmlnode.GetAttributeAsBool("InheritUseEnhancedMode");
                    connectionInfo.Inheritance.SSHTunnelConnectionName = xmlnode.GetAttributeAsBool("InheritSSHTunnelConnectionName");
                    connectionInfo.Inheritance.OpeningCommand = xmlnode.GetAttributeAsBool("InheritOpeningCommand");
                    connectionInfo.Inheritance.SSHOptions = xmlnode.GetAttributeAsBool("InheritSSHOptions");
                    connectionInfo.Inheritance.DisableFullWindowDrag = xmlnode.GetAttributeAsBool("InheritDisableFullWindowDrag");
                    connectionInfo.Inheritance.DisableMenuAnimations = xmlnode.GetAttributeAsBool("InheritDisableMenuAnimations");
                    connectionInfo.Inheritance.DisableCursorShadow = xmlnode.GetAttributeAsBool("InheritDisableCursorShadow");
                    connectionInfo.Inheritance.DisableCursorBlinking = xmlnode.GetAttributeAsBool("InheritDisableCursorBlinking");
                    connectionInfo.ExternalCredentialProvider = xmlnode.GetAttributeAsEnum("ExternalCredentialProvider", ExternalCredentialProvider.None);
                    connectionInfo.Inheritance.ExternalCredentialProvider = xmlnode.GetAttributeAsBool("InheritExternalCredentialProvider");
                    connectionInfo.UserViaAPI = xmlnode.GetAttributeAsString("UserViaAPI");
                    connectionInfo.Inheritance.UserViaAPI = xmlnode.GetAttributeAsBool("InheritUserViaAPI");
                    connectionInfo.ExternalAddressProvider = xmlnode.GetAttributeAsEnum("ExternalAddressProvider", ExternalAddressProvider.None);
                    connectionInfo.VaultOpenbaoMount = xmlnode.GetAttributeAsString("VaultOpenbaoMount");
                    connectionInfo.VaultOpenbaoRole = xmlnode.GetAttributeAsString("VaultOpenbaoRole");
                    connectionInfo.VaultOpenbaoSecretEngine = xmlnode.GetAttributeAsEnum("VaultOpenbaoSecretEngine", VaultOpenbaoSecretEngine.Kv);
                    connectionInfo.EC2InstanceId = xmlnode.GetAttributeAsString("EC2InstanceId");
                    connectionInfo.EC2Region = xmlnode.GetAttributeAsString("EC2Region");
                    connectionInfo.ReplacePluginProperties(PluginConnectionDataSerializer.Deserialize(xmlnode.SelectSingleNode(PluginDataElement)?.InnerText ?? string.Empty));
                    LegacyPluginDataMigrator.Migrate(connectionInfo);
                    connectionInfo.UseRestrictedAdmin = xmlnode.GetAttributeAsBool("UseRestrictedAdmin");
                    connectionInfo.Inheritance.UseRestrictedAdmin = xmlnode.GetAttributeAsBool("InheritUseRestrictedAdmin");
                    connectionInfo.UseRCG = xmlnode.GetAttributeAsBool("UseRCG");
                    connectionInfo.Inheritance.UseRCG = xmlnode.GetAttributeAsBool("InheritUseRCG");
                    connectionInfo.UseRedirectionServerName = xmlnode.GetAttributeAsBool("UseRedirectionServerName");
                    connectionInfo.Inheritance.UseRedirectionServerName = xmlnode.GetAttributeAsBool("InheritUseRedirectionServerName");
                    connectionInfo.RDGatewayExternalCredentialProvider = xmlnode.GetAttributeAsEnum("RDGatewayExternalCredentialProvider", ExternalCredentialProvider.None);
                    connectionInfo.RDGatewayUserViaAPI = xmlnode.GetAttributeAsString("RDGatewayUserViaAPI");
                    connectionInfo.Inheritance.RDGatewayExternalCredentialProvider = xmlnode.GetAttributeAsBool("InheritRDGatewayExternalCredentialProvider");
                    connectionInfo.Inheritance.RDGatewayUserViaAPI = xmlnode.GetAttributeAsBool("InheritRDGatewayUserViaAPI");
                }
                else
                {
                    // Files older than 2.7 (mRemoteNG 1.76 and earlier) have no RedirectClipboard attribute. Those
                    // versions never set the option, so the RDP client shared the clipboard by default. Keep it shared
                    // instead of falling back to ConDefaultRedirectClipboard (false), which silently disabled copy and
                    // paste for every upgraded connection.
                    connectionInfo.RedirectClipboard = true;
                }

                if (_confVersion >= 2.9)
                {
                    connectionInfo.Color = xmlnode.GetAttributeAsString("Color");
                    connectionInfo.Inheritance.Color = xmlnode.GetAttributeAsBool("InheritColor");
                    connectionInfo.RedirectWebAuthn = xmlnode.GetAttributeAsBool("RedirectWebAuthn");
                    connectionInfo.Inheritance.RedirectWebAuthn = xmlnode.GetAttributeAsBool("InheritRedirectWebAuthn");
                    connectionInfo.UseEntraSso = xmlnode.GetAttributeAsBool("UseEntraSso");
                    connectionInfo.Inheritance.UseEntraSso = xmlnode.GetAttributeAsBool("InheritUseEntraSso");
                }

                // Missing from files saved before the option existed, whatever their version: keep the type
                // those builds always connected with rather than the default for new connections
                connectionInfo.NetworkConnectionType = ReadNetworkConnectionType(xmlnode);
                connectionInfo.Inheritance.NetworkConnectionType = xmlnode.GetAttributeAsBool("InheritNetworkConnectionType");

                // Files saved before the option existed always shared the clipboard, and go on doing so
                connectionInfo.VNCRedirectClipboard = xmlnode.GetAttributeAsBool("VNCRedirectClipboard", true);
                connectionInfo.Inheritance.VNCRedirectClipboard = xmlnode.GetAttributeAsBool("InheritVNCRedirectClipboard");

                switch (_confVersion)
                {
                    case >= 2.8:
                        connectionInfo.RedirectDiskDrives = xmlnode.GetAttributeAsEnum<RDPDiskDrives>("RedirectDiskDrives");
                        connectionInfo.RedirectDiskDrivesCustom = xmlnode.GetAttributeAsString("RedirectDiskDrivesCustom");
                        connectionInfo.Inheritance.RedirectDiskDrivesCustom = xmlnode.GetAttributeAsBool("InheritRedirectDiskDrivesCustom");
                        connectionInfo.EnvironmentTags = xmlnode.GetAttributeAsString("EnvironmentTags");
                        connectionInfo.Inheritance.EnvironmentTags = xmlnode.GetAttributeAsBool("InheritEnvironmentTags");
                        connectionInfo.UserFields = xmlnode.GetAttributeAsString("UserFields");
                        connectionInfo.Inheritance.UserFields = xmlnode.GetAttributeAsBool("InheritUserFields");
                        break;

                    case >= 0.5:
                    {
                        // used to be boolean
                        bool tmpRedirect = xmlnode.GetAttributeAsBool("RedirectDiskDrives");
                        connectionInfo.RedirectDiskDrives = tmpRedirect ? RDPDiskDrives.Local : RDPDiskDrives.None;
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                // A connection loaded without some of its settings would be saved back without them,
                // so one that cannot be read fails the whole load and the file stays as it is.
                Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, string.Format(Language.GetConnectionInfoFromXmlFailed, connectionInfo.Name, ConnectionFileName, ex.Message));
                throw;
            }

            return connectionInfo;
        }
    }
}