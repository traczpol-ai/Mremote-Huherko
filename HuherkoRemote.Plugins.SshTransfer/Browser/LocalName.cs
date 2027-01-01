using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>
/// Decides whether a name from a server can be the name of a local file. Windows gives some names another
/// meaning: a path, a device, an alternate stream, or a file with a slightly different name.
/// </summary>
internal static class LocalName
{
    private const int MaxLength = 255;

    private static readonly HashSet<string> Devices = new(
        new[] { "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$", "CLOCK$" }
            .Concat("0123456789\u00B9\u00B2\u00B3".SelectMany(digit => new[] { "COM" + digit, "LPT" + digit })),
        StringComparer.OrdinalIgnoreCase);

    public static bool IsSafe(string name) =>
        name.Length is > 0 and <= MaxLength &&
        !name.Any(c => c < ' ' || "<>:\"/\\|?*".Contains(c)) &&

        // Windows drops these, which also covers "." and "..".
        name[^1] is not ('.' or ' ') &&

        // "NUL.txt" and "NUL .txt" are the device too.
        !Devices.Contains(name.Split('.')[0].TrimEnd(' '));

    /// <summary>The path of the name in the folder. It throws if that were anywhere but directly in the folder.</summary>
    public static string Combine(string folder, string name)
    {
        if (IsSafe(name))
        {
            string parent = Path.GetFullPath(folder);
            string path = Path.GetFullPath(Path.Combine(parent, name));
            if (string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(parent), StringComparison.OrdinalIgnoreCase))
            {
                return path;
            }
        }

        throw new IOException("The name cannot be used for a local file.");
    }
}
