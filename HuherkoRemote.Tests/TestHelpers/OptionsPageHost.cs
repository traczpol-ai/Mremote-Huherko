using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Versioning;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection.Protocol;
using HuherkoRemote.Properties;
using HuherkoRemote.UI.Forms;
using HuherkoRemote.UI.Forms.OptionsPages;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>
/// Opens and saves the pages of the options the way <see cref="FrmOptions"/> does, and undoes what saving
/// them changes in the program.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class OptionsPageHost : IDisposable
{
    private readonly SettingsSnapshot _settings = new();
    private readonly string _puttyPath = PuttyBase.PuttyPath;
    private readonly bool _hadTrayIcon = Runtime.NotificationAreaIcon != null;

    public static OptionsPage Open(Type pageType)
    {
        OptionsPage page = (OptionsPage)Activator.CreateInstance(pageType);
        page.ApplyLanguage();
        page.LoadRegistrySettings();
        page.LoadSettings();
        return page;
    }

    public static void Save(OptionsPage page)
    {
        // The pages reach for the main window, which another test may have made on a thread that is gone.
        FrmMain main = FrmMain.Default;
        if (!main.IsHandleCreated)
            _ = main.Handle;
        if (page is AppearancePage appearance)
        {
            typeof(FrmMain).GetField("_showFullPathInTitle", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(main, appearance.chkShowFullConnectionsFilePathInTitle.Checked);
        }

        page.SaveSettings();
    }

    public static Control Find(OptionsPage page, string name)
    {
        Control[] found = page.Controls.Find(name, true);
        return found.Length == 1 ? found[0] : throw new ArgumentException($"{page.GetType().Name} has {found.Length} controls named {name}.");
    }

    /// <summary>What the user sees in a control.</summary>
    public static object ValueOf(Control control) => control switch
    {
        CheckBox checkBox => checkBox.Checked,
        RadioButton radioButton => radioButton.Checked,
        NumericUpDown number => (int)number.Value,
        _ => control.Text
    };

    /// <summary>The controls of a page that hold a value.</summary>
    public static IEnumerable<Control> Inputs(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            if (control is CheckBox or RadioButton or NumericUpDown or ComboBox or TextBox)
                yield return control;
            else
                foreach (Control input in Inputs(control))
                    yield return input;
        }
    }

    public void Dispose()
    {
        _settings.Dispose();

        // These two pages write their settings to the file themselves.
        OptionsBackupPage.Default.Save();
        OptionsDBsPage.Default.Save();

        PuttyBase.PuttyPath = _puttyPath;
        Logger.Instance.SetLogPath(OptionsNotificationsPage.Default.LogToApplicationDirectory
            ? Logger.DefaultLogPath
            : OptionsNotificationsPage.Default.LogFilePath);
        if (FrmMain.IsCreated)
            FrmMain.Default.tmrAutoSave.Enabled = false;
        if (!_hadTrayIcon && Runtime.NotificationAreaIcon != null)
        {
            Runtime.NotificationAreaIcon.Dispose();
            Runtime.NotificationAreaIcon = null;
        }
    }
}
