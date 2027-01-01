***********
Connections
***********

The connections dialog is the main collection of all connections that inside Huherko Remote.
This document will explain the details of the connections dialog.

Connection Tree
===============

Menu Items
----------

.. figure:: /images/connections_top_bar.png

- **Red** - New Connection
- **Green** - New Folder
- **Blue** - View (Expand/Collapse all folders)
- **Yellow** - Ascending sort

New Connection
--------------

.. tip::

    You can also duplicate an existing connection. Just right click on folder or connection to duplicate the item. The information is then carried over for editing. This can save a lot of time when the connection list is large.

.. tip::

    When inside an SSH session you can open the PuTTY menu by holding down the CTRL key while right-clicking into the session window.

Creates a new connection item in the connections dialog after where cursor is present.

Connect with another login
--------------------------
Right-click a connection and choose **Connect with another login...** to enter a user name, a domain and a password for one session. They
are used instead of the login that is saved with the connection or read from a password vault, and are not saved anywhere. Reconnecting
or duplicating the tab uses them again, as long as the connection still leads to the same server. This works in connections files and in
databases.

New Folder
----------

.. tip::

    Folders can help to make adding connections easier. By setting a folder with some values that can be inheritaded down to the connections.

Creates a new folder in connections dialog after where cursor is present.

View
----
Collapses or expands all directories in the connection dialog.
Useful when working with a lot of connections sorted in different directories.

Ascending
---------
Works like a sort or a refresh to get connection in ascending order.
(Descending order is note supported yet) When you have been moving around in the tree of connections,
just click this item to refresh the list and get everything in ascending ordering.

Connection Search
==========
:menuselection:`View --> Connection Search` opens a window that lists the connections that match a text. It can be docked at any edge
or float, and the program opens it again in the same place. The tree stays as it is.

- Every word must be in the name, the address, the description or the name of a folder of the connection. So ``oslo web`` finds
  the connection *web01* in the folder *Oslo*.
- :kbd:`Enter` connects to the selected result, and so does a double-click. :kbd:`Down` goes from the text to the results,
  :kbd:`Esc` back to the text, and there it clears it.
- Right-click a result to find it in the tree.

The list shows the name, the folder, the address and the protocol. Logins and the user field are neither shown nor searched. A
description is searched but not shown, because it may contain something that is not meant for everyone who sees your screen.
=======

Status of the servers
=====================

If :menuselection:`Tools --> Options --> Connections --> Show in the connection tree whether servers are available` is turned on, the
icon of a connection has a mark:

- **Green dot** - the port of the connection accepted a TCP connection. That does not mean that you can sign in.
- **Red cross** - the server refused the connection or did not answer within three seconds. A firewall can be the reason.
- **No mark** - not known.

The status stays unknown for connections through an SSH tunnel, an RD Gateway or a VNC proxy, for connections whose address a plugin finds
(such as Amazon EC2), for protocols without an ordinary port (PowerShell, WSL, Terminal, AnyDesk, external tools), when the name of
the server cannot be found, and when your computer has no network.

Only connections in open folders are checked, about once a minute, at most eight at a time, and only while the list is visible. Nothing is
sent after the TCP connection is open.

.. warning::

   The servers and the devices in between see these attempts and may write them to their logs. A program that blocks suspicious addresses
   can take them for a port scan and block your computer. Ask the administrator of the network if you are not sure.

.. _log-off-a-session:

Log off a session
=================

Closing a tab only disconnects: an RDP session keeps running on the server, with its programs and
open files, until someone logs it off. **Log off** ends the session itself.

- Click the **icon at the left of the connection's tab**. When the connection can log off, the icon
  is framed and its tooltip says "Log off this session" as the mouse moves over it.
- Or right-click the tab and choose **Log off**.

Huherko Remote asks first, with **No** as the default, because unsaved work in the session is lost.
"Do not show this message again" stops the question; turn it back on in
**Options > Advanced > Ask before logging off a session**.

How it works, and its limits:

- **RDP (Windows):** Huherko Remote types the keys a user would: :kbd:`Win+R`, ``shutdown /l /f`` and
  :kbd:`Enter`. This is a **forced** log off: open programs are closed without asking, so it can't
  hang on a "save changes?" question nobody sees. Unsaved work in the session is lost.
  Because it types, the session has to accept keystrokes:

  - It does **not** work while the session is locked: unlock it first.
  - It does not work where Group Policy removes the Run box (:kbd:`Win+R`), or on Server Core,
    which has no Run box.
  - The keys are looked up in your current keyboard layout, which RDP also uses for the session
    by default. If the session uses a different layout, the command may be typed wrongly.
  - RDP to Linux (e.g. xrdp) is not supported.

- **SSH, Telnet and rlogin:** Huherko Remote types ``exit`` and :kbd:`Enter` into the shell. Inside a
  nested shell (``sudo -s``, ``su``) that only leaves the nested shell, and inside a program such
  as an editor it is typed as text, so return to the login shell first.

- Raw, serial, VNC and other connections don't offer Log off.

Configuration
=============

.. figure:: /images/connections_main.png

Config dialog to setup the connection specific properties.
This includes inheritance from other items before the item and more.
Details below is about how to work with this dialog to get the most out of connections and configuration.

Menu Items
----------

.. figure:: /images/config_top_bar.png

- **Red** - Sort values Categories or Alphabetical
- **Green** - Show Properties, Inheritance values
- **Blue** - Connection icon
- **Yellow** - Host status (based on ICMP ping)

Sort Values
-----------
Sorts the values in properties either by Categories or Alphabetically.

- Categories sort - Shows values in categories with expanding options.
- Alphabetical sort - Expands everything and shows values in alphabetical order instead

Icon
----

.. note::

    Don't forget that Huherko Remote will save the change on exit auto unless you have unchecked this setting in options.

The icon indicates the visual identifier for the connection.
Clicking the icon will let you set a different icon for the connection.

Tab Color
---------

.. note::

    The Tab Color property is available in the Display category of the connection properties.

You can set a custom color for connection tabs to help distinguish between different environments (e.g., Development, Testing, Production).
This can be especially useful when working with critical systems like Live servers, where you want a clear visual reminder.

To set a tab color:

1. Select your connection in the Connections panel
2. In the Config panel, expand the **Display** category
3. Find the **Tab Color** property
4. Enter a color name (e.g., "Red", "Green", "Blue") or a hex color code (e.g., "#FF0000", "#00FF00")
5. Leave empty to use the default theme color

The tab color will be applied when you open the connection. You can use inheritance to set the same color for multiple connections in a folder.

Status
------

.. note::

    In order for this to work you have to open up ICMP. On windows servers this is also disabled in windows firewall.

Is a indicator that will glow red or green depending on the status of the host.
The status is based on ICMP ping to the host.


Creating a connection
=====================

.. tip::

    You can see an indicator in the properties window that is glowing green:

    .. figure:: /images/connections_status.png

    This icon does a ICMP ping on to check response from the server. If it glows green it indicates a connection response can be made using ping to the host. However this is turned off on windows by default. You have to enable ICMP and allow the firewall access for it.


Right click on the root item (the little blue globe named **Connections**)
in the Connections panel and select **New Connection**.

.. figure:: /images/connections_rightclick_menu.png

A new item shows up under the root item. You can give it a name now (or rename it later).
We'll just call this connection "Test" for the moment.

.. figure:: /images/connections_test_item.png

Now lets look at the config panel in the bottom left, just under the connections panel.
As you may notice this is where you configure all the properties of connections and folders.

.. figure:: /images/connections_config.png

Fill in the necessary properties and you have just created your first connection!
You can now connect to the server with a simple double-click on the "Test"-connection!

Opening and Closing Connections
===============================

.. note::

    If the connecting fails, the notifications panel will pop up and show an error message describing the problem.

There are multiple ways to open a connection in Huherko Remote,
but the easiest way is to double click the connection in the Connections panel.
If you double click the connection you will notice that the connection is going
to try and open in a new panel called "General" and under a tab called "Test".
If all goes well you should see the remote desktop without any problems.

.. figure:: /images/connections_open.png

To close the connection you can do any of the following:

- Log off in the start menu (Closes the connection and logs you out completely from RDP)
- Close the panel with the (Which leaves your session active on server but closes connection in Huherko Remote)
- Close the connection tab with (Also keeps your login active on server but closes RDP connection in Huherko Remote)
- Double click the connection tab (Same as above where the connection is active on server but closes RDP connection in Huherko Remote)
