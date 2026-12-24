using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using NUnit.Framework;

namespace HuherkoRemote.Tests.TestHelpers
{
    /// <summary>
    /// Records the exceptions WinForms reports through <see cref="Application.ThreadException"/> on the
    /// thread that created the guard. Without a handler WinForms shows its "Unhandled exception" dialog,
    /// which blocks the test host until somebody clicks it and then lets the test pass.
    /// </summary>
    public sealed class UiThreadExceptionGuard : IDisposable
    {
        [ThreadStatic]
        private static UiThreadExceptionGuard _current;

        private readonly object _sync = new();
        private readonly List<Exception> _exceptions = new();
        private readonly List<string> _reports = new();
        private readonly List<Control> _watchedControls = new();
        private readonly int _threadId = Environment.CurrentManagedThreadId;
        private readonly Action<string> _onException;
        private readonly ThreadExceptionEventHandler _handler;
        private readonly UiThreadExceptionGuard _outer;
        private bool _disposed;

        /// <param name="onException">Receives the report of each exception as soon as it arrives.</param>
        public UiThreadExceptionGuard(Action<string> onException = null)
        {
            _onException = onException;
            _handler = OnThreadException;
            _outer = _current;
            // Adding a handler replaces the one already attached to this thread.
            Application.ThreadException += _handler;
            _current = this;
        }

        /// <summary>The innermost guard of the calling thread, or null.</summary>
        public static UiThreadExceptionGuard Current => _current;

        /// <returns>A snapshot of the exceptions recorded so far.</returns>
        public IReadOnlyList<Exception> GetExceptions()
        {
            lock (_sync)
                return new List<Exception>(_exceptions);
        }

        /// <summary>Adds the state of a control to the report of any exception that follows.</summary>
        public void Watch(Control control)
        {
            ArgumentNullException.ThrowIfNull(control);
            lock (_sync)
                _watchedControls.Add(control);
        }

        /// <returns>A description of the recorded exceptions, or null when there are none.</returns>
        public string GetReport()
        {
            lock (_sync)
            {
                if (_exceptions.Count == 0)
                    return null;

                return $"{_exceptions.Count} unhandled exception(s) on the UI thread (Application.ThreadException):"
                       + Environment.NewLine + string.Join(Environment.NewLine, _reports);
            }
        }

        public void ThrowIfAny()
        {
            string report = GetReport();
            if (report != null)
                throw new AssertionException(report);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            if (Environment.CurrentManagedThreadId != _threadId)
                throw new InvalidOperationException("The guard must be disposed on the thread that created it.");

            _disposed = true;
            // Restores the outer handler, or removes the handler altogether.
            Application.ThreadException += _outer?._handler;
            _current = _outer;
        }

        // Called from a window procedure, so nothing may escape from here.
        private void OnThreadException(object sender, ThreadExceptionEventArgs e)
        {
            Control[] watched;
            lock (_sync)
            {
                _exceptions.Add(e.Exception);
                watched = _watchedControls.ToArray();
            }

            StringBuilder report = new();
            try
            {
                report.AppendLine(e.Exception.ToString());
                report.AppendLine("Call stack when the exception was handled:");
                report.AppendLine(new StackTrace(true).ToString());
                foreach (Control control in watched.Union(Application.OpenForms.Cast<Form>()))
                    report.AppendLine(ControlDiagnostics.Describe(control));
            }
            catch (Exception diagnosticsFailure)
            {
                report.AppendLine($"Diagnostics are incomplete: {diagnosticsFailure}");
            }

            string text = report.ToString();
            lock (_sync)
                _reports.Add(text);

            try
            {
                _onException?.Invoke(text);
            }
            catch (Exception callbackFailure)
            {
                lock (_sync)
                    _reports.Add($"The exception callback failed: {callbackFailure}");
            }
        }
    }
}
