// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using HuherkoRemote.App;
using HuherkoRemote.App.Info;
using HuherkoRemote.Connection;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Connection.Protocol.RDP;
using HuherkoRemote.Container;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security.SymmetricEncryption;
using HuherkoRemote.Tree.Root;

namespace HuherkoRemote.Credential.Personal
{
    /// <summary>
    /// The logins that every user has for himself in a shared list, see <see cref="RootNodeInfo.PersonalLoginsDatabaseId"/>.
    /// A session gets them in a copy of its connection, so they never are in the list that is saved.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class PersonalLogins
    {
        internal const string FileName = "personalLogins.json";

        private const string AwsPluginId = "mRp.AWS";

        internal static IPersonalLoginStore Store { get; set; } =
            new FilePersonalLoginStore(Path.Combine(SettingsFileInfo.SettingsPath, FileName), new DpapiCryptographyProvider());

        internal static ILoginPrompt Prompt { get; set; } = new LoginPrompt();

        /// <summary>The database whose list contains the connection, or null if its logins are saved with it as usual.</summary>
        internal static string DatabaseOf(ConnectionInfo info) => (info?.GetRootParent() as RootNodeInfo)?.PersonalLoginsDatabaseId;

        /// <summary>False if a password vault gives the login. The user name then belongs to the shared settings, because it can choose the secret.</summary>
        internal static bool HasOwnLogin(ConnectionInfo info) =>
            info.ExternalCredentialProvider == ExternalCredentialProvider.None || !CanUseVault(info);

        internal static bool HasOwnGatewayLogin(ConnectionInfo info) =>
            RdpProtocol.GatewayCredentialProvider(info) == ExternalCredentialProvider.None;

        /// <summary>Whether the property of the connection cannot be edited, because every user has a login of their own.</summary>
        internal static bool IsLocked(ConnectionInfo info, string property)
        {
            if (info is RootNodeInfo || DatabaseOf(info) == null) return false;

            return property switch
            {
                nameof(ConnectionInfo.Password) or nameof(ConnectionInfo.RDGatewayPassword) or nameof(ConnectionInfo.RDGatewayAccessToken)
                    or nameof(ConnectionInfo.VNCProxyUsername) or nameof(ConnectionInfo.VNCProxyPassword) => true,
                nameof(ConnectionInfo.Username) or nameof(ConnectionInfo.Domain) => HasOwnLogin(info),
                nameof(ConnectionInfo.RDGatewayUsername) or nameof(ConnectionInfo.RDGatewayDomain) => HasOwnGatewayLogin(info),
                _ => false
            };
        }

        /// <summary>Finds the logins for a new session, or asks for them.</summary>
        /// <param name="tunnel">The SSH connection that this one is tunneled through, or null</param>
        /// <param name="earlier">The logins of the session that is opened again, or null</param>
        /// <returns>False if the user does not want to go on.</returns>
        internal static bool Resolve(ConnectionInfo info, ConnectionInfo tunnel, ConnectionInfo.Force force, SessionLogins earlier, out SessionLogins logins)
        {
            logins = null;
            SessionLogins tunnelLogins = null;
            if (tunnel != null && !Resolve(tunnel, null, ConnectionInfo.Force.None, earlier?.Tunnel, out tunnelLogins))
                return false;

            SessionLogin server = null;
            SessionLogin gateway = null;
            bool isOnlyForSession = earlier?.IsOnlyForSession == true;
            if (!force.HasFlag(ConnectionInfo.Force.NoCredentials)
                && (!(isOnlyForSession
                        ? ResolveOnlyForSession(info, tunnel, earlier.Server, out server)
                        : Resolve(info, tunnel, PersonalLoginKind.Server, earlier?.Server, out server))
                    || !Resolve(info, tunnel, PersonalLoginKind.Gateway, earlier?.Gateway, out gateway)))
                return false;

            if (server != null || gateway != null || tunnelLogins != null)
                logins = new SessionLogins { Server = server, Gateway = gateway, Tunnel = tunnelLogins, IsOnlyForSession = isOnlyForSession };
            return true;
        }

        /// <summary>Whether a new session of the connection would ask something.</summary>
        internal static bool NeedsAnswer(ConnectionInfo info, ConnectionInfo tunnel) =>
            (tunnel != null && NeedsAnswer(tunnel, null)) || Enum.GetValues<PersonalLoginKind>().Any(kind =>
            {
                if (DatabaseOf(info) is not { } databaseId || !CanUse(info, kind)) return false;
                StoredLogin stored = FindNearest(info, databaseId, kind);
                return stored == null ? NeedsLogin(info, kind) : !stored.Approvals.Contains(Approval(info, Destination(info, tunnel, kind)));
            });

        /// <summary>A copy of the connection with the logins of the session, or the connection itself if it needs none.</summary>
        internal static ConnectionInfo Apply(ConnectionInfo info, SessionLogins logins)
        {
            if (logins?.Server == null && logins?.Gateway == null) return info;

            ConnectionInfo session = info.Clone();
            if (logins.Server != null)
            {
                session.Username = logins.Server.Login.Username;
                session.Domain = logins.Server.Login.Domain;
                session.Password = logins.Server.Login.Password;
                // Or the login from the vault would be used instead.
                if (logins.IsOnlyForSession)
                    session.ExternalCredentialProvider = ExternalCredentialProvider.None;
            }

            if (logins.Gateway != null)
            {
                session.RDGatewayUsername = logins.Gateway.Login.Username;
                session.RDGatewayDomain = logins.Gateway.Login.Domain;
                session.RDGatewayPassword = logins.Gateway.Login.Password;
            }

            return session;
        }

        /// <summary>Whether another login makes a difference for the connection. A saved session of PuTTY brings its own.</summary>
        internal static bool CanUseOtherLogin(ConnectionInfo info) =>
            info is not (null or ContainerInfo or PuttySessionInfo) && CanSendLogin(info.Protocol);

        /// <summary>
        /// Lets the user enter a login for one session of the connection, in any list. It only is in memory, for opening the
        /// session again from its tab.
        /// </summary>
        /// <returns>Null if the user does not want to go on.</returns>
        internal static SessionLogins AskOnlyForSession(ConnectionInfo info) =>
            AskOnlyForSession(info, ConnectionInitiator.FindSshTunnel(info)) is { } server
                ? new SessionLogins { Server = server, IsOnlyForSession = true }
                : null;

        private static SessionLogin AskOnlyForSession(ConnectionInfo info, ConnectionInfo tunnel)
        {
            string destination = Destination(info, tunnel, PersonalLoginKind.Server);
            string text = string.Format(Language.OtherLoginForSession, LoginPrompt.Printable(info.Name), LoginPrompt.Printable(destination));
            LoginAnswer answer = Prompt.Ask(new LoginQuestion(Language.ConnectWithOtherLogin, text, new PersonalLogin("", "", ""), false, Language.OtherLoginHelp));
            return answer == null ? null : new SessionLogin(answer.Login, destination, false);
        }

        /// <summary>The login was typed for one server. If the connection leads elsewhere meanwhile, it is asked for again.</summary>
        private static bool ResolveOnlyForSession(ConnectionInfo info, ConnectionInfo tunnel, SessionLogin earlier, out SessionLogin login)
        {
            login = earlier != null && earlier.Destination == Destination(info, tunnel, PersonalLoginKind.Server) ? earlier : AskOnlyForSession(info, tunnel);
            return login != null;
        }

        /// <summary>
        /// For external tools and plugins, which are started without a session: a copy with the remembered login, if the
        /// user has already agreed to send it to this server. Nothing is asked.
        /// </summary>
        internal static ConnectionInfo WithRememberedLogin(ConnectionInfo info)
        {
            string databaseId = DatabaseOf(info);
            if (databaseId == null || info is ContainerInfo || !HasOwnLogin(info)) return info;

            StoredLogin stored = FindNearest(info, databaseId, PersonalLoginKind.Server);
            string address = Address(info);
            // The tool goes to the server itself, not through the tunnel or the gateway.
            bool isApproved = stored != null && stored.Approvals.Any(approval =>
                approval == Approval(info, address) || (approval.StartsWith(Approval(info, ""), StringComparison.Ordinal) && approval.EndsWith(" > " + address, StringComparison.Ordinal)));
            return isApproved
                ? Apply(info, new SessionLogins { Server = new SessionLogin(stored.Login, address, true) })
                : info;
        }

        internal static bool IsRememberedFor(ConnectionInfo node) =>
            DatabaseOf(node) is { } databaseId && Enum.GetValues<PersonalLoginKind>().Any(kind => Store.Find(new PersonalLoginKey(databaseId, node.ConstantID, kind)) != null);

        /// <summary>Lets the user enter or change the login that is remembered for the connection or folder.</summary>
        internal static void Edit(ConnectionInfo node, PersonalLoginKind kind)
        {
            string databaseId = DatabaseOf(node);
            if (databaseId == null) return;

            PersonalLoginKey key = new(databaseId, node.ConstantID, kind);
            List<ConnectionInfo> connections = node is ContainerInfo folder ? folder.GetRecursiveChildList().Where(child => child is not ContainerInfo).ToList() : [node];
            string text = node is ContainerInfo
                ? string.Format(kind == PersonalLoginKind.Gateway ? Language.PersonalLoginForGatewaysBelow : Language.PersonalLoginForFolder, LoginPrompt.Printable(node.Name))
                : string.Format(kind == PersonalLoginKind.Gateway ? Language.PersonalLoginForGateway : Language.PersonalLoginForConnection,
                                LoginPrompt.Printable(node.Name), LoginPrompt.Printable(Destination(node, ConnectionInitiator.FindSshTunnel(node), kind)));
            LoginAnswer answer = Prompt.Ask(new LoginQuestion(Language.PersonalLogin, text, Store.Find(key)?.Login ?? Suggested(node, kind), false, Language.PersonalLoginStoredHelp));
            if (answer == null) return;

            Remember(key, new StoredLogin(answer.Login, connections.Select(connection =>
                Approval(connection, Destination(connection, ConnectionInitiator.FindSshTunnel(connection), kind)))));
        }

        internal static void Forget(ConnectionInfo node)
        {
            if (DatabaseOf(node) is not { } databaseId) return;
            try
            {
                foreach (PersonalLoginKind kind in Enum.GetValues<PersonalLoginKind>())
                    Store.Remove(new PersonalLoginKey(databaseId, node.ConstantID, kind));
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(Language.PersonalLoginNotSaved, ex, logOnly: false);
            }
        }

        /// <summary>Forgets the logins of what is not in the list any more.</summary>
        internal static void ForgetMissing(RootNodeInfo root)
        {
            HashSet<string> nodes = root.GetRecursiveChildList().Select(node => node.ConstantID).ToHashSet(StringComparer.Ordinal);
            // An empty list is more likely a mistake that someone corrects soon.
            if (nodes.Count == 0) return;

            nodes.Add(root.ConstantID);
            try
            {
                Store.RemoveMissing(root.PersonalLoginsDatabaseId, nodes);
            }
            catch (Exception ex)
            {
                // The list can be used all the same.
                Runtime.MessageCollector.AddExceptionMessage(Language.PersonalLoginNotSaved, ex, MessageClass.WarningMsg);
            }
        }

        private static bool Resolve(ConnectionInfo info, ConnectionInfo tunnel, PersonalLoginKind kind, SessionLogin earlier, out SessionLogin login)
        {
            login = null;
            string databaseId = DatabaseOf(info);
            if (databaseId == null || !CanUse(info, kind)) return true;

            string destination = Destination(info, tunnel, kind);
            // What was typed for the session is used again, but not for another server.
            if (earlier is { IsRemembered: false } && earlier.Destination == destination)
            {
                login = earlier;
                return true;
            }

            StoredLogin stored = FindNearest(info, databaseId, kind, out string nodeId);
            if (stored != null)
            {
                string approval = Approval(info, destination);
                DestinationAnswer answer = stored.Approvals.Contains(approval)
                    ? DestinationAnswer.Send
                    : Prompt.Confirm(info.Name, destination, stored.Login.DisplayName);
                if (answer == DestinationAnswer.Cancel) return false;
                if (answer == DestinationAnswer.Send)
                {
                    if (!stored.Approvals.Contains(approval))
                        Remember(new PersonalLoginKey(databaseId, nodeId, kind), stored.With(approval));
                    login = new SessionLogin(stored.Login, destination, true);
                    return true;
                }
            }
            else if (!NeedsLogin(info, kind))
            {
                return true;
            }

            string text = string.Format(kind == PersonalLoginKind.Gateway ? Language.PersonalLoginForGateway : Language.PersonalLoginForConnection,
                                        LoginPrompt.Printable(info.Name), LoginPrompt.Printable(destination));
            LoginAnswer typed = Prompt.Ask(new LoginQuestion(Language.PersonalLogin, text, stored == null ? Suggested(info, kind) : new PersonalLogin("", "", ""), true, Language.PersonalLoginRememberHelp));
            if (typed == null) return false;

            bool isRemembered = typed.Remember
                && Remember(new PersonalLoginKey(databaseId, info.ConstantID, kind), new StoredLogin(typed.Login, [Approval(info, destination)]));
            login = new SessionLogin(typed.Login, destination, isRemembered);
            return true;
        }

        /// <returns>False if it could not be saved. The session can use the login all the same.</returns>
        private static bool Remember(PersonalLoginKey key, StoredLogin login)
        {
            try
            {
                Store.Save(key, login);
                return true;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(Language.PersonalLoginNotSaved, ex, logOnly: false);
                return false;
            }
        }

        private static StoredLogin FindNearest(ConnectionInfo info, string databaseId, PersonalLoginKind kind) =>
            FindNearest(info, databaseId, kind, out _);

        /// <summary>The login of the connection itself, or else of the nearest folder above it that has one.</summary>
        private static StoredLogin FindNearest(ConnectionInfo info, string databaseId, PersonalLoginKind kind, out string nodeId)
        {
            for (ConnectionInfo node = info; node != null; node = node.Parent)
            {
                nodeId = node.ConstantID;
                if (Store.Find(new PersonalLoginKey(databaseId, nodeId, kind)) is { } stored) return stored;
            }

            nodeId = null;
            return null;
        }

        /// <summary>The user name in the shared list is only a suggestion.</summary>
        private static PersonalLogin Suggested(ConnectionInfo node, PersonalLoginKind kind) => kind == PersonalLoginKind.Gateway
            ? new PersonalLogin(node.RDGatewayUsername, node.RDGatewayDomain, "")
            : new PersonalLogin(node is RootNodeInfo ? "" : node.Username, node is RootNodeInfo ? "" : node.Domain, "");

        /// <summary>Only these protocols read a login from a password vault.</summary>
        private static bool CanUseVault(ConnectionInfo info) =>
            info is ContainerInfo || info.Protocol is ProtocolType.RDP or ProtocolType.SSH1 or ProtocolType.SSH2;

        private static bool CanUse(ConnectionInfo info, PersonalLoginKind kind) => kind == PersonalLoginKind.Gateway
            ? UsesGateway(info) && info.RDGatewayUseConnectionCredentials == RDGatewayUseConnectionCredentials.No && HasOwnGatewayLogin(info)
            : HasOwnLogin(info) && CanSendLogin(info.Protocol);

        private static bool CanSendLogin(ProtocolType protocol) =>
            protocol is not (ProtocolType.Telnet or ProtocolType.Rlogin or ProtocolType.RAW or ProtocolType.HTTP or ProtocolType.HTTPS);

        /// <summary>
        /// Whether to ask if nothing is remembered. The other protocols often need no login: a distribution of WSL, a program,
        /// or a server that gets the ticket of the Windows account.
        /// </summary>
        private static bool NeedsLogin(ConnectionInfo info, PersonalLoginKind kind) =>
            kind == PersonalLoginKind.Gateway || info.Protocol switch
            {
                ProtocolType.RDP => !info.UseRestrictedAdmin && !info.UseRCG && !info.UseEntraSso,
                ProtocolType.SSH1 or ProtocolType.SSH2 or ProtocolType.VNC or ProtocolType.ARD or ProtocolType.PowerShell or ProtocolType.AnyDesk
                    or ProtocolType.WinBox => true,
                _ => false
            };

        private static bool UsesGateway(ConnectionInfo info) =>
            info.Protocol == ProtocolType.RDP && info.RDGatewayUsageMethod != RDGatewayUsageMethod.Never;

        /// <summary>The servers that see the login, for the user to read as well.</summary>
        private static string Destination(ConnectionInfo info, ConnectionInfo tunnel, PersonalLoginKind kind)
        {
            if (kind == PersonalLoginKind.Gateway) return Normalized(info.RDGatewayHostname);

            List<string> route = [];
            if (tunnel != null) route.Add(Address(tunnel));
            if (UsesGateway(info) && info.RDGatewayUseConnectionCredentials == RDGatewayUseConnectionCredentials.Yes)
                route.Add(Normalized(info.RDGatewayHostname));
            route.Add(Address(info));
            return string.Join(" > ", route);
        }

        private static string Address(ConnectionInfo info)
        {
            // An instance in EC2 gets another address with every start, but stays the same server.
            string host = Runtime.PluginService.AddressResolversOf(info) is [AwsPluginId]
                ? $"EC2 {info.GetPluginProperty(Plugins.LegacyPluginDataMigrator.AwsRegionKey)}/{info.GetPluginProperty(Plugins.LegacyPluginDataMigrator.AwsInstanceIdKey)}"
                : info.Hostname;
            return $"{Normalized(host)}:{info.Port}";
        }

        private static string Normalized(string host) => (host ?? "").Trim().ToLowerInvariant();

        private static string Approval(ConnectionInfo info, string destination) => $"{info.ConstantID}|{destination}";
    }
}
