**********************
Upgrade from mRemoteNG
**********************

Huherko Remote takes over the data of mRemoteNG on its first start. There is nothing to export or import.

Before the upgrade
==================
Close mRemoteNG and make a copy of these folders:

::

   %APPDATA%\mRemoteNG Connection Manager
   %LOCALAPPDATA%\Profi-KOM_Ltd

Installed version
=================
Run the MSI package of Huherko Remote. It replaces an mRemoteNG that was installed with an MSI package, in the
same folder, so only one of the two is installed afterwards. The connections, external tools, panel layout, themes and options
stay.

Portable version
================
Close mRemoteNG and unpack Huherko Remote into a new folder. Copy these files and folders of the old one into it,
as far as they exist:

- ``confCons.xml`` and its backups (``confCons.xml.*``), and any other connection files you keep there
- ``mRemoteNG.settings``, ``extApps.xml``, ``pnlLayout.xml``, ``LocalConnectionProperties.xml`` and
  ``credentialRepositories.xml``, with the credential files that it names
- ``mremoteng.profiles.db``. Without it, the connections of user profiles are missing
- ``mremoteng.settings.db``, ``mremoteng.keystore.json`` and ``mremoteng.dpapi.bin``. They belong together
- ``ssh-transfer-known-hosts``
- the ``Themes`` folder, and plugins of your own from ``Plugins``

Keep the old folder until you have checked your connections and options in Huherko Remote.

What keeps the name mRemoteNG
=============================

.. list-table::
   :widths: 50 50
   :header-rows: 1

   * - Name
     - Reason
   * - ``mRemoteNG.exe`` and the other program files
     - Scripts, shortcuts and plugins use them
   * - ``%APPDATA%\mRemoteNG Connection Manager``
     - It has your connections. Both programs find them there
   * - ``HKEY_LOCAL_MACHINE\SOFTWARE\mRemoteNG``
     - Settings of your administrator
   * - The format of ``confCons.xml`` and of the SQL database
     - Both programs read them

What changes
============
The options in ``user.config`` move from ``%LOCALAPPDATA%\Profi-KOM_Ltd`` to ``%LOCALAPPDATA%\Huherko``, because
their folder has the name of the publisher. Huherko Remote copies the newest file on its first start and leaves the
old one as it is.

Huherko Remote does not check for updates. The update server of mRemoteNG offers mRemoteNG, which would replace it.

Going back
==========
Uninstall Huherko Remote and install mRemoteNG. It finds the connections, and its own options as they were before
the upgrade. mRemoteNG versions that cannot open the newer format of the connections file need the copy ``confCons.xml.v<format>.bak``, which is
kept beside ``confCons.xml`` when the file is first saved in that format.

.. warning::
    A newer MSI package of mRemoteNG replaces Huherko Remote if you install it yourself, because both belong to the
    same product for Windows. Your connections stay.
