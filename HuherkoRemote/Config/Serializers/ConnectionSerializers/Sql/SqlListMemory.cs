using System;
using System.Collections.Generic;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using HuherkoRemote.Properties;
using HuherkoRemote.Security.MasterPassword;

namespace HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql
{
    /// <summary>
    /// What this computer knows about the lists in databases, in the options of the user: an earlier copy of a list, or one without
    /// its mark, looks like an unchanged one to somebody who has never seen the list.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal static class SqlListMemory
    {
        private static readonly Lock Gate = new();

        /// <param name="ListId">Of the mark that was seen last, or empty</param>
        /// <param name="Save">The number of the save in it</param>
        /// <param name="AcceptedHash">A list without a valid mark that the user trusts, although he cannot write a new mark</param>
        internal sealed record Entry(string ListId, long Save, string AcceptedHash);

        internal static Entry Find(ConnectionListIdentity list)
        {
            lock (Gate) return Read().GetValueOrDefault(IdOf(list));
        }

        /// <summary>A list with a valid mark was loaded or saved. Two of them can end in another order than they began.</summary>
        internal static void Remember(ConnectionListIdentity list, string listId, long save)
        {
            lock (Gate)
                Write(list, new Entry(listId, Find(list) is { } known && known.ListId == listId ? Math.Max(known.Save, save) : save, ""));
        }

        /// <summary>The user trusts an earlier copy of the list.</summary>
        internal static void GoBack(ConnectionListIdentity list, string listId, long save) => Write(list, new Entry(listId, save, ""));

        internal static void AcceptContent(ConnectionListIdentity list, string hash)
        {
            Entry known = Find(list);
            Write(list, new Entry(known?.ListId ?? "", known?.Save ?? 0, hash));
        }

        internal static void Forget(ConnectionListIdentity list) => Write(list, null);

        private static void Write(ConnectionListIdentity list, Entry entry)
        {
            lock (Gate)
            {
                Dictionary<string, Entry> entries = Read();
                string id = IdOf(list);
                Entry known = entries.GetValueOrDefault(id);
                if (entry == known) return;
                if (entry == null) entries.Remove(id);
                else entries[id] = entry;
                OptionsSecurityPage.Default.MarkedDatabases = JsonSerializer.Serialize(entries);
                // The number goes up with every change of the list. The options are written at the end for that.
                if (entry == null || known == null || entry.ListId != known.ListId || entry.AcceptedHash != known.AcceptedHash || entry.Save < known.Save)
                    OptionsSecurityPage.Default.Save();
            }
        }

        private static Dictionary<string, Entry> Read()
        {
            try
            {
                string stored = OptionsSecurityPage.Default.MarkedDatabases;
                return string.IsNullOrEmpty(stored) ? [] : JsonSerializer.Deserialize<Dictionary<string, Entry>>(stored) ?? [];
            }
            catch (JsonException)
            {
                return [];
            }
        }

        private static string IdOf(ConnectionListIdentity list) =>
            Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(list.Key)), 0, 16);
    }
}
