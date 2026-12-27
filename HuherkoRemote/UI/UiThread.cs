using System;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Messages;

namespace HuherkoRemote.UI
{
    /// <summary>
    /// The thread that made this object, for work that another thread has for its windows. Control.InvokeRequired and
    /// Control.Invoke need the window of the control. When the UI thread is closing that window at the same time, they
    /// find none, or make a new one that belongs to the wrong thread, or fail with "Error creating window handle".
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class UiThread
    {
        private readonly int _threadId = Environment.CurrentManagedThreadId;

        // Uses a window that lives as long as the messages of the thread are handled
        private readonly WindowsFormsSynchronizationContext _context = new();

        public bool IsCurrent => Environment.CurrentManagedThreadId == _threadId;

        /// <summary>Lets the UI thread do the work with its next messages, and does not wait for it.</summary>
        public void Post(Action work)
        {
            try
            {
                _context.Post(_ => work(), null);
            }
            catch (InvalidOperationException ex)
            {
                // The thread has ended, and its windows with it.
                Runtime.MessageCollector?.AddMessage(MessageClass.DebugMsg, "The UI thread has ended: " + ex.Message, true);
            }
        }
    }
}
