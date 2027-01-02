.. _ssh_file_transfer:

*****************
SSH File Transfer
*****************

SSH File Transfer uploads a file to a remote host over SSH, using either
**SFTP** or **SCP**. It only uploads, and one file at a time. To see the files of the server, to download,
or to work with whole folders, use :ref:`sftp_browser`.

SSH File Transfer is a plugin in ``HuherkoRemote.Plugins.SshTransfer.dll``. It comes with Huherko Remote. See `Turning the plugin off`_.

Prerequisites
=============
- The plugin must be enabled, which is the default.
- The remote host must run an SSH server that can be reached on its port (default 22).
  SFTP needs the SFTP subsystem of the server, SCP needs the ``scp`` program on the server.
- The server must accept a password or a private key, see `Private keys and passwords`_. Keyboard-interactive
  authentication is not supported.
- The account must be able to write to the remote folder.

Turning the plugin off
======================
:menuselection:`File --> Options --> Plugins` lists the plugins that were found and lets you turn each of
them off. After a change there, the :menuselection:`Tools` menu is updated the next time Huherko Remote starts.

Using SSH File Transfer
=======================
Open the panel in one of two ways:

- :menuselection:`Tools --> SSH File Transfer` opens it without filling in anything.
- Right-click the tab of an SSH connection and choose **Transfer File (SSH)**. Host, port, user, password and
  private key are filled in from the connection, and SCP is selected. If the connection has a domain, the user is
  filled in as ``domain\user``.

.. figure:: /images/ssh_file_transfer_01.png

   Main SSH File Transfer panel

Fill in the fields and select **Transfer**:

- **Host** - DNS name, IPv4 or IPv6 address of the remote host. Enter the port in its own field.
- **User** and **Password** - The account on the remote host. You are asked to confirm an empty password
  if there is no private key either.
- **Private key** - The file of a private key. **...** lets you pick it.
- **Protocol** - SCP or SFTP. SCP is selected by default.
- **Port** - Port of the SSH server, from 1 to 65535.
- **Local file** - The file to upload. **Browse** lets you pick it.
- **Remote file** - Path of the file on the remote host, including the file name
  (e.g. ``/home/john/report.txt``). If it ends with ``/`` or ``\``, the name of the local file is added.

An existing remote file is overwritten without a question. The time stamps of the local file are not
transferred.

The progress bar reaches the end only after the server has confirmed the upload and the connection has been
closed. The start and the result of a transfer are written to the notifications. After an upload that failed or
was cancelled the remote file may be missing or incomplete; it cannot be resumed.

Closing the panel cancels a running transfer.

.. _ssh_transfer_keys:

Private keys and passwords
==========================
This applies to SSH File Transfer and to :ref:`sftp_browser`. Both log in with what the SSH session of the connection
uses:

- **Private key file** - From the PuTTY session of the connection (:menuselection:`Connection --> SSH --> Auth` in
  PuTTY), or from ``-i`` in the SSH options of the connection. You can also enter or pick a file. Supported are the formats
  of PuTTY (``.ppk``, versions 2 and 3), OpenSSH, PKCS#8 and PEM with Ed25519, ECDSA (nistp256, nistp384, nistp521) and RSA.
- **Password vault** - User, password and private key are read from 1Password, Passwordstate or Delinea Secret Server, see
  :doc:`/howtos/credvault`. You are asked first if this server has not got the secret before. The login is only used
  for the server of the connection: it is forgotten when you enter another host or port.
- **SSH agent** - The keys in Pageant and in the OpenSSH agent of Windows, whose pipe 1Password uses too. An agent is not
  used if it is turned off in the PuTTY session or with ``-noagent`` in the SSH options.

If a key file is encrypted, its passphrase is asked for each time you connect and is not saved. No passphrase is needed
for a PuTTY file whose key is in the agent.

The private key is tried first, then the password, then the keys of an agent. If there is a private key, the other keys of
an agent are not tried. If the key cannot be used, a message says why and the password is used.

Verifying the server
====================
Every SSH server identifies itself with a host key. The plugin checks it before it sends the user name and
the password.

**New server**
 The first time you connect to a host and port, a window shows the type of the key and its SHA-256
 fingerprint. Compare the fingerprint with one that you got from the administrator of the server in another
 way, and select **Trust and save** only if they are the same.

**Changed key**
 If a server presents another key than the saved one, a warning shows both fingerprints. Either the key of
 the server was replaced, or someone is intercepting the connection. To continue you have to confirm that
 you verified the new fingerprint, and then select **Replace saved key and connect**.

**Cancel** is the default button in both cases. The transfer then ends and no credentials are sent. The same
happens if no question can be shown, if the key cannot be saved, or if the saved keys cannot be read.

Supported key types are Ed25519, ECDSA (NIST P-256, P-384 and P-521) and RSA. Host certificates are not
supported.

Saved host keys
---------------
Trusted keys are saved in the file ``ssh-transfer-known-hosts``:

- Normal version: :code:`%AppData%\Huherko Remote`
- Portable version: the folder of Huherko Remote

The file is used by this plugin only. Keys that PuTTY or OpenSSH have saved are not used, and the
file does not hold passwords. It is a text file: a header line, then one line for each host and port with the
host, the key type and the public key. A port other than 22 is written as ``[host]:port``::

    # mRemoteNG SshTransfer known hosts, format 1
    server.example.com ssh-ed25519 AAAA...
    [server.example.com]:2222 ssh-ed25519 AAAA...

A name and the IP address of the same server are separate entries.

To forget a key, delete its line; to forget all keys, delete the file. If the header is missing or any line is
not valid, the whole file is treated as damaged and no transfer is made until it is repaired or deleted.

Limits
======
- Opening an SFTP connection fails if the server does not answer a request within 60 seconds.
- An upload is given up if no data is transferred for 2 minutes.
- After all data has been sent, the server has 5 minutes, and 2 more for each GiB of the file, to confirm the
  upload.

A file of any size can take as long as it needs while data is being transferred.

Troubleshooting SSH File Transfer
=================================
To troubleshoot issues with SSH File Transfer, consult the notifications and the log. The path of the log file
is shown under :menuselection:`File --> Options --> Notifications`.

Common Issues
-------------
SSH File Transfer is missing from the Tools menu
 The plugin is not installed, was turned off, or could not be loaded.
 Check :menuselection:`File --> Options --> Plugins` and the log.

Please fill all fields
 Host, port, user, local file and remote file are all required.

SSH transfer failed.
 No connection could be made; the reason follows in the message. Common reasons are a host or port that cannot
 be reached, a rejected user name, password or private key, or a server that does not accept the kind of login.

SSH host key verification failed
 The host key was not trusted, so no credentials were sent. The message names the reason, the host and the
 fingerprint. See `Verifying the server`_.

The known-hosts file ... is damaged
 See `Saved host keys`_.

SSH background transfer failed!
 The connection was made but the upload failed. Common reasons are a remote folder that does not exist or
 cannot be written to, or a remote path that is a folder.
