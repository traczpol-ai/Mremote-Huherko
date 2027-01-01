.. _sql_configuration:

*****************
SQL Configuration
*****************

.. warning::

    The SQL feature is in an early beta stage and not intended for use in a production environment! I recommend you to do a full backup of your connections and settings before switching to SQL Server.

Supported Databases
===================

The list below includes databases that are officially supported. Others may already work and this list may expand with future updates.

- MSSQL
- MySQL

.. _sql_odbc_driver:

ODBC driver for Microsoft SQL Server
====================================
Huherko Remote connects to Microsoft SQL Server through the ODBC driver of Microsoft. The driver is not part of Huherko Remote and is
not downloaded by it, because its license does not fit the license of this program. MySQL does not need it.

Install it on every computer that uses a Microsoft SQL Server database:

- Download **Microsoft ODBC Driver 18 for SQL Server**, x64, from `Microsoft <https://learn.microsoft.com/sql/connect/odbc/download-odbc-driver-for-sql-server>`_.
- Run the installer as an administrator and accept the license of Microsoft.
- Choose "Try again" in Huherko Remote or start it again. No option has to be changed.

To install it on many computers without questions, for someone who has accepted the license::

    msiexec /quiet /i msodbcsql.msi IACCEPTMSODBCSQLLICENSETERMS=YES

"ODBC Driver 17 for SQL Server" is used if version 18 is not installed. The older drivers "SQL Server" and
"SQL Server Native Client" are not used. Keep the driver up to date: a newer version of
driver 18 is installed over the old one. The driver needs Windows 11 or Windows Server 2016 or later.

If the driver is missing, Huherko Remote says so when it loads connections, saves them or tests the connection. The settings, the
database and the connections that are open stay as they are.

The connection is always encrypted and the certificate of the server is verified, unless "Trust server certificate" is set. Only
LocalDB (``(localdb)\name``), which runs on the same computer and offers no encryption, is opened without it.

The same applies to MySQL: the certificate has to come from an authority that Windows trusts and has to contain the name of the
server as it was typed. The certificate that MySQL makes for itself, and a server without one, need "Trust server certificate".

Server names
------------
============================== ==============================================
Server name or IP              Meaning
============================== ==============================================
``sql01``                      default port
``sql01:1500``, ``sql01,1500`` port 1500
``sql01\PROD``                 named instance, found by SQL Server Browser
``fe80::1``, ``fe80::1,1500``  IPv6 address, without and with a port
``[fe80::1]:1500``             the same with brackets
============================== ==============================================

.. _sql_advanced_options:

Advanced options
================
Behind "Advanced >>" on the page SQL Server of the options. Without a change there, the connection is the same as before. Every option also has a
:doc:`policy for administrators <registry/sqlServer_settings>`.

================================ ====================== ======= ========================================================
Option                           Microsoft SQL Server   MySQL   Meaning
================================ ====================== ======= ========================================================
Authentication: Microsoft Entra  yes                    no      MFA, password, integrated, service principal (user name = client
                                                                ID, password = secret) and managed identity (user name = its
                                                                ID, empty for the one of the computer)
Network protocol                 yes                    yes     TCP/IP, named pipes or shared memory. A prefix that is typed in front of
                                                                the server, such as ``tcp:``, counts first. Only TCP/IP has a port.
                                                                MySQL uses shared memory only on the same computer.
Network packet size              driver 18.7 or later   no      512 to 32767 bytes, 0 = the usual size
Connection, execution time-out   yes                    yes     seconds, 0 = the usual time
Always Encrypted                 yes                    no      decrypts such columns with a key in the certificate store
Secure enclaves, attestation     yes                    no      "None" needs driver 18.1. The other two need the address of the service.
MARS                             yes                    no      several results on one connection, usually on
Encryption                       yes                    yes     see below
Host name in certificate         driver 18              no      the name in the certificate, if it is not the name of the server
================================ ====================== ======= ========================================================

Encryption
----------
- **<default>**: as described above, "Trust server certificate" decides about the certificate.
- **Mandatory**: always encrypted. For MySQL, this is also so with "Trust server certificate".
- **Strict**: encrypted from the first byte (TDS 8.0), for SQL Server 2022 and Azure SQL with driver 18. The certificate is always verified,
  also with "Trust server certificate". For MySQL, it only means the latter.
- **Optional**: the server decides, and the certificate is **not verified**. Huherko Remote asks before it uses this, and warns at every start.

LocalDB is always opened without encryption.

Setup
-----
"Verify table structure" compares the tables with those of this version and changes nothing. "Create table structure" creates the database and
the tables if they are missing, and never deletes anything. The administrator signs in with a login of the server, or with Windows
authentication if the user name is empty; this login is not saved. With a name and a password for a user, that user is created with
the permissions to read, write and change the tables, and is filled in on the first tab. The password of a user who exists already is not changed.

.. _sql_password_encryption:

Encryption of the passwords
===========================
The passwords in the database are encrypted with AES-256-GCM. The key is derived from the master password of the list, the password on the
root node of the connection tree, with PBKDF2-HMAC-SHA256 and 600,000 iterations, as in connections files 3.0. Every value is bound to its
connection: copied to another connection, or changed, it is refused. Such a password is reported and never sent to a server.

.. note::

   Every list needs a master password, see :doc:`howtos/master_password`. Everybody who uses the list has to know it.

Names of servers, user names and all other settings are not encrypted. Give only those people access to the database who need the list.

.. _sql_list_mark:

If the list was changed outside Huherko Remote
----------------------------------------------
Somebody who can write to the tables could enter another server, which would then get your saved password. Every save therefore marks the whole
list: servers, order, inheritance, external tools, options, fields of plugins and the setting for logins of every user. Only the master
password can make a valid mark.

- **The list does not match its mark:** The program says so when it opens the list. You can trust the list, or open it and be asked before each
  connection is used. Nothing is deleted. A save from a list that nobody has trusted yet does not make it a trusted one, for anybody.
- **The list is older than the one this computer has seen last,** for example because a backup was restored: Everybody who had seen
  the later list is asked once. After "Trust the list as it is now", everything goes on as before.
- **While you work,** a change by somebody else opens no window. There is a message, and the connections ask before they are used.
- **A list from before this feature** gets its mark with the first save. From then on, a computer that has seen the mark notices if it is missing.

Limits:

- A list without a master password, or with the encryption of earlier versions, has no mark. Everybody could make a valid one there.
- A computer that opens the list for the first time cannot tell an older copy, which was valid once, from the latest one.
- Who knows the master password can change everything. Write access is still something for people who maintain the list. With "Read only" and a user
  who may only read, a list can be used without it.
- If a read-only connection is answered by replicas that are behind each other, the list can look older for a moment.

Programs from before version 3.3.5 of the tables cannot open a marked list: they say that the master password is wrong.

Lists from earlier versions
---------------------------
A new database has this encryption from the start. A list that an earlier version made keeps the old, weak encryption until you allow the
change. Huherko Remote asks once after the list was loaded. The question is also behind Tools - Options - SQL Server -
"Password encryption...".

.. warning::

   Afterwards no older program can read the list: no earlier version of Huherko Remote, and not the original program either. Change
   it only when everybody who uses the list has a version that knows the new encryption.

- If you keep the old encryption, everything works as before, and the question does not come back for this database.
- The change is one transaction. If a password cannot be decrypted, the connection breaks or anything else goes wrong, nothing is changed.
- The user of the database needs the permission to create tables.

The copies of the tables
------------------------
Before the change, the tables are copied within the database to ``tblCons_backup_<time>`` and ``tblRoot_backup_<time>``. **The passwords in
the copies still have the old encryption.** Delete them as soon as everybody can work with the list: with "Password encryption..." in the
options, or with ``DROP TABLE``. Backups of the whole database that were made earlier contain the old encryption as well.

See also :ref:`sql_old_copies`.

To go back, close Huherko Remote on all computers and run this with the names of your copies. Passwords that were changed since then get their
old values, and connections that were added since then lose theirs.

Microsoft SQL Server::

    BEGIN TRANSACTION;
    UPDATE tblCons SET Password = '', RDGatewayPassword = '', VNCProxyPassword = '', RDGatewayAccessToken = '';
    UPDATE c SET Password = b.Password, RDGatewayPassword = b.RDGatewayPassword,
        VNCProxyPassword = b.VNCProxyPassword, RDGatewayAccessToken = b.RDGatewayAccessToken
    FROM tblCons c JOIN tblCons_backup_20261227120000 b ON b.ConstantID = c.ConstantID;
    UPDATE tblRoot SET Protected = (SELECT Protected FROM tblRoot_backup_20261227120000),
        KdfAlgorithm = NULL, KdfIterations = NULL, KdfSalt = NULL, CipherMode = NULL;
    COMMIT;

MySQL::

    START TRANSACTION;
    UPDATE tblCons SET Password = '', RDGatewayPassword = '', VNCProxyPassword = '', RDGatewayAccessToken = '';
    UPDATE tblCons c JOIN tblCons_backup_20261227120000 b ON b.ConstantID = c.ConstantID
    SET c.Password = b.Password, c.RDGatewayPassword = b.RDGatewayPassword,
        c.VNCProxyPassword = b.VNCProxyPassword, c.RDGatewayAccessToken = b.RDGatewayAccessToken;
    UPDATE tblRoot SET Protected = (SELECT Protected FROM tblRoot_backup_20261227120000),
        KdfAlgorithm = NULL, KdfIterations = NULL, KdfSalt = NULL, CipherMode = NULL;
    COMMIT;

The list then has the encryption of earlier versions again. Earlier versions of Huherko Remote can read it, but not save it, because the
tables have a version that they do not know.

.. _sql_old_copies:

Old copies with passwords
=========================
Two changes leave a copy in the database: the stronger encryption of the passwords (``tblCons_backup_<time>`` and ``tblRoot_backup_<time>``)
and logins for every user with the shared passwords deleted (``tblCons_shared_<time>``). The time is in UTC.

Two weeks after a copy was made, Huherko Remote reminds the users who may delete it, if the list does without it. It waits until nobody is typing
and no other question is open. You can delete the copy, be reminded again after a week, or never be reminded of this copy. Nothing is ever deleted
without your confirmation.

All copies are also behind Tools - Options - SQL Server - "Old copies with passwords...". Only tables with exactly these names are shown.

- Deleting a copy **cannot be undone**. The change it was made for cannot be reverted any more.
- Backups of the database still contain the copy.
- Change the passwords on the servers as well. Everyone who could read the database may have the old ones.
- To delete a copy, the user of the database needs the permission to delete tables (``ALTER`` on the schema ``dbo``, or ``DROP`` in MySQL). In MySQL,
  a user who has it only from a role is not reminded, but can use the button.

Steps to configure your SQL Server
==================================
- Create a new Database, for example "HuherkoRemote", on your SQL Server.
- Give the users that you want to grant access to the Huherko Remote Connections Database Read/Write permissions on the Database.

Steps to configure Huherko Remote for SQL
=========================================
- Start Huherko Remote if it's not already running.
- Go to Tools - Options - SQL Server
- Check the box that says "Use SQL Server to load & save connections".
- Fill in your SQL Server hostname or ip address.
- If you do not use your Windows logon info to authenticate against the SQL Server fill in the correct Username and Password.
- Click OK to apply the changes. The main window title should now change to "Huherko Remote - SQL Server".
- Now click on File - Save to update the tables on your SQL Server with the data from the loaded connections xml file. (Do not click File - New, this doesn't work yet)
- You should now be able to do everything you were able to do with the XML storage plus see the changes live on another Huherko Remote instance that is connected to the same Database.

.. _sql_personal_logins:

Every user with their own logins
================================
Usually everyone who opens the list uses the user names and passwords that are saved in it. A database can also be set so that the list of
connections is shared, but every user has their own logins for the servers.

To change it, right-click the root of the connection tree and choose "Logins in this database...". The setting is stored in the database
and applies to everyone who uses it. Shared logins stay the default.

What users see
--------------
- When a user opens a connection for the first time, Huherko Remote asks for the user name, the domain and the password. With "Remember"
  it does not ask again.
- Right-click a connection or folder and choose "My login and password" to set, change or forget what is remembered. The login of a folder
  is used for all connections below it that have none of their own. The nearest folder wins. The root of the tree works like a folder.
- An RD Gateway with a login of its own is asked for separately. An SSH connection that serves as a tunnel uses its own login too.
- In the Config window, these fields cannot be edited and say where the login is set.
- A password vault (Delinea Secret Server, Passwordstate, 1Password, Vault/OpenBao) that is set for a connection is used as before and
  comes first. Its user name stays a shared setting, because it can choose the secret.
- External tools and plugins get the remembered login for ``%USERNAME%``, ``%PASSWORD%`` and ``%DOMAIN%``. They do not ask for one.

Where the logins are kept
-------------------------
They are only in the file ``personalLogins.json`` in the folder with the settings of the user, encrypted by Windows (DPAPI) for this
Windows account on this computer. They are never written to the database or to the log. On another computer the user enters them again. A
login without "Remember" is only in memory, until the tab is closed.

The logins belong to the database and to the ID of the connection, not to its name. If a connection is deleted from the list, its login is
forgotten the next time the list is loaded.

Others can change the shared list. So before a remembered login goes to a server for the first time, because a connection was added to a
folder or its address was changed, Huherko Remote shows the server and asks. The port, the RD Gateway and the SSH tunnel count as part of
the address.

The shared passwords
--------------------
When you turn this on, you choose what happens to the passwords that are in the list:

- **Keep them.** They are not used any more, but stay in the database, and everyone with access to it can still read them. They are used
  again if the setting is changed back.
- **Delete them.** Before that, the list is copied within the database to the table ``tblCons_shared_<time>``. Delete this table when you no
  longer need it, see :ref:`sql_old_copies`. The user names stay in the list and are suggested to the users.

In both cases, change the passwords on the servers as well: everyone who could open the list may know them.

To put deleted passwords back, change the setting back first, close Huherko Remote on all computers and copy them from the table. The list
must have the same password as when the copy was made::

    UPDATE tblCons SET
        Password = (SELECT b.Password FROM tblCons_shared_20261227101500000 b WHERE b.ConstantID = tblCons.ConstantID),
        RDGatewayPassword = (SELECT b.RDGatewayPassword FROM tblCons_shared_20261227101500000 b WHERE b.ConstantID = tblCons.ConstantID)
    WHERE ConstantID IN (SELECT ConstantID FROM tblCons_shared_20261227101500000);

Permissions and other programs
------------------------------
- Changing the setting creates the table ``tblHuherkoSettings``, so it needs the permission to create tables. All users need the permission to
  read this table. Without it they get a message instead of the list.
- The version in ``tblRoot`` gets a fourth number, for example ``3.3.1.1``. Earlier versions of Huherko Remote and the original program do not
  know it: they still show the list, with the shared passwords if these were kept, and say that the version is not supported. They cannot
  save the list, so they cannot write a login into it.
- A file that is exported or saved from such a list contains no passwords.
