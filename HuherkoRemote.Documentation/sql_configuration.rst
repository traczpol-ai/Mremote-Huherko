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

.. _sql_password_encryption:

Encryption of the passwords
===========================
The passwords in the database are encrypted with AES-256-GCM. The key is derived from the master password of the list, the password on the
root node of the connection tree, with PBKDF2-HMAC-SHA256 and 600,000 iterations, as in connections files 3.0. Every value is bound to its
connection: copied to another connection, or changed, it is refused. Such a password is reported and never sent to a server.

.. note::

   Without a master password the key is a default one, which is public. Only a master password really protects the list.

Names of servers, user names and all other settings are not encrypted. Give only those people access to the database who need the list.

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
tables have the version 3.3.2.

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
