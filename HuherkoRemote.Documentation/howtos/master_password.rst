.. _master_password:

*********************************
Master Password and Windows Hello
*********************************
Huherko Remote encrypts the passwords in your connection list with a key that comes from the **master password**. Every list needs one,
connections files as well as databases. The program asks for it each time it opens a list.

Without a master password, earlier versions and mRemoteNG used a default key that everybody can look up. Huherko Remote still reads such
lists, but it does not save any with this key.

.. warning::

   Nobody can recover a forgotten master password, and nobody can read the stored passwords without it. Keep it in a safe place.

Lists without a master password
===============================
When you open a list that has none, for example after your data was taken over from mRemoteNG, Huherko Remote asks you to set one. Your
connections and passwords stay.

- **Connections file:** The file is first copied as it is, next to it, with a name such as ``confCons.xml.v2.9.bak`` or
  ``confCons.xml.v3.0.bak``. Then it is saved with the master password and read back. If that fails, the old file is put back. Older
  programs cannot open the new file.
- **Database:** A copy of the list, with the new master password, is saved on this computer as ``database-<time>.xml`` in the data folder.
  **Everybody who uses the list needs the master password from then on**, so agree on it first. If another user sets one at the same
  time, only the first one counts.
- **If you do not set one,** the list is closed without any change. You can try again, open another file or exit the program. Another list
  that is open stays open.
- **A read-only list** (the file, or the option "Read only" of the database) cannot get a master password. It is opened with a warning,
  and nothing is saved to it.

The copy of the file, and earlier backups, still have the default key. Delete them as soon as you have checked your connections. The window
that tells you about the copy can do it for you.

Changing the master password
============================
Select the root node of the connection tree and set **Password protect** to *No*. The master password cannot be turned off, so Huherko
Remote asks for another one instead. The list is saved with it. Earlier copies keep the old one.

Unlocking with Windows Hello
============================
After you have typed the master password, Huherko Remote offers to use Windows Hello on this computer: your face, fingerprint or PIN
takes the place of typing. The master password stays valid and is still needed

- on other computers, and for other Windows users of this computer,
- in remote desktop sessions, without Windows Hello, or if your administrator does not allow it,
- in the portable edition,
- after Windows Hello was reset, or after the master password was changed elsewhere.

Windows Hello is not only a question in front of a stored password. The master password is encrypted with a key that comes from a signature
of Windows Hello, which Windows only makes after it has recognized you. The result is also protected with DPAPI for your Windows account.
It is kept in ``windows-hello.json`` in the data folder. Turning the option off in **Options → Security** deletes this file.

Locking with the computer
=========================
When you lock your computer, Huherko Remote hides its windows and asks for the master password or Windows Hello when you are back. Your open
connections are not closed or disconnected. You can turn this off in **Options → Security**.

This keeps others from using the program on your unlocked computer. It does not remove the passwords from the memory of the running program;
exit it if you need that. A window of a full-screen remote desktop connection may stay visible, but cannot be used until you have
unlocked the program.

Passwords in the options
========================
The options hold passwords too: the login of the database, of the update proxy and of the default credentials. The installed edition protects
them with DPAPI for your Windows account. The portable edition has no account to rely on, so there the master password protects them:

- They are encrypted with a random key, and the key with the master password of the list that is open. Passwords from earlier versions, which
  everybody could decrypt, are converted when you open a list.
- With a database, Huherko Remote asks for the master password before it connects, because the login is protected by it. If the master password
  was changed by somebody else in the meantime, cancel the question and type the password of the login.
- If you work with several lists, open the other one in the same session once. From then on both master passwords open the passwords.
- Without a master password, that is before a list is open, a password in the options is only kept until the program ends. A message says so.
- Earlier versions cannot read these passwords. After going back to one, enter them again.

User profiles and DPAPI
=======================
- The connections of a user profile are encrypted with the password of the profile, which is asked for at the start. There is no
  second question. Windows Hello is not used for profiles.
- "Protect connections file with this Windows user account (DPAPI)" is no longer a choice for users, because such a file opens without a
  question. A file that has this protection is opened as before and then needs a master password. Administrators can still require DPAPI
  with a policy. The file has no master password then, and is not locked with the computer. See :doc:`dpapi_protection`.

Administrators
==============
The policies ``UseWindowsHello``, ``LockWithComputer`` and ``UseDpapiProtection`` are described in :doc:`../registry/security_settings`.
No policy and no command line switch turns the master password off without DPAPI.
