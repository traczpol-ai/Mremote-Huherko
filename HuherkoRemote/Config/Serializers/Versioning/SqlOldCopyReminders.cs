// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HuherkoRemote.Config.Serializers.Versioning
{
    /// <summary>
    /// When the user wants to be reminded of a copy with old passwords. One line for each answer: the database, the copy, and
    /// the day of the next reminder or <see cref="Never"/>.
    /// </summary>
    internal static class SqlOldCopyReminders
    {
        /// <summary>By then everybody should have worked with the new list.</summary>
        public static readonly TimeSpan FirstAfter = TimeSpan.FromDays(14);

        public static readonly TimeSpan AgainAfter = TimeSpan.FromDays(7);

        private const string Never = "never";
        private const string TimeFormat = "yyyy-MM-ddTHH:mm:ssZ";

        public static bool IsDue(string answers, string database, SqlOldCopy copy, DateTime now)
        {
            if (now - copy.Created < FirstAfter) return false;
            string answer = Lines(answers).LastOrDefault(line => line[0] == database && line[1] == copy.Id)?[2];
            return answer == null || (answer != Never && (!TryParse(answer, out DateTime next) || next <= now));
        }

        /// <param name="next">Null for never again</param>
        /// <param name="existing">The copies in the database. Answers about others of this database are dropped.</param>
        public static string Answer(string answers, string database, SqlOldCopy copy, DateTime? next, IEnumerable<SqlOldCopy> existing)
        {
            HashSet<string> keep = existing.Where(other => other.Id != copy.Id).Select(other => other.Id).ToHashSet();
            IEnumerable<string[]> lines = Lines(answers).Where(line => line[0] != database || keep.Contains(line[1]))
                .Append([database, copy.Id, next?.ToString(TimeFormat, CultureInfo.InvariantCulture) ?? Never]);
            return string.Join("\n", lines.Select(line => string.Join("\t", line)));
        }

        private static IEnumerable<string[]> Lines(string answers) =>
            (answers ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(line => line.Split('\t')).Where(line => line.Length == 3);

        private static bool TryParse(string text, out DateTime time) =>
            DateTime.TryParseExact(text, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out time);
    }
}
