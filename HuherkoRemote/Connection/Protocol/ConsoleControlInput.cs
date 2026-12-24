using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.App;

namespace HuherkoRemote.Connection.Protocol
{
    [SupportedOSPlatform("windows")]
    internal static class ConsoleControlInput
    {
        /// <summary>
        /// Makes Enter safe in a console which has not shown any output yet. Call it once, before the process
        /// is started.
        /// ConsoleControl 1.3.0 sends the text between "input start" and the caret when Enter is pressed. The
        /// input start is -1 until something is written to the console, so Enter threw an
        /// ArgumentOutOfRangeException. It moves only with output: a command which prints nothing would be
        /// sent again together with the next one.
        /// </summary>
        internal static void PrepareInput(this ConsoleControl.ConsoleControl console)
        {
            console.ClearOutput(); // sets the input start to 0

            RichTextBox textBox = console.InternalRichTextBox;
            textBox.KeyDown += (_, e) =>
            {
                // The handler of the library runs first. It suppresses Enter where it sends nothing.
                if (e.KeyCode != Keys.Return || e.SuppressKeyPress || textBox.ReadOnly) return;

                // Write the line break here instead of the text box, so that the input start moves behind it.
                e.SuppressKeyPress = true;
                console.WriteOutput("\n", console.ForeColor);
            };
        }

        /// <summary>
        /// Pastes the text of the clipboard with the right mouse button. A right click on selected text copies
        /// it instead, as in the Windows console. The parameters replace the clipboard in tests.
        /// </summary>
        internal static void AddRightClickCopyAndPaste(this ConsoleControl.ConsoleControl console,
                                                       Func<string> readClipboard = null,
                                                       Action<string> writeClipboard = null)
        {
            readClipboard ??= Clipboard.GetText;
            writeClipboard ??= Clipboard.SetText;
            RichTextBox textBox = console.InternalRichTextBox;

            textBox.MouseUp += (_, e) =>
            {
                if (e.Button != MouseButtons.Right) return;

                if (textBox.SelectionLength == 0)
                {
                    Paste(console, readClipboard);
                    return;
                }

                string selected = textBox.SelectedText.ReplaceLineEndings();
                UseClipboard(() => writeClipboard(selected));
                textBox.Select(textBox.TextLength, 0);
            };
        }

        private static void Paste(ConsoleControl.ConsoleControl console, Func<string> readClipboard)
        {
            RichTextBox textBox = console.InternalRichTextBox;
            if (textBox.ReadOnly) return;

            string text = null;
            UseClipboard(() => text = readClipboard());
            // Without line breaks at the end, so that a pasted command waits on its line for Enter.
            text = text?.TrimEnd('\r', '\n');
            if (string.IsNullOrEmpty(text)) return;

            // The input is at the end, wherever the caret is. Plain text gets the color of the console.
            textBox.Select(textBox.TextLength, 0);
            textBox.SelectionColor = console.ForeColor;
            textBox.SelectedText = text;
            textBox.ScrollToCaret();
        }

        private static void UseClipboard(Action action)
        {
            try
            {
                action();
            }
            catch (ExternalException ex) // for example while another program holds the clipboard
            {
                Runtime.MessageCollector?.AddExceptionStackTrace("Couldn't use the clipboard", ex);
            }
        }

        /// <summary>
        /// Ends each line sent to the process with a line feed only. Call it after the process has started.
        /// ConsoleControl sends lines with StreamWriter.WriteLine, which on Windows ends them with CR LF. A
        /// Linux shell keeps the CR as a part of the command: "$'whoami\r': command not found".
        /// </summary>
        internal static void UseUnixLineEndings(this ConsoleControl.ConsoleControl console)
        {
            // The library writes to this same writer. There is none if the process did not start or has ended.
            if (console.ProcessInterface.Process is { } process && console.IsProcessRunning)
                process.StandardInput.NewLine = "\n";
        }
    }
}
