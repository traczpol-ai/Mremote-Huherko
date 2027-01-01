*************
SSH Tunneling
*************

You can use any configured SSH connection to be used as a tunnel server for another connection.

.. figure:: /images/ssh_tunnel.png

If an SSH Tunnel is configured the connection is searched and if found a free local TCP port determined. The SSH tunnel connection
is setup with additional parameters for the tunnel. The original connection info is copied and the copy is modified to connect
to local host and the local TCP port and the target connection is opened.

Before the target connection is opened, Huherko Remote checks that the local port belongs to the PuTTY of this tunnel.
If another program on the computer listens there, the connection is not opened and a message says so.

You can use the SSH connection attribute for additional SSH options. It can be used by all
normal SSH connections as well to specify any additional options, e.g. to not start a shell which some SSH servers.

Huherko Remote asks before it passes an option to PuTTY that could act on your computer or network, because a
connections file may come from someone else. These options are used without a question: ``-ssh``, ``-2``, ``-4``,
``-6``, ``-C``, ``-N``, ``-T``, ``-t``, ``-v``, ``-x``, ``-a``, ``-noagent``, ``-noshare``, ``-no-trivial-auth``,
``-l``, ``-P``, ``-pw``, ``-load``, ``-i`` with a key that is not on a network path, and ``-L port:host:port``.
Your consent covers the same options until Huherko Remote is closed.
