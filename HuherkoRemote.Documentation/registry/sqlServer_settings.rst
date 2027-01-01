*******************
SQL Server Settings
*******************

.. warning::
    Before proceeding with any changes to the Windows Registry, it is imperative that you carefully read and comprehend the 
    **Modifying the Registry**, **Restricted Registry Settings** and **Disclaimer** 
    on :doc:`Registry Settings Infromation <registry_settings_information>`.


Options
=======
Configure the options page to modify functionalities as described.

- **Registry Hive:** ``HKEY_LOCAL_MACHINE``
- **Registry Path:** ``SOFTWARE\HuherkoRemote\SQLServer\Options``

Use SQL Server
--------------
Specifies whether SQL Server is being used.

- **Value Name:** ``UseSQLServer``
- **Value Type:** ``REG_SZ``
- **Values:**

  - Enable: ``true``
  - Disable: ``false``


SQL Server Type 
---------------
Specifies the type of SQL Server being used.

- **Value Name:** ``SQLServerType``
- **Value Type:** ``REG_SZ``
- **Values:**

  - ``mssql``
  - ``mysql``


SQL Host
--------
Specifies the hostname/IP/FQDN of the SQL Server.

- **Value Name:** ``SQLHost``
- **Value Type:** ``REG_SZ``


SQL Database Name
-----------------
Specifies the name/instance of the SQL database.

- **Value Name:** ``SQLDatabaseName``
- **Value Type:** ``REG_SZ``


SQL User
--------
Specifies the username for accessing the SQL Server.

- **Value Name:** ``SQLUser``
- **Value Type:** ``REG_SZ``


SQL User Password 
-----------------
Specifies the password for accessing the SQL Server.

- **Value Name:** ``SQLPassword``
- **Value Type:** ``REG_SZ``


.. note::
  The value is a password encrypted for this computer, see :ref:`Encrypted Passwords <registry_encrypted_passwords>`.
  Plain-text passwords are not supported.


SQL Read Only
-------------
Specifies whether the SQL connection is read-only.

- **Value Name:** ``SQLReadOnly``
- **Value Type:** ``REG_SZ``
- **Values:**

  - Enable: ``true``
  - Disable: ``false``


SQL Trust Server Certificate
----------------------------
Specifies whether the certificate of the Microsoft SQL Server or MySQL server is accepted without verifying its chain and name.
The connection is encrypted either way, but with this enabled Huherko Remote does not verify which server it
is talking to. Enable it only for a server whose certificate this computer cannot verify, such as a
self-signed one. For MySQL, the connection is then encrypted only if the server offers encryption.

The default is ``false``. A SQL Server login that was set up on this computer before this setting existed, or
a MySQL server that was set up before the setting applied to MySQL, keeps it enabled. A computer that gets its SQL Server settings from the registry for the first time
verifies the certificate unless this value is set to ``true``.

- **Value Name:** ``SQLTrustServerCertificate``
- **Value Type:** ``REG_SZ``
- **Values:**

  - Enable: ``true``
  - Disable: ``false``


SQL Connection Time-out
-----------------------
Seconds to wait for a connection. ``0`` is the usual time.

- **Value Name:** ``SQLConnectTimeout``
- **Value Type:** ``REG_DWORD``


SQL Execution Time-out
----------------------
Seconds to wait for the answer to a command. ``0`` is the usual time.

- **Value Name:** ``SQLCommandTimeout``
- **Value Type:** ``REG_DWORD``


SQL Packet Size
---------------
Size of the network packets in bytes, 512 to 32767. ``0`` is the usual size. Microsoft SQL Server with ODBC driver 18.7 or later.

- **Value Name:** ``SQLPacketSize``
- **Value Type:** ``REG_DWORD``


SQL Network Protocol
--------------------


- **Value Name:** ``SQLNetworkProtocol``
- **Value Type:** ``REG_SZ``
- **Values:** ``Default``, ``NamedPipes``, ``SharedMemory``, ``Tcp``


SQL Encryption
--------------
How the connection is encrypted, see :ref:`sql_advanced_options`. With ``Optional`` the certificate of the server is not verified.

- **Value Name:** ``SQLEncryption``
- **Value Type:** ``REG_SZ``
- **Values:** ``Default``, ``Optional``, ``Mandatory``, ``Strict``


SQL Host Name In Certificate
----------------------------
The name that the certificate has to contain, if it is not the name of the server. Microsoft SQL Server only.

- **Value Name:** ``SQLHostNameInCertificate``
- **Value Type:** ``REG_SZ``


SQL Multiple Active Result Sets
-------------------------------
Microsoft SQL Server only.

- **Value Name:** ``SQLMultipleActiveResultSets``
- **Value Type:** ``REG_SZ``
- **Values:** ``true``, ``false``


SQL Always Encrypted
--------------------
Microsoft SQL Server only.

- **Value Name:** ``SQLAlwaysEncrypted``
- **Value Type:** ``REG_SZ``
- **Values:** ``true``, ``false``


SQL Secure Enclaves
-------------------
Needs ``SQLAlwaysEncrypted``.

- **Value Name:** ``SQLSecureEnclaves``
- **Value Type:** ``REG_SZ``
- **Values:** ``true``, ``false``


SQL Attestation Protocol
------------------------


- **Value Name:** ``SQLAttestationProtocol``
- **Value Type:** ``REG_SZ``
- **Values:** ``None``, ``HostGuardianService``, ``AzureAttestation``


SQL Attestation URL
-------------------
The address of the attestation service, beginning with ``https://`` or ``http://``.

- **Value Name:** ``SQLAttestationUrl``
- **Value Type:** ``REG_SZ``


SQL Authentication
------------------
``Default`` is a login of the server, or Windows authentication without ``SQLUser``.

- **Value Name:** ``SQLAuthentication``
- **Value Type:** ``REG_SZ``
- **Values:** ``Default``, ``EntraInteractive``, ``EntraPassword``, ``EntraIntegrated``, ``EntraServicePrincipal``, ``EntraManagedIdentity``


Registry Template
=================

.. code::

    Windows Registry Editor Version 5.00

    [HKEY_LOCAL_MACHINE\SOFTWARE\HuherkoRemote\SQLServer]

    [HKEY_LOCAL_MACHINE\SOFTWARE\HuherkoRemote\SQLServer\Options]
    "UseSQLServer"="false"
    "SQLDatabaseName"=""
    "SQLReadOnly"="true"
    "SQLTrustServerCertificate"="false"
    "SQLUser_"=""
    "SQLServerType_"="MSSQL"
    "SQLHost_"=""

