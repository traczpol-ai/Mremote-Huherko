using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.Versioning;
using HuherkoRemote.App;

namespace HuherkoRemote.Connection.Protocol
{
    /// <summary>
    /// A protocol which shows a local process, such as a shell or ssh, in a ConsoleControl.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public abstract class ConsoleProtocolBase : ProtocolBase
    {
        protected ConsoleControl.ConsoleControl ConsoleView { get; private set; }

        protected abstract Color BackgroundColor { get; }

        /// <summary>
        /// Whether closing the connection also ends the processes which its process has started.
        /// </summary>
        protected virtual bool StopsChildProcesses => false;

        public override bool Initialize()
        {
            try
            {
                ConsoleControl.ConsoleControl console = new()
                {
                    BackColor = BackgroundColor,
                    ForeColor = Color.White,
                    IsInputEnabled = true
                };
                console.PrepareInput();
                console.AddRightClickCopyAndPaste();
                // The control goes away with its tab, however that is closed. By then it has no window, so the
                // library does not call into it when it learns that the process has ended.
                console.Disposed += (_, _) => StopProcess(console, StopsChildProcesses);

                ConsoleView = console;
                // The base class adds the control to the panel of the connection.
                Control = console;
                return base.Initialize();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionStackTrace("Couldn't create the console of the connection", ex);
                return false;
            }
        }

        protected void StartConsoleProcess(string fileName, string arguments) =>
            StartConsoleProcess(new ProcessStartInfo(fileName, arguments));

        protected void StartConsoleProcess(ProcessStartInfo startInfo)
        {
            // The control drops output which arrives before it has a window.
            _ = ConsoleView.Handle;
            ConsoleView.StartProcess(startInfo);
        }

        public override void Focus()
        {
            try
            {
                ConsoleView?.InternalRichTextBox.Focus();
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector?.AddExceptionStackTrace("Couldn't focus the console of the connection", ex);
            }
        }

        private static void StopProcess(ConsoleControl.ConsoleControl console, bool withChildProcesses)
        {
            try
            {
                if (console.ProcessInterface.Process is { } process && console.IsProcessRunning)
                    process.Kill(withChildProcesses);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or AggregateException)
            {
                Runtime.MessageCollector?.AddExceptionStackTrace("Couldn't stop the process of the console", ex);
            }
        }
    }
}
