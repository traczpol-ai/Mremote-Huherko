// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using HuherkoRemote.App;
using HuherkoRemote.Messages;
using HuherkoRemote.Resources.Language;
using Timer = System.Windows.Forms.Timer;

namespace HuherkoRemote.Connection.Protocol.WinBox
{
    /// <summary>A MikroTik router in WinBox, whose window is shown in the tab.</summary>
    [SupportedOSPlatform("windows")]
    public sealed class ProtocolWinBox : ProtocolBase
    {
        private const int MillisecondsBetweenChecks = 250;
        private const int MillisecondsToClose = 3000;

        // WinBox 3 opens another window after the login, so the one in the tab has to be found again.
        private readonly Timer _windowFinder = new() { Interval = MillisecondsBetweenChecks };
        private Process _process;
        private IntPtr _window;

        public ProtocolWinBox() => _windowFinder.Tick += (_, _) => FindWindow();

        public override bool Connect()
        {
            try
            {
                if (WinBoxProgram.FindProgram() is not { } program)
                {
                    Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.WinBoxNotChosen);
                    return false;
                }

                ConnectionInfo info = InterfaceControl.Info;
                if (WinBoxProgram.Address(info.Hostname, info.Port) is not { } address)
                {
                    Runtime.MessageCollector.AddMessage(MessageClass.ErrorMsg, Language.WinBoxInvalidAddress);
                    return false;
                }

                string password = Force.HasFlag(ConnectionInfo.Force.NoCredentials) ? "" : info.Password;
                if (!string.IsNullOrEmpty(password) && !WinBoxProgram.HasLogin(info.Username, password))
                    Runtime.MessageCollector.AddMessage(MessageClass.WarningMsg, Language.WinBoxLoginNotPassed);
                else if (!string.IsNullOrEmpty(password) && !WinBoxProgram.AllowPassword())
                    password = "";

                Start(program, address, info.Username, password);
                _windowFinder.Start();
                base.Connect();
                return true;
            }
            catch (Exception ex)
            {
                Runtime.MessageCollector.AddExceptionMessage(Language.ConnectionFailed, ex);
                return false;
            }
        }

        internal void Start(string program, string address, string username, string password)
        {
            ProcessStartInfo startInfo = new(program) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(program) };
            foreach (string argument in WinBoxProgram.Arguments(address, username, password)) startInfo.ArgumentList.Add(argument);

            _process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            _process.Exited += OnExited;
            _process.Start();
        }

        public override void Focus()
        {
            if (_window != IntPtr.Zero) NativeMethods.SetForegroundWindow(_window);
        }

        protected override void Resize(object sender, EventArgs e)
        {
            if (_window == IntPtr.Zero || InterfaceControl.Size == Size.Empty) return;
            // Inside of the frame that a connection can have.
            Rectangle area = InterfaceControl.ClientRectangle;
            NativeMethods.MoveWindow(_window, area.X, area.Y, area.Width, area.Height, true);
        }

        public override void Close()
        {
            _windowFinder.Dispose();
            if (_process is { } process)
            {
                _process = null;
                process.Exited -= OnExited;
                try
                {
                    End(process);
                }
                catch (Exception ex)
                {
                    Runtime.MessageCollector.AddExceptionMessage(Language.IntAppKillFailed, ex);
                }
            }

            base.Close();
        }

        private void FindWindow()
        {
            try
            {
                if (_process == null || InterfaceControl.IsDisposed || (_window != IntPtr.Zero && NativeMethods.IsWindow(_window) && NativeMethods.IsWindowVisible(_window)))
                    return;

                _window = IntPtr.Zero;
                _process.Refresh();
                if (_process.HasExited) return;
                IntPtr window = _process.MainWindowHandle;
                if (window == IntPtr.Zero) return;

                int style = NativeMethods.GetWindowLong(window, NativeMethods.GWL_STYLE);
                _ = NativeMethods.SetWindowLong(window, NativeMethods.GWL_STYLE, style & ~(NativeMethods.WS_CAPTION | NativeMethods.WS_THICKFRAME));
                NativeMethods.SetParent(window, InterfaceControl.Handle);
                _window = window;
                Resize(this, EventArgs.Empty);
            }
            catch (InvalidOperationException)
            {
                // It has just ended, which closes the tab.
            }
        }

        private void End(Process process)
        {
            IntPtr window = _window;
            _window = IntPtr.Zero;
            if (process.HasExited)
            {
                process.Dispose();
                return;
            }

            if (window == IntPtr.Zero)
            {
                process.Kill();
                process.Dispose();
                return;
            }

            // Out of the tab, which is about to be destroyed. WinBox saves its workspace when it is closed.
            _ = NativeMethods.ShowWindow(window, (int)NativeMethods.SW_HIDE);
            NativeMethods.SetParent(window, IntPtr.Zero);
            NativeMethods.PostMessage(window, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

            // Not a background thread: the program must not end and leave a WinBox without a window.
            new Thread(() =>
            {
                try
                {
                    if (!process.WaitForExit(MillisecondsToClose)) process.Kill();
                    process.Dispose();
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    Runtime.MessageCollector.AddExceptionMessage(Language.IntAppKillFailed, ex);
                }
            }) { IsBackground = false, Name = "Close WinBox" }.Start();
        }

        private void OnExited(object sender, EventArgs e) => Event_Closed(this);
    }
}
