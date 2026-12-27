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
  longer need it. The user names stay in the list and are suggested to the users.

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
