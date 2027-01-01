*****************
WinBox (MikroTik)
*****************

WinBox is the program of MikroTik for managing RouterOS devices. Huherko Remote can start it for a connection and show its window
in the tab.

Huherko Remote does not contain WinBox. Get it from MikroTik, and then choose ``WinBox.exe`` in **Options - Advanced**. Only this
program is started. A connections file cannot name another one.

Connection Properties
=====================

.. list-table::
   :widths: 30 70
   :header-rows: 1

   * - Property
     - Description
   * - Protocol
     - ``WinBox (MikroTik)``
   * - Hostname
     - The name, the IP address or the MAC address of the router
   * - Port
     - 8291, unless it was changed on the router. Not used with a MAC address.
   * - Username and Password
     - Used together. If one of them is empty or begins with a hyphen, WinBox only gets the address and you log in there.

The password
============

WinBox accepts a password only on its command line. It cannot read one from its standard input, from a file or from the environment.
As long as WinBox runs, other programs in your Windows account, and administrators, can read its command line.

So Huherko Remote asks before it passes a saved password for the first time:

- **I type it in WinBox**: WinBox only gets the address.
- **Pass it on the command line**: WinBox logs in at once.

If you choose not to be asked again, you can change the answer later in **Options - Advanced**.

To log in without a password on the command line and without typing it each time, save the router in the list of WinBox itself, and
protect that list with a file password.

Notes
=====

- When the tab is closed, WinBox gets three seconds to save its workspace, and is ended after that.
- If WinBox updates itself, it starts anew outside of the tab, and the tab is closed.
- Connections over a RoMON agent are not supported.
- Programs that do not know this protocol, such as earlier versions of Huherko Remote, show such a connection as another one.
