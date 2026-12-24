// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Runtime.Versioning;
using System.Text;

namespace HuherkoRemote.UI.Controls.ModelList
{
    /// <summary>Writes rows in the formats that other programs paste.</summary>
    [SupportedOSPlatform("windows")]
    internal static class ModelListExport
    {
        internal static string CellText(ModelListColumn column, object rowObject) =>
            column.GetValue(rowObject)?.ToString() ?? "";

        internal static string ToText(IEnumerable<string[]> rows) =>
            string.Concat(rows.Select(row => string.Join('\t', row) + "\r\n"));

        internal static string ToCsv(IEnumerable<string[]> rows) =>
            string.Concat(rows.Select(row => string.Join(',', row.Select(cell => $"\"{cell.Replace("\"", "\"\"")}\"")) + "\r\n"));

        /// <summary>
        /// The clipboard format "HTML Format": a header with the positions of the document and of the
        /// fragment, counted in bytes of UTF-8, and then the document.
        /// </summary>
        internal static string ToClipboardHtml(IEnumerable<string[]> rows)
        {
            const string before = "<html><body><!--StartFragment-->";
            const string after = "<!--EndFragment--></body></html>";
            string table = "<table>" + string.Concat(rows.Select(row =>
                "<tr>" + string.Concat(row.Select(cell => $"<td>{WebUtility.HtmlEncode(cell)}</td>")) + "</tr>")) + "</table>";

            int start = Header(0, 0, 0, 0).Length;
            int fragment = start + before.Length;
            int fragmentEnd = fragment + Encoding.UTF8.GetByteCount(table);
            return Header(start, fragmentEnd + after.Length, fragment, fragmentEnd) + before + table + after;
        }

        private static string Header(int start, int end, int fragment, int fragmentEnd) =>
            $"Version:0.9\r\nStartHTML:{start:D10}\r\nEndHTML:{end:D10}\r\nStartFragment:{fragment:D10}\r\nEndFragment:{fragmentEnd:D10}\r\n";
    }
}
