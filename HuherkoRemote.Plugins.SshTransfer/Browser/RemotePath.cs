using System;
using System.Linq;

namespace HuherkoRemote.Plugins.SshTransfer.Browser;

/// <summary>Paths on the server, which are always written with slashes.</summary>
internal static class RemotePath
{
    /// <summary>Whether the text can be the name of one entry of a folder, and cannot lead out of it.</summary>
    public static bool IsName(string name) => name is not ("" or "." or "..") && !name.Contains('/') && !name.Contains('\0');

    public static string Combine(string folder, string name)
    {
        if (!IsName(name))
        {
            throw new ArgumentException("Not the name of a remote file.", nameof(name));
        }

        return folder.EndsWith('/') ? folder + name : folder + "/" + name;
    }

    /// <summary>The folder above, or the path itself if there is none.</summary>
    public static string Parent(string path)
    {
        string trimmed = path.TrimEnd('/');
        int slash = trimmed.LastIndexOf('/');
        return slash switch
        {
            < 0 => path,
            0 => "/",
            _ => trimmed[..slash],
        };
    }
}
