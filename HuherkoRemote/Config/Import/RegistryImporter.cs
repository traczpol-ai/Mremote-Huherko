using System;
using System.Collections.Generic;
using System.Net;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;

namespace HuherkoRemote.Config.Import
{
    [SupportedOSPlatform("windows")]
    internal class RegistryImporter : IConnectionImporter<string>
    {
        public void Import(string regPath, ContainerInfo destinationContainer)
        {
            Import(regPath, destinationContainer, false);
        }

        public static void Import(string regPath, ContainerInfo destinationContainer, bool noop = false)
        {
            try
            {
                ContainerInfo importedNode = new()
                {
                    Name = "Imported from PuTTY",
                    IsContainer = true
                };

                List<string> skipped = [];

                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(regPath))
                {
                    if (key != null)
                    {
                        foreach (string sub in key.GetSubKeyNames())
                        {
                            if (sub == "Default%20Settings") continue;
                            using RegistryKey subkey = key.OpenSubKey(sub);
                            if (subkey?.GetValue("HostName") is not string hostname || hostname.Length == 0) continue;

                            string name = DecodeSessionName(sub);
                            string puttyProtocol = subkey.GetValue("Protocol") as string;
                            if (ToProtocol(puttyProtocol) is not { } protocol)
                            {
                                skipped.Add($"{name} ({puttyProtocol})");
                                continue;
                            }

                            ConnectionInfo connection = new()
                            {
                                Name = name,
                                Hostname = hostname,
                                Protocol = protocol,
                                Username = subkey.GetValue("UserName") as string ?? string.Empty
                            };

                            // PuTTY writes a DWORD, which arrives here as an int.
                            if (int.TryParse(subkey.GetValue("PortNumber")?.ToString(), out int port) && port != 0)
                                connection.Port = port;
                            else
                                connection.SetDefaultPort();

                            importedNode.AddChild(connection);
                        }
                    }
                }

                destinationContainer.AddChild(importedNode);

                if (skipped.Count > 0)
                {
                    Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg,
                        string.Format(Language.PuttyImportSessionsSkipped, string.Join(", ", skipped)));
                }
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage("Config.Import.Registry.Import() failed.", ex);
            }
        }

        private static ProtocolType? ToProtocol(string puttyProtocol)
        {
            return puttyProtocol?.ToLowerInvariant() switch
            {
                null or "" or "ssh" => ProtocolType.SSH2,
                "telnet" => ProtocolType.Telnet,
                "rlogin" => ProtocolType.Rlogin,
                "raw" => ProtocolType.RAW,
                _ => null
            };
        }

        /// <summary>
        /// Turns the name of a session key, in which PuTTY writes special characters as %XX, into the name that
        /// PuTTY shows. The bytes are in the ANSI code page of the system, or in UTF-8 when that is the code page.
        /// </summary>
        internal static string DecodeSessionName(string keyName)
        {
            // Only %XX is decoded: PuTTY does not write a space as '+'.
            byte[] encoded = Encoding.UTF8.GetBytes(keyName.Replace("+", "%2B"));
            byte[] bytes = WebUtility.UrlDecodeToBytes(encoded, 0, encoded.Length);
            try
            {
                return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
            }
            catch (DecoderFallbackException)
            {
                Encoding ansi = CodePagesEncodingProvider.Instance.GetEncoding(PuttyBase.GetSystemAnsiCodePage());
                return (ansi ?? Encoding.Latin1).GetString(bytes);
            }
        }
    }
}
