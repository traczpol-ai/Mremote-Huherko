// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System.Runtime.Versioning;
using HuherkoRemote.Connection;

namespace HuherkoRemote.Credential.Personal
{
    /// <summary>
    /// The logins of a connection that the database has for everyone. While every user has logins of their own, they are
    /// neither used nor changed: a save writes back what was loaded, whatever the connection contains meanwhile.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class SharedLogins
    {
        private static readonly SharedLogins None = new();

        public string Username { get; private init; } = "";
        public string Domain { get; private init; } = "";
        public string Password { get; private init; } = "";
        public string RDGatewayUsername { get; private init; } = "";
        public string RDGatewayDomain { get; private init; } = "";
        public string RDGatewayPassword { get; private init; } = "";
        public string RDGatewayAccessToken { get; private init; } = "";
        public string VNCProxyUsername { get; private init; } = "";
        public string VNCProxyPassword { get; private init; } = "";

        /// <summary>
        /// Takes the passwords out of a connection that was just loaded. It has to be before the connection gets its
        /// folder, from which it would show inherited values. The user names stay: they are what a user is offered first,
        /// and choose the secret in a password vault.
        /// </summary>
        public static void TakeFrom(ConnectionInfo info)
        {
            info.SharedLogins = Of(info);
            info.Password = info.RDGatewayPassword = info.RDGatewayAccessToken = info.VNCProxyPassword = "";
        }

        /// <summary>What a save writes to the database for the connection.</summary>
        public static SharedLogins ToSave(ConnectionInfo info, bool hasPersonalLogins)
        {
            SharedLogins current = Of(info);
            if (!hasPersonalLogins) return current;

            // A new or imported connection has none, also if it came with a password.
            SharedLogins loaded = info.SharedLogins ?? None;
            SharedLogins login = PersonalLogins.HasOwnLogin(info) ? loaded : current;
            SharedLogins gateway = PersonalLogins.HasOwnGatewayLogin(info) ? loaded : current;
            return new SharedLogins
            {
                Username = login.Username,
                Domain = login.Domain,
                Password = loaded.Password,
                RDGatewayUsername = gateway.RDGatewayUsername,
                RDGatewayDomain = gateway.RDGatewayDomain,
                RDGatewayPassword = loaded.RDGatewayPassword,
                RDGatewayAccessToken = loaded.RDGatewayAccessToken,
                VNCProxyUsername = loaded.VNCProxyUsername,
                VNCProxyPassword = loaded.VNCProxyPassword
            };
        }

        private static SharedLogins Of(ConnectionInfo info) => new()
        {
            Username = info.Username,
            Domain = info.Domain,
            Password = info.Password,
            RDGatewayUsername = info.RDGatewayUsername,
            RDGatewayDomain = info.RDGatewayDomain,
            RDGatewayPassword = info.RDGatewayPassword,
            RDGatewayAccessToken = info.RDGatewayAccessToken,
            VNCProxyUsername = info.VNCProxyUsername,
            VNCProxyPassword = info.VNCProxyPassword
        };
    }
}
