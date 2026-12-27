using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Credential.Personal;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tools;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Controls;
using HuherkoRemote.UI.Controls.ConnectionInfoPropertyGrid;
using HuherkoRemote.UI.Forms;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Credential.Personal;

[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class PersonalLoginInterfaceTests
{
    private PersonalLoginsSandbox _user;
    private RootNodeInfo _root;
    private ConnectionInfo _connection;

    [SetUp]
    public void SetUp()
    {
        Runtime.MessageCollector.ClearMessages();
        _user = new PersonalLoginsSandbox();
        _root = PersonalLoginsSandbox.Root();
        _connection = PersonalLoginsSandbox.Connection("server");
        _root.AddChild(_connection);
    }

    [TearDown]
    public void TearDown()
    {
        _user.Dispose();
        Runtime.MessageCollector.ClearMessages();
    }

    [Test]
    public void TheConfigWindowSaysWhereTheLoginIsInsteadOfTakingIt()
    {
        PropertyDescriptor username = TypeDescriptor.GetProperties(_connection)[nameof(ConnectionInfo.Username)];
        PropertyDescriptor password = TypeDescriptor.GetProperties(_connection)[nameof(ConnectionInfo.Password)];

        foreach (PropertyDescriptor locked in new[] { username, password })
        {
            Assert.That(locked.IsReadOnly, Is.True);
            Assert.That(locked.GetValue(_connection), Is.EqualTo(Language.PersonalLoginLocked));
            Assert.That(locked.Description, Is.EqualTo(Language.PersonalLoginLockedDescription));
            // It would show dots instead of the text.
            Assert.That(locked.Attributes[typeof(PasswordPropertyTextAttribute)], Is.EqualTo(PasswordPropertyTextAttribute.Default));
        }

        Assert.That(password.DisplayName, Is.EqualTo(Language.Password));
        Assert.That(TypeDescriptor.GetProperties(_connection)[nameof(ConnectionInfo.Hostname)]!.IsReadOnly, Is.False);
        Assert.That(TypeDescriptor.GetProperties(_root)[nameof(RootNodeInfo.Password)]!.IsReadOnly, Is.False);

        _root.PersonalLoginsDatabaseId = null;
        Assert.That(TypeDescriptor.GetProperties(_connection)[nameof(ConnectionInfo.Password)]!.IsReadOnly, Is.False);
    }

    [Test]
    public void TheGridOfTheConfigWindowShowsTheLockedProperties()
    {
        using Form form = new() { ShowInTaskbar = false };
        using ConnectionInfoPropertyGrid grid = new() { Dock = DockStyle.Fill };
        form.Controls.Add(grid);
        form.Show();

        grid.SelectedConnectionInfo = _connection;

        Assert.That(Runtime.MessageCollector.Messages.Select(message => message.Text), Is.Empty);
        Assert.That(Items(grid).Where(item => item.PropertyDescriptor is LockedPropertyDescriptor).Select(item => item.Label),
                    Is.EquivalentTo(new[] { Language.Username, Language.Password }));
    }

    [Test]
    public void TheWindowReturnsWhatWasTyped()
    {
        using FrmLogin form = new(new LoginQuestion("title", "A&B", new PersonalLogin("shared", "DOMAIN", ""), true, "help"));
        form.Show();
        Assert.That((form.txtUsername.Text, form.txtDomain.Text, form.txtPassword.Text, form.chkRemember.Checked), Is.EqualTo(("shared", "DOMAIN", "", false)));
        Assert.That(form.txtPassword.UseSystemPasswordChar, Is.True);

        form.txtUsername.Text = " me ";
        form.txtPassword.Text = " with spaces ";
        form.chkRemember.Checked = true;

        LoginAnswer answer = form.GetAnswer();
        Assert.That((answer.Login.Username, answer.Login.Password, answer.Remember), Is.EqualTo(("me", " with spaces ", true)));
        form.Close();
    }

    [Test]
    public void TheMenuOffersTheLoginOnlyWhereUsersHaveTheirOwn()
    {
        ConnectionInfo selected = _connection;
        // An item outside of a menu is never visible.
        using ContextMenuStrip strip = new();
        PersonalLoginMenu menu = new(() => selected);
        strip.Items.AddRange([menu.Login, menu.Mode]);
        menu.ApplyLanguage();

        menu.Update(_connection);
        ToolStripItem forget = menu.Login.DropDownItems[2];
        Assert.That((menu.Login.Available, menu.Mode.Available, forget.Enabled), Is.EqualTo((true, false, false)));

        _user.Typed = new LoginAnswer(new PersonalLogin("me", "", "secret"), false);
        menu.Login.DropDownItems[0].PerformClick();
        Assert.That(PersonalLogins.WithRememberedLogin(_connection).Password, Is.EqualTo("secret"));
        Assert.That(_user.Questions.Single().CanRemember, Is.False);

        menu.Update(_connection);
        Assert.That(forget.Enabled, Is.True);
        forget.PerformClick();
        Assert.That(PersonalLogins.IsRememberedFor(_connection), Is.False);

        _root.PersonalLoginsDatabaseId = null;
        menu.Update(_connection);
        Assert.That(menu.Login.Available, Is.False);
    }

    // The tool has no file name, so starting it only reports that.
    [Test]
    public void CancelStopsBeforeTheToolAndTheConnectionAreStarted()
    {
        ExternalTool tool = new("tool before connecting");
        Runtime.ExternalToolsService.ExternalTools.Add(tool);
        _connection.PreExtApp = tool.DisplayName;
        try
        {
            new ConnectionInitiator().OpenConnection(_connection);

            Assert.That(() => _user.Questions.Count, Is.EqualTo(1).After(2000, 20));
            Assert.That(Runtime.MessageCollector.Messages.Select(message => message.Text), Is.Empty);
            Assert.That(_connection.OpenConnections.Count, Is.Zero);
        }
        finally
        {
            Runtime.ExternalToolsService.ExternalTools.Remove(tool);
        }
    }

    private static IEnumerable<GridItem> Items(PropertyGrid grid)
    {
        GridItem root = grid.SelectedGridItem;
        while (root.Parent != null) root = root.Parent;
        return Below(root);

        static IEnumerable<GridItem> Below(GridItem item) => item.GridItems.Cast<GridItem>().SelectMany(child => Below(child).Prepend(child));
    }
}
