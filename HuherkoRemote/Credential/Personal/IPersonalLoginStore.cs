// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System.Collections.Generic;

namespace HuherkoRemote.Credential.Personal
{
    /// <summary>
    /// Keeps the logins of one user on this computer. They never go to the database with the shared list. How they are
    /// protected is up to the implementation.
    /// </summary>
    public interface IPersonalLoginStore
    {
        /// <returns>Null if nothing is remembered there, or if it cannot be read.</returns>
        StoredLogin Find(PersonalLoginKey key);

        void Save(PersonalLoginKey key, StoredLogin login);

        /// <returns>False if there was none.</returns>
        bool Remove(PersonalLoginKey key);

        /// <summary>Forgets the logins of connections and folders that are not in the list of the database any more.</summary>
        void RemoveMissing(string databaseId, IReadOnlySet<string> nodeIds);
    }
}
