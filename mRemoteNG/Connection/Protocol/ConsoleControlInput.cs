using System.Runtime.Versioning;
using System.Windows.Forms;

namespace mRemoteNG.Connection.Protocol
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
