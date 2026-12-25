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
