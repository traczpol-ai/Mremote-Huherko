using System;
using System.Collections.Generic;
using System.Linq;

namespace HuherkoRemote.Tools
{
    /// <summary>
    /// Reads the fields that users define for external tools: <c>Name=Value</c>, each in a line of its own or after a
    /// semicolon. A value in quotation marks can contain both, and a doubled quotation mark is one in the value.
    /// </summary>
    internal static class UserFields
    {
        /// <summary>The fields with a name that can be a variable. Everything else is left out.</summary>
        public static IEnumerable<(string Name, string Value)> Read(string text)
        {
            foreach (string field in Split(text ?? ""))
            {
                int separator = field.IndexOf('=');
                if (separator < 0) continue;

                string name = field[..separator].Trim();
                if (IsName(name)) yield return (name, Unquote(field[(separator + 1)..].Trim()));
            }
        }

        /// <summary>Variables do not distinguish capital letters. The first field with the name counts.</summary>
        public static bool TryGet(string text, string name, out string value)
        {
            foreach ((string Name, string Value) field in Read(text).Where(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                value = field.Value;
                return true;
            }

            value = null;
            return false;
        }

        /// <summary>A - or ! at the start would mean something else in a variable.</summary>
        private static bool IsName(string name) => name.Length > 0 && char.IsAsciiLetter(name[0]) && name.All(IsNameCharacter);

        internal static bool IsNameCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character == '_';

        private static IEnumerable<string> Split(string text)
        {
            int start = 0;
            while (start < text.Length)
            {
                int end = text.IndexOfAny([';', '\r', '\n'], start);
                if (end < 0) end = text.Length;
                int quote = text.IndexOf('=', start, end - start) + 1;
                if (quote > 0)
                {
                    while (quote < end && text[quote] is ' ' or '\t') quote++;
                    if (quote < end && text[quote] == '"') end = EndOfQuoted(text, quote, end);
                }

                yield return text[start..end];
                start = end + 1;
            }
        }

        /// <returns>The end of the field, or the given one if the quotation marks do not enclose the whole value.</returns>
        private static int EndOfQuoted(string text, int quote, int end)
        {
            for (int i = text.IndexOf('"', quote + 1); i >= 0; i = text.IndexOf('"', i + 2))
            {
                if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    if (i + 2 >= text.Length) break;
                    continue;
                }

                int after = i + 1;
                while (after < text.Length && text[after] is ' ' or '\t') after++;
                return after == text.Length || text[after] is ';' or '\r' or '\n' ? after : end;
            }

            return end;
        }

        private static string Unquote(string value) =>
            value.Length >= 2 && value[0] == '"' && value[^1] == '"' && value[1..^1].Replace("\"\"", "").IndexOf('"') < 0
                ? value[1..^1].Replace("\"\"", "\"")
                : value;
    }
}
