// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;

namespace HuherkoRemote.Credential.Personal
{
    /// <summary>What a person signs in to a server with. Not a record: the text of a record would contain the password.</summary>
    public sealed class PersonalLogin(string username, string domain, string password)
    {
        public string Username { get; } = username ?? "";

        public string Domain { get; } = domain ?? "";

        public string Password { get; } = password ?? "";

        /// <summary>For questions to the user. Never contains the password.</summary>
        public string DisplayName => Domain.Length == 0 ? Username : $"{Domain}\\{Username}";
    }

    /// <summary>What a login is for. The names are saved.</summary>
    public enum PersonalLoginKind
    {
        Server,
        Gateway
    }

    /// <param name="DatabaseId">The database with the shared list</param>
    /// <param name="NodeId">The ConstantID of the connection or folder. Names change, and are not unique.</param>
    public readonly record struct PersonalLoginKey(string DatabaseId, string NodeId, PersonalLoginKind Kind);

    /// <summary>A login that is remembered for a connection, or for a folder and everything below it.</summary>
    /// <param name="approvals">
    /// The connections and servers that the user agreed to send it to. Others can change the shared list, so the login
    /// does not go anywhere else without a question.
    /// </param>
    public sealed class StoredLogin(PersonalLogin login, IEnumerable<string> approvals)
    {
        public PersonalLogin Login { get; } = login ?? throw new ArgumentNullException(nameof(login));

        public IReadOnlySet<string> Approvals { get; } = approvals.ToHashSet(StringComparer.Ordinal);

        internal StoredLogin With(string approval) => new(Login, Approvals.Append(approval));
    }
}
