**************************
Credential Vault Connector
**************************

Huherko Remote supports fetching credentials from external credential vaults. This allows providing credentials to the connection without storing sensitive information in the config file, which has numerous benefits (security, auditing, rotating passwords, etc).
Three password vaults are currently supported:

- Delinea Secret Server
- Clickstudios Passwordstate
- 1Password

The feature is implemented for RDP, RDP Gateway and SSH connections, and for the files of an SSH connection (:ref:`sftp_browser` and :ref:`ssh_file_transfer`).

Before initiating a connection Huherko Remote will access your Password Vault API and fetch the secret. For this to work the API endpoint URL and access credentials need to be specified. A popup will show up if this information has not yet been set.

Before a secret is sent to a server for the first time, Huherko Remote shows both and asks, because a connections file from someone else could name one of your secrets and a server of their own. The answer is kept for this secret and this server; a changed address, port, tunnel or RD Gateway is asked about again. All connections that are in the list can be allowed at once.

.. figure:: /images/credvault02.png


Instead of setting username/password/domain directly in Huherko Remote, leave these fields empty and specify the secret id instead: 

.. figure:: /images/credvault01.png

The secret id is the unique identifier of your secret.

All password vaults that are reached over the network: use an address that starts with ``https://``. For ``http://`` Huherko Remote asks once per server, because the API key or token and the passwords would not be encrypted. A redirect is only followed within the same server; if your server redirects to another one, enter the address of that one.

SSH keys
--------

An SSH connection logs in with the private key of the secret, if there is one:

- Supported are Ed25519, ECDSA (nistp256, nistp384, nistp521) and RSA with at least 2048 bits, in the formats PKCS#8, PEM, OpenSSH and PuTTY (``.ppk``). A passphrase is read from the vault too.
- If the secret has a key and a password, PuTTY tries the key first. It uses the password if the server does not accept the key or asks for both.
- Huherko Remote converts the key for PuTTY in memory and hands it to the PuTTY of this connection only, as long as the session is open. It is not written to the disk and not shown in the command line or the log.
- If the key cannot be used, a message says why, and the connection goes on with the password.


Delinea Secret Server
---------------------

The key is in the field ``Private Key`` and its passphrase in ``Private Key Passphrase``.

The secret ID can be found in the url of your secret: https://cred.domain.local/SecretServer/app/#/secret/3318/general  -> the secret id is 3318

Authentication works with WinAuth/SSO (OnPremise) and Username/Password (OnPremise, Cloud). MFA via OTP is supported.


Clickstudios PasswordState
--------------------------

The key of a secret is in ``Generic Field 1`` and its passphrase in ``Generic Field 3``.

The secred ID can be found in the UI after enabling "toggle visibility of web API IDs" in the "List Administrator Actions" dropdown

.. figure:: /images/credvault03.png

Authentication works with WinAuth/SSO and list-based API-Keys. MFA via OTP is supported.

- There is currently no support for token authentication, so if your API has MFA enabled, you need to specify a fresh OTP code quite frequently
- If you are using list-based API keys to access the vault, only one API key can currently be specified in the connector configuration


1Password
---------

The secret reference uses the 1Password URL format. Specify the secret in the Huherko Remote ``UserViaAPI`` field using this format:

    ``op://vault-name/item-name``
    ``op:///item-name``

Or with an optional account parameter:

    ``op://vault-name/item-name?account=account-name``

Where:

- ``vault-name`` is the name or id of your 1Password vault
- ``item-name`` is the name or id of the item containing the credentials
- ``account-name`` (optional) specifies which 1Password account to use if you have multiple accounts

Field Mapping
~~~~~~~~~~~~~

The 1Password integration retrieves the following fields from your 1Password item:

- **Username**: Fields with purpose "USERNAME" or label "username"
- **Password**: Fields with purpose "PASSWORD" or label "password"
- **Domain**: String fields with label "domain"
- **SSH Private Key**: The private key of an "SSH Key" item (fields of type "SSHKEY")

At least a password or SSH private key must be present in the item.

An "SSH Key" item has no user name of its own. Enter the user name in the connection, or add a text field with the label "username" to the item. You can also add a field with the label "password", for servers that do not know the key. 1Password removes the passphrase of a key when it imports the key, so none is needed. 1Password keeps Ed25519 and RSA keys, not ECDSA.

Prerequisites
~~~~~~~~~~~~~

The 1Password CLI (``op.exe``) must be installed and available in your system PATH. You can download it from https://1password.com/downloads/command-line/

The CLI requires the GUI application to run, because the GUI provides the authentication prompt. You can verify authentication by running:

    ``op signin``

Configuration Notes
~~~~~~~~~~~~~~~~~~~

- Server category items and some other item types may not have the ``purpose`` metadata set on their username/password fields. In these cases, the integration will fall back to matching by field label ("username" and "password").
- You can modify field labels in 1Password to match the expected conventions if needed.
- The domain field is optional and should be a string field with the label "domain".

