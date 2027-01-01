using System;
using System.Security;

namespace HuherkoRemote.Security.MasterPassword
{
    /// <summary>What the user is asked and told about the master password. Replaced by tests.</summary>
    internal interface IMasterPasswordWindows
    {
        /// <returns>Null if the user cancelled.</returns>
        SecureString AskExisting(ConnectionListIdentity list);

        /// <summary>
        /// The password of the login of the database is protected by another master password. Asks for the password of the login itself.
        /// </summary>
        /// <returns>Null if the user cancelled.</returns>
        SecureString AskDatabaseLogin(ConnectionListIdentity list, string user);

        /// <summary>Says why the list needs a master password and asks for one.</summary>
        /// <param name="isNewList">There are no connections yet.</param>
        /// <returns>Null if the user does not want to set one.</returns>
        SecureString AskNew(ConnectionListIdentity list, bool isNewList);

        /// <summary>Says that a master password can only be changed, and asks for another one.</summary>
        SecureString AskChanged(ConnectionListIdentity list);

        /// <summary>The chosen password is the default key, which everybody knows.</summary>
        void RefuseDefault();

        HelloAnswer OfferHello();

        void ShowHelloFailed();

        /// <summary>The list cannot be written, so it stays without a master password.</summary>
        void WarnReadOnly(ConnectionListIdentity list);

        void ShowNotSaved(ConnectionListIdentity list, Exception error);

        /// <summary>The list has a master password now.</summary>
        /// <returns>Whether to delete the copy that has none. Never for a copy of a database, which has the new one.</returns>
        bool ShowProtected(ConnectionListIdentity list, string copy);
    }

    internal enum HelloAnswer
    {
        Later,
        Yes,
        Never
    }
}
