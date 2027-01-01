// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Config.DataProviders;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Security;

namespace HuherkoRemote.Credential.Personal
{
    /// <summary>
    /// Keeps the logins in one file, encrypted as a whole, so that it does not even show which connections or user names
    /// are in it. It is read again every time, because another window of the program may have changed it.
    /// </summary>
    /// <param name="protection">
    /// Encrypts for the Windows account of the user, so it gets no password: <see cref="Security.SymmetricEncryption.DpapiCryptographyProvider"/>.
    /// </param>
    [SupportedOSPlatform("windows")]
    public sealed class FilePersonalLoginStore(string path, ICryptographyProvider protection) : IPersonalLoginStore
    {
        private const int CurrentVersion = 1;
        private const string MutexName = @"Local\HuherkoRemote.PersonalLogins";

        private readonly string _path = path ?? throw new ArgumentNullException(nameof(path));
        private readonly ICryptographyProvider _protection = protection ?? throw new ArgumentNullException(nameof(protection));
        private bool _hasReportedUnreadable;

        public StoredLogin Find(PersonalLoginKey key)
        {
            try
            {
                Entry entry = Locked(() => Read(out _)).FirstOrDefault(candidate => candidate.IsFor(key));
                return entry == null ? null : new StoredLogin(new PersonalLogin(entry.Username, entry.Domain, entry.Password), entry.Approvals ?? []);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Report(ex.Message);
                return null;
            }
        }

        public void Save(PersonalLoginKey key, StoredLogin login)
        {
            Entry added = new(key.DatabaseId, key.NodeId, key.Kind.ToString(), login.Login.Username, login.Login.Domain, login.Login.Password, [.. login.Approvals]);
            Change(entries => entries.Where(entry => !entry.IsFor(key)).Append(added));
        }

        public bool Remove(PersonalLoginKey key) => Change(entries => entries.Where(entry => !entry.IsFor(key)));

        public void RemoveMissing(string databaseId, IReadOnlySet<string> nodeIds) =>
            Change(entries => entries.Where(entry => entry.DatabaseId != databaseId || nodeIds.Contains(entry.NodeId)));

        /// <returns>False if the change makes no difference.</returns>
        private bool Change(Func<IEnumerable<Entry>, IEnumerable<Entry>> change) => Locked(() =>
        {
            List<Entry> before = Read(out bool isUnreadable);
            List<Entry> after = change(before).ToList();
            if (after.SequenceEqual(before)) return false;

            // It may be readable again, for example with the profile of the user from a backup.
            if (isUnreadable)
                File.Move(_path, $"{_path}.unreadable-{DateTime.Now.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture)}");

            string data = _protection.Encrypt(JsonSerializer.Serialize(after), null);
            AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(new Contents(CurrentVersion, data)));
            _hasReportedUnreadable = false;
            return true;
        });

        private List<Entry> Read(out bool isUnreadable)
        {
            isUnreadable = false;
            if (!File.Exists(_path)) return [];

            try
            {
                Contents contents = JsonSerializer.Deserialize<Contents>(File.ReadAllText(_path));
                if (contents?.Version != CurrentVersion)
                    throw new JsonException($"The version is {contents?.Version}.");
                return JsonSerializer.Deserialize<List<Entry>>(_protection.Decrypt(contents.Data, null)) ?? [];
            }
            catch (Exception ex) when (ex is EncryptionException or JsonException)
            {
                isUnreadable = true;
                Report(Language.PersonalLoginsOtherAccount);
                return [];
            }
        }

        private void Report(string reason)
        {
            if (_hasReportedUnreadable) return;
            _hasReportedUnreadable = true;
            Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, string.Format(Language.PersonalLoginsUnreadable, _path, reason));
        }

        private static T Locked<T>(Func<T> action)
        {
            using Mutex mutex = new(false, MutexName);
            try
            {
                mutex.WaitOne();
            }
            catch (AbandonedMutexException)
            {
                // The other program ended in the middle. The file is replaced in one step, so it is complete.
            }

            try
            {
                return action();
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }

        private sealed record Contents(int Version, string Data);

        private sealed record Entry(string DatabaseId, string NodeId, string Kind, string Username, string Domain, string Password, string[] Approvals)
        {
            public bool IsFor(PersonalLoginKey key) =>
                DatabaseId == key.DatabaseId && NodeId == key.NodeId && Kind == key.Kind.ToString();
        }
    }
}
