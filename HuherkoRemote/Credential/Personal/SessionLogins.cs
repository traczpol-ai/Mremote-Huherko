// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

namespace HuherkoRemote.Credential.Personal
{
    /// <summary>
    /// The logins of one open session, which its tab keeps for connecting again. They are only in memory.
    /// </summary>
    public sealed class SessionLogins
    {
        internal SessionLogin Server { get; init; }

        internal SessionLogin Gateway { get; init; }

        /// <summary>
        /// The user chose another login only for this session. It comes before everything that is saved, also before a password
        /// vault, and nothing of it is remembered.
        /// </summary>
        internal bool IsOnlyForSession { get; init; }

        /// <summary>For the SSH connection that this one is tunneled through</summary>
        internal SessionLogins Tunnel { get; init; }
    }

    /// <param name="Destination">Where the user meant it to go</param>
    /// <param name="IsRemembered">It comes from the store, where it can have changed meanwhile.</param>
    internal sealed record SessionLogin(PersonalLogin Login, string Destination, bool IsRemembered);
}
