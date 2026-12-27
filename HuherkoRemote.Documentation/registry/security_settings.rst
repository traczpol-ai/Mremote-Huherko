*****************
Security Settings
*****************
.. versionadded:: v1.77.3

.. warning::
    Before proceeding with any changes to the Windows Registry, it is imperative that you carefully read and comprehend the 
    **Modifying the Registry**, **Restricted Registry Settings** and **Disclaimer** 
    on :doc:`Registry Settings Infromation <registry_settings_information>`.
    

Options
====================
Configure the options page to modify functionalities as described.

- **Registry Hive:** ``HKEY_LOCAL_MACHINE``
- **Registry Path:** ``SOFTWARE\HuherkoRemote\Security\Options``

Encrypt Complete Connections File
---------------------------------
Specifies the encryption engine used for encryption.

- **Value Name:** ``EncryptCompleteConnectionsFile``
- **Value Type:** ``REG_SZ``
- **Values:**

  - Enable: ``true``
  - Disable: ``false``


Use DPAPI Protection
--------------------
.. versionadded:: v1.78.2

Specifies whether the connections file is protected with Windows DPAPI (tied to the current
Windows user account and machine) instead of a password-derived key. When enabled, the
Encryption Engine, Block Cipher Mode and Key Derivation Iterations settings below have no effect,
since DPAPI uses none of them. See :doc:`../howtos/dpapi_protection` for details.

- **Value Name:** ``UseDpapiProtection``
- **Value Type:** ``REG_SZ``
- **Values:**

  - Enable: ``true``
  - Disable: ``false``


With this policy, the connections file needs no master password. For a database it has no effect.


Use Windows Hello
-----------------
Specifies whether Windows Hello may take the place of typing the master password on this computer. See :doc:`../howtos/master_password`.

- **Value Name:** ``UseWindowsHello``
- **Value Type:** ``REG_SZ``
- **Values:**

  - Enable: ``true`` (the user is asked first)
  - Disable: ``false``


Lock With Computer
------------------
Specifies whether Huherko Remote asks for the master password again after the computer was locked. Open connections are not closed.

- **Value Name:** ``LockWithComputer``
- **Value Type:** ``REG_SZ``
- **Values:**

  - Enable: ``true``
  - Disable: ``false``


Encryption Engine
-----------------
Specifies the encryption engine used for encryption.

- **Value Name:** ``EncryptionEngine``
- **Value Type:** ``REG_SZ``
- **Values:**

  - ``AES``
  - ``Serpent``
  - ``Twofish``


Encryption Block Cipher Mode
----------------------------
Specifies the block cipher mode used for encryption.

- **Value Name:** ``EncryptionBlockCipherMode``
- **Value Type:** ``REG_SZ``
- **Values:**

  - ``GCM``
  - ``CCM``
  - ``EAX``


Encryption Key Derivation Iterations
------------------------------------
Specifies the number of iterations used to derive the key of each encrypted value in the credential
repository list and the user profile store. It does not apply to the connections file: from file
format 3.0 on, the key of a connections file is derived once for the whole file, with 600,000
iterations and a salt written in the file.

- **Value Name:** ``EncryptionKeyDerivationIterations``
- **Value Type:** ``REG_DWORD``
- **Values:**

  - Minimum: ``1000``
  - Maximum: ``50000``


Earlier Copies of the Connections File
======================================
The settings above, and the password of the connections file, apply to a connections file from its
next save on. Copies made before that keep the encryption and the password they were made with.
Huherko Remote does not encrypt them again when the password or a setting changes, so whoever knows the
old password can still read the passwords stored in them. A copy of a file that had no password of
its own is protected only by the default key of Huherko Remote, which is publicly known.

.. list-table::
   :widths: 35 65
   :header-rows: 1

   * - File
     - How long it is kept
   * - ``confCons.xml.vX.Y.bak``, ``confCons.xml.vlegacy.bak``, also with a number such as ``confCons.xml.vX.Y-2.bak``
     - Made next to the connections file before its first save in a newer format, such as 3.0, whether or
       not backups are turned on. Its earlier format has weaker encryption. Huherko Remote reports it once in a
       message box and never changes or deletes it. A copy with ``v3.0`` is made before a file gets its first master password.
       The window that says so can delete it.
   * - ``confCons.xml.YYYYMMDD-HHmmssxxxx.backup``
     - Made next to the connections file before each save. After a save only the most recent ones are kept,
       10 by default (**Maximum number of backups** in the options). After a password change, the
       backups with the old password are gone only after that many further saves. Backups named with
       another backup file name format, set earlier, are not deleted.
   * - ``%AppData%\mRemoteNG Connection Manager``, ``%AppData%\mRemoteNG``
     - The folders of mRemoteNG since 1.77 and before. Huherko Remote copied their files on its first start. The
       originals, with the connections file and its backups, stay there.

When to delete them
-------------------
Delete a ``.bak`` copy yourself when both are true:

- the connections, with their passwords, open correctly in this version, also after a restart;
- you no longer need a version of mRemoteNG or Huherko Remote that cannot open the new format.

Until then, keep it: it is the only way back to an older version. If you changed the password because
someone else may know it, also delete the backups made before the change, once the current file opens
with the new password, and change the passwords stored in the connections: copies may exist elsewhere,
for example in backups of the disk or in synchronized folders.


Registry Template
=================

.. code::
  
  Windows Registry Editor Version 5.00

  [HKEY_LOCAL_MACHINE\SOFTWARE\HuherkoRemote\Security]

  [HKEY_LOCAL_MACHINE\SOFTWARE\HuherkoRemote\Security\Options]
  "EncryptionEngine"="AES"
  "EncryptionBlockCipherMode"="GCM"
  "EncryptCompleteConnectionsFile"="false"
  "UseDpapiProtection"="false"
  "UseWindowsHello"="true"
  "LockWithComputer"="true"
  "EncryptionKeyDerivationIterations"=dword:00009c40
