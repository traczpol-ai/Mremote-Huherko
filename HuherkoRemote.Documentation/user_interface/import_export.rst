*************
Import/Export
*************

You can import or export your connections to Huherko Remote. Imports can be done in various
different ways. See below for more information.

Import
======

Import from File
----------------
Opens a normal file load dialog to open a exported xml or csv file for Huherko Remote.
See Export to file further down this page for information on exporting your connections.

The same dialog also reads files from other tools:

- **RDP files** (``*.rdp``)
- **Remote Desktop Connection Manager** files (``*.rdg``)
- **PuTTY Connection Manager** files (``*.dat``)
- **SecureCRT** session exports (``*.crt``)
- **Royal TS / Royal TSX** documents (``*.rtsz``): folders and RDP, SSH, Telnet, VNC and web
  connections, with their hosts, ports, usernames and descriptions. Passwords are not imported,
  because Royal TS stores them encrypted with the document's key. A document larger than 100 MB, or one that is
  compressed far more than text can be, is refused.
- **Remote Desktop Manager** exports (``*.rdm`` and ``*.xml``, see below)

**Remote Desktop Manager** also has its own item in the import menu, which reads the exports as ``.rdm``, ``.xml`` and ``.csv``. The
groups become folders.

- From ``.rdm`` and ``.xml``: RDP, SSH, Telnet, VNC and web entries with their addresses, ports, usernames, descriptions and the
  common RDP options. Passwords are not imported, because Remote Desktop Manager encrypts them; a message says how many there
  were. An export that is protected with a password cannot be read, and neither can a file larger than 100 MB.
- From ``.csv``: RDP and SSH entries, with the passwords if they were exported.

Entries that cannot be imported, for example of another type, are listed in a message with the reason.

Import from Active Directory
----------------------------
.. TODO: Needs even more information and testing (new image with a actual import of server from AD)

This option can be used to import computers from a specific OU from you Arctive Directory.

.. figure:: /images/import_from_active_directory.png

   Import from Active Directory dialog

#. Go to: :menuselection:`File --> Import --> Import from Active Directory`
#. Choose the domain to check for computers available

.. note:: Check the **Import sub OUs** checkbox if you want to import OUs recursively.

Import from Port Scan
---------------------
This option opens a dialog to import connections from a port scan.
Both network and port range can be specified.

.. important:: Port Scan uses nmap to scan the ports. Be carefull on how you scan your network, as this can be considered a brute force attack.


.. figure:: /images/import_from_port_scan.png

   Import from Port Scan dialog

- **First IP** - Start of ip to scan from
- **Last IP** - Stop of ip to scan to
- **First Port** (Optional) - Start port to scan from
- **Last Port** (Optional) - Stop port to scan to
- **Timeout [seconds]** - Seconds to wait until continuing scan

Once the scan is done you can select connections to import with some options on the lower part of the dialog:

- **Protocol to import** - Which protocol to use for the import of the connection(s)

Export to file
==============
Here you can export your settings to a file to share or backup.
The dialog shown below is the dialog of which you chose the options to export.

.. figure:: /images/import_export_dialog.png

   Export to file dialog example

Export options:
---------------
Here is a detailed explanation of the export dialog.

- **Filename** - The output filename for which to save the export
- **File Format** - Currently supports xml and comma seperated csv output file format
- **Export Items** - Options to what you want to save
   - **Export everything** - Will export all the connections
   - **Export the currently selected folder** *[nameoffolder]* - Is used to only export all connections
     in the folder selected. Note! the *[nameoffolder]* is the name to which you have selected in the connection tree.
   - **Export the currently selected connection** *[nameofconnection]* - Same as before with folder but uses the currently
     selected connection for export.
- **Export Properties** - Properties of the specific connections to export
   - **Password** is not selected at first, so an exported file has no passwords unless you ask for them. In an XML file they are
     encrypted with the master password of your connections. In a CSV file everybody can read them, so Huherko Remote asks once
     more before it writes them. Export them as XML if you can, and delete a CSV file with passwords when you no longer need it.
   - **Username** and **Password** are disabled when the ``AllowExportUsernames`` or ``AllowExportPasswords``
     registry setting does not allow them. See :doc:`/registry/credential_settings`.

.. note:: Options do change based on what is selected in the connection tree. You can try this out by right clicking on a folder and selecting **Export to file** on a connection to understand more
