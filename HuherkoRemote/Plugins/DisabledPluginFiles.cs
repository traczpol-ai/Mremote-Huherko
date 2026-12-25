using System;
using System.Collections.Generic;
using System.Configuration;
using System.Text.Json;

namespace HuherkoRemote.Plugins;

/// <summary>
/// The files that contain nothing but disabled plugins, by their names, with what the options show about these plugins. The
/// options only name the plugins, and which file a plugin is in is not known without loading the file.
/// </summary>
internal static class DisabledPluginFiles
{
    internal static Dictionary<string, List<PluginCatalogEntry>> Read()
    {
        Dictionary<string, List<PluginCatalogEntry>> files = new(StringComparer.OrdinalIgnoreCase);
        string stored = Properties.Settings.Default.DisabledPluginFiles;
        if (string.IsNullOrEmpty(stored)) return files;

        try
        {
            foreach ((string file, List<PluginCatalogEntry> entries) in JsonSerializer.Deserialize<Dictionary<string, List<PluginCatalogEntry>>>(stored) ?? [])
            {
                if (entries is { Count: > 0 }) files[file] = entries;
            }
        }
        catch (JsonException ex)
        {
            // The files are loaded once more to find out.
            App.Runtime.MessageCollector.AddExceptionMessage("Reading the list of disabled plugin files failed", ex);
        }

        return files;
    }

    internal static void Write(Dictionary<string, List<PluginCatalogEntry>> files)
    {
        string value = files.Count == 0 ? string.Empty : JsonSerializer.Serialize(files);
        if (value == Properties.Settings.Default.DisabledPluginFiles) return;

        Properties.Settings.Default.DisabledPluginFiles = value;
        try
        {
            Properties.Settings.Default.Save();
        }
        catch (Exception ex) when (ex is ConfigurationErrorsException or System.IO.IOException or UnauthorizedAccessException)
        {
            App.Runtime.MessageCollector.AddExceptionMessage("Saving the list of disabled plugin files failed", ex);
        }
    }
}
