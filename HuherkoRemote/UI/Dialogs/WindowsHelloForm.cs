// Copyright (C) 2026 Huherko Remote contributors
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Drawing;
using System.Runtime.ExceptionServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.App.Info;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Themes;
using HuherkoRemote.UI.Controls;

namespace HuherkoRemote.UI.Dialogs
{
    /// <summary>Is shown while Windows checks the user, and lets the user choose the master password instead.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class WindowsHelloForm : Form
    {
        private WindowsHelloForm()
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Font = new Font("Segoe UI", 9F);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Text = GeneralAppInfo.DisplayName;

            FlowLayoutPanel layout = new()
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, Padding = new Padding(12), WrapContents = false
            };
            layout.Controls.Add(new Label { AutoSize = true, Margin = new Padding(3, 3, 3, 12), MaximumSize = new Size(360, 0), Text = Language.WindowsHelloWaiting });
            HuherkoButton usePassword = new() { Name = "btnUsePassword", Size = new Size(360, 30), Text = Language.WindowsHelloUsePassword };
            usePassword.Click += (_, _) => Close();
            layout.Controls.Add(usePassword);
            Controls.Add(layout);

            ThemeManager themeManager = ThemeManager.getInstance();
            if (!themeManager.ActiveAndExtended) return;
            BackColor = themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Background");
            ForeColor = themeManager.ActiveTheme.ExtendedPalette.getColor("Dialog_Foreground");
        }

        /// <returns>The result, or null if the window was closed before there was one.</returns>
        public static T Run<T>(Func<CancellationToken, Task<T>> operation) where T : class
        {
            T result = null;
            Exception error = null;
            using CancellationTokenSource cancellation = new();
            using WindowsHelloForm form = new();
            form.Shown += async (_, _) =>
            {
                try
                {
                    result = await operation(cancellation.Token);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    error = ex;
                }

                if (!form.IsDisposed) form.Close();
            };
            form.FormClosing += (_, _) => cancellation.Cancel();
            form.ShowDialog();

            if (error != null) ExceptionDispatchInfo.Throw(error);
            return result;
        }
    }
}
