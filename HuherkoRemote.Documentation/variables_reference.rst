.. _variables_reference:

*******************
Variables Reference
*******************

Variables (also called parameters) can be used with External Tools to dynamically insert connection properties into commands and arguments.

Available Variables
===================

Huherko Remote supports the following variables:

%NAME%
    The display name of the connection.

%HOSTNAME%
    The hostname or IP address of the connection.

%PORT%
    The port number for the connection.

%USERNAME%
    The username configured for the connection.

%PASSWORD%
    The password configured for the connection.

%DOMAIN%
    The domain configured for the connection.

%DESCRIPTION%
    The description text of the connection.

%MACADDRESS%
    The MAC address configured for the connection.

%USERFIELD%
    The custom user field configured for the connection.

Fields of Your Own
==================

In **User Fields** in the properties of a connection or folder you can define more variables, each in a line of its own or after
a semicolon:

.. code-block:: text

   AssetTag=4711
   Site=Oslo
   Mount="/srv/data;ro"

A tool then gets ``4711`` for %AssetTag%.

- A name begins with an English letter and has only English letters, digits and underscores. Anything else is not a variable.
- A value that contains a semicolon or a line break goes in quotation marks. Double a quotation mark inside them.
- A connection inherits all fields of its folder or has all of its own. They are not mixed.
- The variables above and the environment variables of Windows keep their meaning: a field with such a name is not used. So a list
  of somebody else cannot change what ``%ProgramFiles%`` is.
- The fields are saved without encryption, in the connections file, in the database and in exports. Do not enter passwords.

The box for the arguments of an external tool offers the names that are in the list after you have typed a percent sign.

.. note::

   Programs that do not know these fields ignore them in a connections file, and **remove them when they save the file**. This goes for
   earlier versions of Huherko Remote and for the original program. Databases are protected: such a program still shows the list, but does
   not save to it.

Environment Variables
======================

Huherko Remote will also expand environment variables such as %PATH% and %USERPROFILE%. If you need to use an environment
variable with the same name as a Huherko Remote variable, use \\% instead of %. The most common use of this is for the
USERNAME environment variable. %USERNAME% will be expanded to the username set in the currently selected connection.
\\%USERNAME\\% will be expanded to the value set in the USERNAME environment variable.

Preventing Variable Expansion
==============================

If you need to send a variable name to a program without Huherko Remote expanding it, use ^% instead of %.
Huherko Remote will remove the caret (^) and leave the rest unchanged.
For example, ^%USERNAME^% will be sent to the program as %USERNAME% and will not be expanded.

Rules for Variables
===================

- Variables always refer to the currently selected connection.
- Variable names are case-insensitive.
- Variables can be used in both the Filename and Arguments fields in External Tools.

Special Character Escaping
===========================

Expanded variables will be escaped using the rules below. There are two levels of escaping that are done:

1. Escaping for standard argument splitting (C/C++ argv, CommandLineToArgvW, etc)
2. Escaping shell metacharacters for ShellExecute.

Argument Splitting Escaping
----------------------------

- Each quotation mark will be escaped by a backslash
- One or more backslashes (\\) followed by a quotation mark ("):
   - Each backslash will be escaped by another backslash
   - The quotation mark will be escaped by a backslash
      - If the connection's user field contains ``"This"`` is a ``\"test\"``
      - Then %USERFIELD% is replaced with ``\"This\"`` is a ``\\\"test\\\"``
- A variable name followed by a quotation mark (for example, %USERFIELD%") with a value ending in one or more backslashes:
   - Each backslash will be escaped by another backslash
   - Example:
      - If the connection's user field contains ``c:\Example\``
      - Then "%USERFIELD%" is replaced with ``"c:\Example\\"``

To disable argument splitting escaping for a variable, precede its name with a minus (-) sign. For example: %-USERFIELD%

Shell Metacharacter Escaping
-----------------------------

- The shell metacharacters are ( ) % ! ^ " < > & |
- Each shell metacharacter will be escaped by a caret (^)

To disable both argument splitting and shell metacharacter escaping for a variable, precede its name with an exclamation point (!).
For example, %!USERFIELD%. This is not recommended and may cause unexpected results.

Batch Files and cmd
-------------------

When the Filename is a batch file (.cmd or .bat) or cmd itself, cmd reads the arguments. It also ends an argument at a comma (,),
a semicolon (;) and an equals sign (=), so other rules apply to these tools:

- The value of a variable stays one argument. When cmd would split it or give a part of it another meaning, it is put in
  quotation marks. In a batch file, %~1 is the first argument without them, and %1 is with them.
- A variable inside quotation marks, for example ``"%PASSWORD%"``, also stays one argument. Use this when the variable is only a part
  of an argument.
- For a batch file the quotation marks go around the whole argument, also when it has other text, as in ``user:%PASSWORD%``.
- A quotation mark in the value is doubled. A percent sign and the other metacharacters reach the tool unchanged.
- %-USERFIELD% and environment variables can hold several arguments, with spaces between them.
- %!USERFIELD% outside quotation marks is a part of the command line. Use it for a user field that holds a whole command,
  for example ``/k %!USERFIELD%``.
- A value with a line break cannot be passed. The tool is then not started.

Only variables that have been expanded will be escaped. It is up to you to escape the rest of the arguments.

See Also
========

- :ref:`external_tools` - For information on using variables with External Tools
