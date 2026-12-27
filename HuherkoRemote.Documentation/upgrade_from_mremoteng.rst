********************************
From mRemoteNG to Huherko Remote
********************************

Huherko Remote is installed beside mRemoteNG and has folders of its own. On its first start it copies your connections,
passwords and options from mRemoteNG. There is nothing to export or import, and mRemoteNG keeps all of its data.

Installed version
=================
1. Close mRemoteNG.
2. Run the MSI package of Huherko Remote. It does not change or remove mRemoteNG.
3. Start Huherko Remote. If your connections have no password of their own, it asks you to set a master password for its copy, see
   :doc:`howtos/master_password`. Then check your connections and options.
4. Uninstall mRemoteNG in the Windows settings if you do not need it any more. Its data stays.

If a file cannot be copied, a message says so. Close mRemoteNG and choose to try again.

Portable version
================
Close mRemoteNG and unpack Huherko Remote into a new folder. Copy these files and folders of the old one into it,
as far as they exist, before you start it:

- ``confCons.xml`` and its backups (``confCons.xml.*``), and any other connection files you keep there
- ``mRemoteNG.settings``, ``extApps.xml``, ``pnlLayout.xml``, ``LocalConnectionProperties.xml`` and
  ``credentialRepositories.xml``, with the credential files that it names
- ``mremoteng.profiles.db`` and the profile files ``*.profile.db``. Without them, the connections of user profiles are missing
- ``mremoteng.settings.db``, ``mremoteng.keystore.json`` and ``mremoteng.dpapi.bin``. They belong together
- ``ssh-transfer-known-hosts``
- the ``Themes`` folder

On the first start Huherko Remote makes copies of the files that have the name of mRemoteNG, such as
``HuherkoRemote.settings``. Keep the old folder until you have checked your connections and options.

Where the data is
=================

.. list-table::
   :widths: 40 30 30
   :header-rows: 1

   * - Data
     - mRemoteNG
     - Huherko Remote
   * - Connections, external tools, layout, themes
     - ``%APPDATA%\mRemoteNG Connection Manager``
     - ``%APPDATA%\Huherko Remote``
   * - Options
     - ``%LOCALAPPDATA%\Profi-KOM_Ltd``
     - ``%LOCALAPPDATA%\Huherko``
   * - Log
     - ``%LOCALAPPDATA%\mRemoteNG Connection Manager``
     - ``%LOCALAPPDATA%\Huherko Remote``
   * - Settings of your administrator
     - ``HKEY_LOCAL_MACHINE\SOFTWARE\mRemoteNG``
     - ``HKEY_LOCAL_MACHINE\SOFTWARE\HuherkoRemote``, then the key of mRemoteNG

Nothing is copied if Huherko Remote has data already. A connections file that you keep in another folder, for example
on a network drive, is not copied either: both programs open the same file.

After the first start, changes in one program do not get into the other.

What stays the same
===================
The formats of ``confCons.xml`` and of the SQL database are those of mRemoteNG, so both programs can read them. New
connections have the icon ``mRemoteNG`` for this reason.

Huherko Remote does not check for updates. The update server of mRemoteNG offers mRemoteNG.

Going back
==========
Start mRemoteNG again. It has its connections and options as they were. To take over changes, import ``confCons.xml`` of
Huherko Remote. mRemoteNG versions that cannot open the newer format need the copy ``confCons.xml.v<format>.bak``, which is
kept beside ``confCons.xml`` when the file is first saved in that format.

.. note::
    The old files keep your connections and passwords too. When you no longer need mRemoteNG, delete its folders.
