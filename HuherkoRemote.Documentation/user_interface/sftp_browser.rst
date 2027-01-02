.. _sftp_browser:

**********
SFTP Files
**********

SFTP Files shows the files of an SSH server and lets you download, upload, rename and delete them. It is a plugin in
``HuherkoRemote.Plugins.SshTransfer.dll``, comes with Huherko Remote and can be turned off under
:menuselection:`File --> Options --> Plugins`.

It needs an SSH server with the SFTP subsystem that accepts a password or a private key, see :ref:`ssh_transfer_keys`.
Keyboard-interactive authentication is not supported. The server is checked as described in
:ref:`ssh_file_transfer`, and the saved host keys are the same.

Opening
=======
- Right-click the tab of an open SSH connection and choose **Browse Files (SFTP)**. If the session goes through an SSH
  tunnel, so do the files, as long as the session is open. A tunnel gets another local port each time, so the host
  key is asked about again.
- Right-click an SSH connection in the connection tree and choose the same command. It is not available for a
  connection with an SSH tunnel: open the connection first.
- :menuselection:`Tools --> SFTP Files` opens the window without filling in anything.

Host, port, user, password and private key are taken from the connection, also if they are in a password vault. In a list
where every user has a login of their own, the remembered login is used. If nothing is missing, the connection is made at once; otherwise fill in the fields and
select **Connect**. There is one window, which shows one server at a time.

Working with files
==================
Double-click a folder to open it, or enter a path. **Up** or :kbd:`Backspace` goes to the folder above and
**Refresh** or :kbd:`F5` reads the folder again. Select a column header to sort. A name that ends with ``->`` is a
symbolic link; a double-click opens the folder it leads to. Files are never opened or started.

- **Download** saves the selected files and folders in a local folder that you choose.
- **Upload files** and **Upload folder** copy local files into the folder that is shown.
- **New Folder**, **Rename** (:kbd:`F2`) and **Delete** (:kbd:`Delete`) change the files on the server. A deletion is
  always confirmed first, includes everything in the selected folders and cannot be undone.

If a file exists already, you are asked whether to overwrite or to keep it, for this file or for all. One operation runs
at a time. **Cancel** stops it, and so does closing the window.

A download is written to a file that ends with ``.huherko-part`` and takes its final name only when it is complete. An
existing file therefore stays as it was if the download fails or is cancelled. An **upload** writes directly to the
remote file, which may be incomplete after an upload that failed or was cancelled.

If one file fails, the others go on. What was left out is listed in the notifications.

What is left out
================
- Files whose names Windows cannot use or understands in another way, for example names with ``\``, ``:`` or ``?``,
  names that end with a dot or a space, and names of devices such as ``NUL``.
- The second of two names in a folder that differ only in upper and lower case.
- Symbolic links inside a folder that is downloaded, uploaded or deleted. They are not followed: a deletion removes the
  link and never what it leads to. A link that you select yourself is downloaded as the file it leads to.
  OpenSSH for Windows refuses to delete a link to a folder.
- Devices, pipes and sockets.

Nothing is written outside of the folder that you chose, also not through a link in it.

Limits
======
- A command fails if the server does not answer within 60 seconds, a transfer if there is no progress for 2 minutes.
  The connection is then closed.
- A cancelled operation that does not stop within 10 seconds loses its connection.
- A folder with more than 100,000 entries cannot be shown, and folders nested more than 100 levels deep are left out.
- Permissions are shown but cannot be changed. An upload does not keep the time of the file, a download does.
