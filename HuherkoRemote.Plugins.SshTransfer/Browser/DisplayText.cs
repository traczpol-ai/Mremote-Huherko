using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>How values from a server are shown.</summary>
internal static class DisplayText
{
    private static readonly string[] Units = ["KB", "MB", "GB", "TB", "PB", "EB"];

    /// <summary>
    /// A name from a server without the characters that would change how the text around it looks, such as
    /// line breaks and marks which reverse the direction of writing.
    /// </summary>
    public static string Clean(string name) => string.Concat(name.EnumerateRunes().Select(rune => Rune.GetUnicodeCategory(rune)
        is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator
        ? "\uFFFD"
        : rune.ToString()));

    public static string Size(long bytes)
    {
        if (bytes < 1024)
        {
            return bytes.ToString("N0", CultureInfo.CurrentCulture) + " B";
        }

        double value = bytes;
        int unit = -1;
        do
        {
            value /= 1024;
            unit++;
        }
        while (value >= 1024 && unit < Units.Length - 1);

        return value.ToString("N1", CultureInfo.CurrentCulture) + " " + Units[unit];
    }

    public static string Time(DateTime? utc) => utc?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? string.Empty;
}
