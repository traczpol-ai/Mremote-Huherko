using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Security;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Dialogs;
using HuherkoRemote.UI.Forms;
using Microsoft.Win32;

namespace HuherkoRemote.Security.MasterPassword
{
    /// <summary>
    /// Hides the windows of the program when the computer is locked, and shows them again after the master password or Windows
    /// Hello. The open sessions go on: nothing is closed or disconnected. It keeps others from using the program, but the
    /// connections stay in its memory.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class SessionLock(ISessionLockWindows windows, Func<bool> isEnabled, Func<SessionLock.Key> currentKey)
    {
        private static SessionLock _started;

        private static bool _isComputerLocked;

        private Key _key;
        private bool _isAsking;

        /// <param name="UnlockWithHello">Gives the master password, or null if it has to be typed.</param>
        internal sealed record Key(string Name, Func<SecureString, bool> IsCorrect, Func<SecureString> UnlockWithHello);

        public bool IsLocked => _key != null;

        /// <summary>Whether nobody can answer a question now. The computer counts also if the program does not lock with it.</summary>
        public static bool IsUserAway => _isComputerLocked || _started?.IsLocked == true;

        /// <summary>For the application, from the thread of its windows.</summary>
        public static void Start()
        {
            if (_started != null) return;
            _started = new SessionLock(new SessionLockWindows(), () => OptionsSecurityPage.Default.LockWithComputer, CurrentKey);
            SystemEvents.SessionSwitch += OnSessionSwitch;
            Application.ApplicationExit += (_, _) => SystemEvents.SessionSwitch -= OnSessionSwitch;
        }

        /// <summary>The computer was locked.</summary>
        public void Lock()
        {
            if (IsLocked || !isEnabled()) return;
            // Without a password there is nothing that could unlock it.
            if (currentKey() is not { } key) return;
            _key = key;
            windows.Hide();
        }

        /// <summary>The user is back at the computer.</summary>
        public void Unlock()
        {
            // The computer can be locked again while the window is open.
            if (!IsLocked || _isAsking) return;
            _isAsking = true;
            try
            {
                SecureString password = _key.UnlockWithHello();
                while (password == null || !_key.IsCorrect(password))
                {
                    password = windows.AskPassword(_key.Name);
                    if (password == null && windows.AskToClose())
                    {
                        // Closing asks about open connections, and can be cancelled there.
                        if (windows.CloseApplication()) return;
                    }
                }

                _key = null;
                windows.Show();
            }
            finally
            {
                _isAsking = false;
            }
        }

        private static void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            switch (e.Reason)
            {
                case SessionSwitchReason.SessionLock:
                    _isComputerLocked = true;
                    _started.Lock();
                    break;
                case SessionSwitchReason.SessionUnlock:
                    _isComputerLocked = false;
                    // After Windows has finished with the event, because the window stays open for as long as the user needs.
                    FrmMain.Default.BeginInvoke(_started.Unlock);
                    break;
            }
        }

        private static Key CurrentKey()
        {
            ConnectionsService service = Runtime.ConnectionsService;
            if (service.ProfileDataProvider != null)
            {
                if (Runtime.UserProfileStore is not { } store || Runtime.UserProfileSession is not { } session) return null;
                return new Key(session.User.UserName, password => store.Authenticate(session.User.UserName, password) != null, () => null);
            }

            if (service.ConnectionTreeModel == null || service.MasterPassword is not { } gate) return null;
            RootNodeInfo root = MasterPasswordGate.RootOf(service.ConnectionTreeModel);
            if (!MasterPasswordGate.HasPassword(root)) return null;

            ConnectionListIdentity list = service.CurrentList;
            return new Key(list.Name, password => password.ConvertToUnsecureString() == root.PasswordString,
                () => OptionsSecurityPage.Default.UseWindowsHello && gate.Hello.Has(list) && gate.Hello.IsAvailable ? gate.Hello.Unlock(list) : null);
        }
    }

    /// <summary>Replaced by tests.</summary>
    internal interface ISessionLockWindows
    {
        void Hide();
        void Show();

        /// <returns>Null if the user cancelled.</returns>
        SecureString AskPassword(string name);

        /// <summary>After the password was cancelled.</summary>
        bool AskToClose();

        /// <returns>False if the program goes on.</returns>
        bool CloseApplication();
    }

    [SupportedOSPlatform("windows")]
    internal sealed class SessionLockWindows : ISessionLockWindows
    {
        private readonly List<Form> _hidden = [];
        private readonly List<(Form Form, double Opacity)> _transparent = [];

        public void Hide()
        {
            FrmMain.Default.StaysHidden = true;
            foreach (Form form in Application.OpenForms.Cast<Form>().Where(form => form.Visible && !form.InvokeRequired).ToArray())
            {
                // Hiding a dialog would close it, with an answer that nobody gave.
                if (form.Modal)
                {
                    _transparent.Add((form, form.Opacity));
                    form.Opacity = 0;
                }
                else
                {
                    _hidden.Add(form);
                    form.Visible = false;
                }
            }
        }

        public void Show()
        {
            FrmMain.Default.StaysHidden = false;
            // The main window first, because others belong to it.
            foreach (Form form in _hidden.OrderByDescending(form => form is FrmMain).Where(form => !form.IsDisposed)) form.Visible = true;
            foreach ((Form form, double opacity) in _transparent)
                if (!form.IsDisposed) form.Opacity = opacity;
            _hidden.Clear();
            _transparent.Clear();
            if (FrmMain.Default.Visible) FrmMain.Default.Activate();
        }

        public SecureString AskPassword(string name)
        {
            // There is no other window through which it could be found again.
            using FrmPassword form = new(name, false) { ShowInTaskbar = true };
            return form.GetKey().FirstOrDefault();
        }

        public bool AskToClose() => new TaskPrompt(Language.SessionLockedInstruction)
        {
            Content = Language.SessionLockedContent,
            Commands = [Language.SessionLockedEnterPassword, string.Format(Language.CommandExitProgram, Application.ProductName)],
            Icon = MessageBoxIcon.Warning
        }.Show().Command == 1;

        public bool CloseApplication()
        {
            FrmMain main = FrmMain.Default;
            // Otherwise the option to close to the notification area would keep it running.
            main.WindowState = FormWindowState.Minimized;
            Shutdown.Quit();
            return main.IsDisposed || main.IsClosing;
        }
    }
}
