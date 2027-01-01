using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Xml;
using HuherkoRemote.Config.Import;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Connection.Protocol.VNC;
using HuherkoRemote.Container;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Config.Serializers.MiscSerializers
{
    /// <summary>
    /// Reads the entries that Remote Desktop Manager exports as .rdm or .xml: a flat list of Connection elements, each with the path
    /// of its folder in Group. What an entry leaves out has the default value of Remote Desktop Manager, which is not always the one
    /// of this program, so only what is there is taken over.
    /// <para>
    /// Passwords are not imported: Remote Desktop Manager encrypts them.
    /// </para>
    /// </summary>
    [SupportedOSPlatform("windows")]
    public class RemoteDesktopManagerDeserializer
    {
        private const string EntryElement = "Connection";
        private const string FolderType = "Group";

        private readonly List<string> _skippedEntries = [];

        /// <summary>The entries that could not be imported, each with the reason.</summary>
        public IReadOnlyList<string> SkippedEntries => _skippedEntries;

        /// <summary>How many imported entries had a password.</summary>
        public int PasswordsNotImported { get; private set; }

        /// <summary>Whether this can be an export of Remote Desktop Manager. The root element of its versions has different names.</summary>
        internal static bool IsRootName(string name) => name is "ArrayOfConnection" or "RDMExport" or EntryElement;

        /// <returns>A folder with everything that could be imported.</returns>
        /// <exception cref="FileFormatException">This is no export of Remote Desktop Manager, or has no entry that can be read.</exception>
        public ContainerInfo Deserialize(XmlDocument document)
        {
            ArgumentNullException.ThrowIfNull(document);
            _skippedEntries.Clear();
            PasswordsNotImported = 0;

            XmlElement rootElement = document.DocumentElement;
            if (rootElement == null || !IsRootName(rootElement.Name)) throw new FileFormatException(Language.RdmImportNotAnExport);

            List<XmlElement> entries = FindEntries(rootElement);
            if (entries.Count == 0) throw new FileFormatException(Language.RdmImportNoEntries);

            ContainerInfo root = new();
            RdmFolders folders = new(root);
            for (int index = 0; index < entries.Count; index++)
            {
                string reason = Import(entries[index], folders);
                if (reason == null) continue;
                // Only the name is shown: another value can be a secret.
                string name = Text(entries[index], "Name");
                _skippedEntries.Add($"#{index + 1}{(name.Length == 0 ? "" : " " + name)}: {reason}");
            }

            return root;
        }

        // Not with XPath or GetElementsByTagName: an entry can have elements with the same name in it.
        private static List<XmlElement> FindEntries(XmlElement root) => root.Name == EntryElement
            ? [root]
            : root.ChildNodes.OfType<XmlElement>()
                  .SelectMany(element => element.Name == "Connections" ? element.ChildNodes.OfType<XmlElement>() : [element])
                  .Where(element => element.Name == EntryElement).ToList();

        /// <returns>Why the entry was not imported, or null if it was.</returns>
        private string Import(XmlElement entry, RdmFolders folders)
        {
            string name = Text(entry, "Name");
            string type = Text(entry, "ConnectionType");
            string[] path = RdmFolders.Split(Text(entry, "Group"));
            bool isFolder = type == FolderType;
            // The path of a folder includes the folder itself.
            if (isFolder && name.Length > 0 && path.LastOrDefault() != name) path = [.. path, name];
            if (path.Length > RdmFolders.MaxDepth) return string.Format(Language.RdmImportTooDeep, RdmFolders.MaxDepth);

            if (isFolder)
            {
                if (path.Length == 0) return Language.RdmImportNoName;
                SetDescription(folders.GetOrAdd(path), entry);
                return null;
            }

            if (Create(entry, type) is not { } connection) return string.Format(Language.RdmImportUnsupportedType, type);
            if (!SetAddress(connection, entry, type, out string address)) return string.Format(Language.RdmImportInvalidHost, address);

            connection.Name = name.Length > 0 ? name : connection.Hostname;
            SetDescription(connection, entry);
            SetLogin(connection, entry, type);
            if (connection.Protocol == ProtocolType.RDP) SetRdpOptions(connection, entry);
            folders.GetOrAdd(path).AddChild(connection);
            return null;
        }

        private static ConnectionInfo Create(XmlElement entry, string type)
        {
            ProtocolType protocol;
            switch (type)
            {
                case "RDPConfigured":
                    protocol = ProtocolType.RDP;
                    break;
                case "SSHShell":
                    protocol = ProtocolType.SSH2;
                    break;
                case "Telnet":
                    protocol = ProtocolType.Telnet;
                    break;
                case "VNC":
                    protocol = ProtocolType.VNC;
                    break;
                case "WebBrowser":
                    protocol = Text(entry, "WebBrowserUrl").StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? ProtocolType.HTTP : ProtocolType.HTTPS;
                    break;
                default:
                    return null;
            }

            ConnectionInfo connection = new() { Protocol = protocol };
            connection.SetDefaultPort();
            return connection;
        }

        /// <summary>The element with the options of the type.</summary>
        private static XmlElement OptionsOf(XmlElement entry, string type) => entry[type switch
        {
            "RDPConfigured" => "RDP",
            "VNC" => "VNC",
            "WebBrowser" => "Web",
            _ => "Terminal"
        }];

        private static bool SetAddress(ConnectionInfo connection, XmlElement entry, string type, out string address)
        {
            XmlElement options = OptionsOf(entry, type);
            if (type == "WebBrowser")
            {
                // The whole address, which the HTTP protocols open as it is. It has its own port.
                address = Text(entry, "WebBrowserUrl");
                connection.Hostname = address;
                if (address.Length > 0 && !address.Contains("://")) address = "https://" + address;
                return Uri.TryCreate(address, UriKind.Absolute, out Uri uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) && uri.Host.Length > 0;
            }

            if (type == "RDPConfigured" && Text(options, "RDPType") == "HyperV")
            {
                connection.UseVmId = true;
                connection.VmId = Text(options, "HyperVInstanceID");
                if (bool.TryParse(Text(options, "UseEnhancedSessionMode"), out bool isEnhanced)) connection.UseEnhancedMode = isEnhanced;
            }

            address = Text(entry, "Url");
            if (address.Length == 0) address = Text(options, "Host");
            string host = address;
            string port = FirstText(options, "HostPort", "Port");
            // An IPv6 address has colons as well.
            int colon = address.LastIndexOf(':');
            if (colon > 0 && Uri.CheckHostName(address) == UriHostNameType.Unknown)
            {
                host = address[..colon];
                port = address[(colon + 1)..];
                if (!int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return false;
            }

            if (Uri.CheckHostName(host) == UriHostNameType.Unknown) return false;
            connection.Hostname = host;
            if (int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number is > 0 and <= 65535)
                connection.Port = number;
            return true;
        }

        private void SetLogin(ConnectionInfo connection, XmlElement entry, string type)
        {
            XmlElement options = OptionsOf(entry, type);
            string windowsUser = type == "VNC" ? Text(options, "MsUser") : "";
            if (windowsUser.Length > 0)
            {
                connection.VNCAuthMode = ProtocolVNC.AuthMode.AuthWin;
                connection.Username = windowsUser;
                connection.Domain = Text(options, "MsDomain");
            }
            else
            {
                connection.Username = FirstText(options, "UserName", "Username");
                connection.Domain = Text(options, "Domain");
            }

            // Not those in MetaInformation, which are earlier ones.
            if (options != null && options.ChildNodes.OfType<XmlElement>()
                                          .Any(element => element.Name.EndsWith("Password", StringComparison.Ordinal) && element.InnerText.Length > 0
                                                          && !bool.TryParse(element.InnerText, out _)))
                PasswordsNotImported++;
        }

        private static void SetRdpOptions(ConnectionInfo connection, XmlElement entry)
        {
            XmlElement options = entry["RDP"];
            SetIf(entry, "Console", value => connection.UseConsoleSession = value);
            SetIf(entry, "UsesClipboard", value => connection.RedirectClipboard = value);
            SetIf(entry, "UsesPrinters", value => connection.RedirectPrinters = value);
            SetIf(entry, "UsesSerialPorts", value => connection.RedirectPorts = value);
            SetIf(entry, "UsesSmartDevices", value => connection.RedirectSmartCards = value);
            SetIf(entry, "UsesHardDrives", value => connection.RedirectDiskDrives = value ? RDPDiskDrives.Local : RDPDiskDrives.None);
            SetIf(entry, "DisableBitmapCache", value => connection.CacheBitmaps = !value);
            SetIf(entry, "DisableThemes", value => connection.DisplayThemes = !value);
            SetIf(entry, "DisableWallpaper", value => connection.DisplayWallpaper = !value);
            SetIf(entry, "DesktopComposition", value => connection.EnableDesktopComposition = value);
            SetIf(entry, "FontSmoothing", value => connection.EnableFontSmoothing = value);
            SetIf(options, "AudioCaptureRedirectionMode", value => connection.RedirectAudioCapture = value);
            SetIf(options, "EnableCredSSPSupport", value => connection.UseCredSsp = value);

            connection.Colors = Text(entry, "ScreenColor") switch
            {
                "C15Bits" => RDPColors.Colors15Bit,
                "C16Bits" => RDPColors.Colors16Bit,
                "C24Bits" => RDPColors.Colors24Bit,
                "C32Bits" => RDPColors.Colors32Bit,
                "C256" => RDPColors.Colors256,
                _ => connection.Colors
            };
            connection.RedirectSound = Text(entry, "SoundHook") switch
            {
                "LeaveAtRemoteComputer" => RDPSounds.LeaveAtRemoteComputer,
                "DoNotPlay" => RDPSounds.DoNotPlay,
                _ => connection.RedirectSound
            };
            connection.Resolution = Text(entry, "ScreenSize") switch
            {
                "FullScreen" => RDPResolutions.Fullscreen,
                "CurrentWorkAreaSize" or "CurrentScreenSize" => RDPResolutions.FitToWindow,
                _ => connection.Resolution
            };
            // Without the element, Remote Desktop Manager connects although it cannot verify the server. This program keeps its own default.
            connection.RDPAuthenticationLevel = Text(entry, "AuthentificationLevel") switch
            {
                "WarnMe" => AuthenticationLevel.WarnOnFailedAuth,
                "DontConnect" => AuthenticationLevel.AuthRequired,
                _ => connection.RDPAuthenticationLevel
            };

            string gateway = Text(options, "GatewayHostname");
            string usage = Text(options, "GatewayUsageMethod");
            if (gateway.Length == 0 || usage == "NoneDetect") return;
            connection.RDGatewayHostname = gateway;
            connection.RDGatewayUsageMethod = usage == "ModeDirect" ? RDGatewayUsageMethod.Always : RDGatewayUsageMethod.Detect;
            connection.RDGatewayUseConnectionCredentials =
                Text(options, "GatewayCredentialsSource") == "Smartcard" ? RDGatewayUseConnectionCredentials.SmartCard
                : bool.TryParse(Text(options, "PromptCredentialOnce"), out bool isShared) && isShared ? RDGatewayUseConnectionCredentials.Yes
                : RDGatewayUseConnectionCredentials.No;
            connection.RDGatewayUsername = Text(options, "GatewayUserName");
            connection.RDGatewayDomain = Text(options, "GatewayDomain");
        }

        // The default description of the settings stays otherwise.
        private static void SetDescription(ConnectionInfo node, XmlElement entry)
        {
            string description = Text(entry, "Description");
            if (description.Length > 0) node.Description = description;
            string macAddress = Text(entry["MetaInformation"], "MAC");
            if (macAddress.Length > 0) node.MacAddress = macAddress;
        }

        private static void SetIf(XmlElement element, string name, Action<bool> set)
        {
            if (bool.TryParse(Text(element, name), out bool value)) set(value);
        }

        private static string FirstText(XmlElement element, params string[] names) => names.Select(name => Text(element, name)).FirstOrDefault(text => text.Length > 0) ?? "";

        private static string Text(XmlElement element, string name) => element?[name]?.InnerText.Trim() ?? "";
    }
}
