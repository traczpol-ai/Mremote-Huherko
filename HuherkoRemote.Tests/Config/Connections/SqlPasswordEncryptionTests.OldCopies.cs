using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using HuherkoRemote.App;
using HuherkoRemote.Config.DatabaseConnectors;
using HuherkoRemote.Config.Serializers.ConnectionSerializers.Sql;
using HuherkoRemote.Config.Serializers.Versioning;
using HuherkoRemote.Connection;
using HuherkoRemote.Properties;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tests.TestHelpers;
using HuherkoRemote.Tree;
using HuherkoRemote.UI.Dialogs;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

/// <summary>The copies that the stronger encryption and the logins of every user leave in the database</summary>
public abstract partial class SqlPasswordEncryptionTests
{
    private static readonly string[] OtherTables =
        ["tblCons_backup_mine", "tblCons_backup_99999999999999", "tblRoot_shared_20261227101500000", "xtblCons_shared_20261227101500000", "tblCons_shared_20261227101500000x", "tblCons_shared_20261227101500"];

    [Test]
    public void OnlyTheChosenOldCopyIsDeleted()
    {
        using PersonalLoginsSandbox user = new();
        DateTime before = DateTime.UtcNow.AddSeconds(-2);
        MakeBothCopies();
        foreach (string table in OtherTables) Execute($"CREATE TABLE {table} (n int)");

        IReadOnlyList<SqlOldCopy> copies = FindOldCopies();

        Assert.That(copies.Select(copy => (copy.Kind, copy.Tables.Count)), Is.EqualTo(new[] { (SqlOldCopyKind.EarlierEncryption, 2), (SqlOldCopyKind.SharedPasswords, 1) }));
        Assert.That(copies.Select(copy => copy.Created), Has.All.InRange(before, DateTime.UtcNow.AddSeconds(2)));
        using (IDatabaseConnector connector = Connect())
        {
            Assert.That(copies.All(copy => SqlOldCopies.IsReplaced(connector, copy) && SqlOldCopies.CanDelete(connector, copy)), Is.True);
            foreach (string table in OtherTables.Append("tblCons").Append("tblRoot"))
                Assert.Throws<ArgumentException>(() => SqlOldCopies.Delete(connector, copies[0] with { Tables = [.. copies[0].Tables, table] }), table);
            Assert.That(SqlOldCopies.Find(connector), Has.Count.EqualTo(2));

            SqlOldCopies.Delete(connector, copies[0]);
            SqlOldCopies.Delete(connector, copies[0]);
        }

        Assert.That(FindOldCopies().Select(copy => copy.Id), Is.EqualTo(new[] { copies[1].Id }));
        foreach (string table in OtherTables) Assert.That(Scalar($"SELECT COUNT(*) FROM {table}"), Is.EqualTo(0));
        Assert.That(Load().Single().Name, Is.EqualTo("a"));
    }

    [Test]
    public void TheReminderComesAfterTwoWeeksAndRespectsTheAnswer()
    {
        MakeEarlierList(null, Connection("a"));
        Upgrade(null);
        SqlOldCopy copy = FindOldCopies().Single();

        AsOpenList(() =>
        {
            Assert.That(Due(13), Is.Null);
            Assert.That(Due(15)?.Id, Is.EqualTo(copy.Id));

            List<TaskPrompt> prompts = Answering(() => SqlOldCopiesPrompt.Remind(Database, copy, copy.Created.AddDays(15), null), 0);
            Assert.That(prompts.Single().Content, Does.Contain(copy.Tables[0]).And.Contain(copy.Tables[1]).And.Contain(copy.Created.ToLocalTime().ToString("g")));
            Assert.That((Due(15), Due(21), Due(23)?.Id), Is.EqualTo(((SqlOldCopy)null, (SqlOldCopy)null, copy.Id)));

            // Closing the window is no answer, so it comes back as well.
            Answering(() => SqlOldCopiesPrompt.Remind(Database, copy, copy.Created.AddDays(23), null), -1);
            Assert.That((Due(23), Due(31)?.Id), Is.EqualTo(((SqlOldCopy)null, copy.Id)));

            Answering(() => SqlOldCopiesPrompt.Remind(Database, copy, copy.Created.AddDays(31), null), 2);
            Assert.That(Due(3000), Is.Null);
        });

        Assert.That(Copies(), Has.Count.EqualTo(2), "Nothing is deleted without being asked for");

        SqlOldCopy Due(int days) => SqlOldCopiesPrompt.FindDue(Database, copy.Created.AddDays(days));
    }

    [Test]
    public void AnOldCopyIsOnlyDeletedAfterItWasConfirmed()
    {
        MakeEarlierList(null, Connection("a"));
        Upgrade(null);
        SqlOldCopy copy = FindOldCopies().Single();

        AsOpenList(() =>
        {
            List<TaskPrompt> refused = Answering(() => SqlOldCopiesPrompt.Remind(Database, copy, DateTime.UtcNow, null), 1, DialogResult.No);
            Assert.That(refused, Has.Count.EqualTo(2));
            Assert.That((refused[1].Buttons, refused[1].IsNoDefault), Is.EqualTo((MessageBoxButtons.YesNo, true)));
            Assert.That(FindOldCopies(), Has.Count.EqualTo(1));

            List<TaskPrompt> deleted = Answering(() => SqlOldCopiesPrompt.Manage(null), 1, DialogResult.Yes);
            Assert.That(deleted.Select(prompt => prompt.Instruction), Is.EqualTo(new[] { Language.SqlOldCopiesChoose, Language.SqlOldCopiesConfirm, Language.SqlOldCopiesDeleted }));
            Assert.That(deleted[2].Content, Is.EqualTo(Language.SqlOldCopiesDeletedDetails));
            Assert.That(FindOldCopies(), Is.Empty);
            Assert.That(Answering(() => SqlOldCopiesPrompt.Manage(null)).Single().Instruction, Is.EqualTo(Language.SqlOldCopiesNone));
        });

        Assert.That(Load().Single().Password, Is.EqualTo("password a"));
    }

    [Test]
    public void NobodyIsRemindedOfACopyThatMayStillBeNeeded()
    {
        using PersonalLoginsSandbox user = new();
        MakeBothCopies();
        IReadOnlyList<SqlOldCopy> copies = FindOldCopies();

        AsOpenList(() =>
        {
            using (IDatabaseConnector connector = Connect()) SqlPersonalLogins.TurnOff(connector);
            Assert.That(Replaced(), Is.EqualTo(new[] { true, false }), "The logins are shared again.");

            Execute(Restore(copies[0].Tables[0], copies[0].Tables[1]));
            Assert.That(Replaced(), Is.EqualTo(new[] { false, false }), "The earlier encryption is back.");
            Assert.That(SqlOldCopiesPrompt.FindDue(Database, DateTime.UtcNow.AddDays(100)), Is.Null);
            List<TaskPrompt> prompts = Answering(() => SqlOldCopiesPrompt.Manage(null), 2, DialogResult.No);
            Assert.That(prompts[1].Content, Does.Contain(Language.SqlOldCopiesNotReplaced));

            OptionsDBsPage.Default.SQLReadOnly = true;
            Assert.That(SqlOldCopiesPrompt.CurrentDatabase, Is.Null);
            OptionsDBsPage.Default.SQLReadOnly = false;
        });

        Execute("DELETE FROM tblCons");
        using (IDatabaseConnector connector = Connect()) SqlPersonalLogins.TurnOn(connector, false);
        Assert.That(Replaced(), Is.EqualTo(new[] { false, false }), "The list is empty.");

        bool[] Replaced()
        {
            using IDatabaseConnector connector = Connect();
            return copies.Select(copy => SqlOldCopies.IsReplaced(connector, copy)).ToArray();
        }
    }

    [Test]
    public void OnlyWhoMayDeleteTheCopyIsReminded()
    {
        MakeEarlierList(null, Connection("a"));
        Upgrade(null);
        SqlOldCopy copy = FindOldCopies().Single();
        string user = "huherko_" + Guid.NewGuid().ToString("N")[..12];

        if (ServerType == "mssql")
        {
            Execute($"CREATE USER {user} WITHOUT LOGIN; GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::dbo TO {user}");
            AssertRights(false);
            Execute($"GRANT CONTROL ON dbo.{copy.Tables[0]} TO {user}");
            AssertRights(false);
            Execute($"GRANT ALTER ON SCHEMA::dbo TO {user}");
            AssertRights(true);
            return;
        }

        Execute($"CREATE USER '{user}'@'localhost'");
        try
        {
            Execute($"GRANT SELECT, INSERT, UPDATE, DELETE ON {_database}.* TO '{user}'@'localhost'");
            AssertRights(false);
            Execute($"GRANT DROP ON {_database}.{copy.Tables[0]} TO '{user}'@'localhost'");
            AssertRights(false);
            // MySQL uses only one of the permissions for a database, and prefers the name without a pattern.
            Execute($"GRANT SELECT, DROP ON `{_database.Replace("_", @"\_")}`.* TO '{user}'@'localhost'");
            AssertRights(true);
        }
        finally
        {
            Execute($"DROP USER '{user}'@'localhost'");
        }

        void AssertRights(bool expected)
        {
            if (ServerType == "mysql") OptionsDBsPage.Default.SQLUser = user;
            try
            {
                using IDatabaseConnector connector = Connect();
                if (ServerType == "mssql") Run(connector, $"EXECUTE AS USER = '{user}'");
                try
                {
                    Assert.That(SqlOldCopies.Find(connector).Single().Id, Is.EqualTo(copy.Id));
                    Assert.That(SqlOldCopies.IsReplaced(connector, copy), Is.True);
                    Assert.That(SqlOldCopies.CanDelete(connector, copy), Is.EqualTo(expected));
                    // The server has the last word.
                    if (expected) SqlOldCopies.Delete(connector, copy);
                    else Assert.Catch<DbException>(() => SqlOldCopies.Delete(connector, copy with { Tables = [copy.Tables[1]] }));
                    Assert.That(SqlOldCopies.Find(connector), Has.Count.EqualTo(expected ? 0 : 1));
                }
                finally
                {
                    if (ServerType == "mssql") Run(connector, "REVERT");
                }
            }
            finally
            {
                OptionsDBsPage.Default.SQLUser = User;
            }
        }

        static void Run(IDatabaseConnector connector, string sql)
        {
            using DbCommand command = connector.DbCommand(sql);
            command.ExecuteNonQuery();
        }
    }

    [Test]
    public void TheReminderWaitsForAQuietMomentAndShowsOneWindow()
    {
        using PersonalLoginsSandbox user = new();
        MakeBothCopies();
        int asked = 0;
        int shownAfter = 0;

        AsOpenList(() =>
        {
            SqlOldCopiesReminder reminder = new(() => ++asked > 5, () => false, null) { PollInterval = TimeSpan.FromMilliseconds(10) };
            List<TaskPrompt> prompts = Answering(() =>
            {
                Task.Run(() => reminder.CheckAsync(DateTime.UtcNow.AddDays(1))).GetAwaiter().GetResult();
                Assert.That(asked, Is.Zero, "Nothing is due.");
                Task.Run(() => reminder.CheckAsync(DateTime.UtcNow.AddDays(20))).GetAwaiter().GetResult();
                shownAfter = asked;
            }, 0);

            Assert.That(shownAfter, Is.GreaterThan(5));
            Assert.That(prompts, Has.Count.EqualTo(1));

            // The program ends while it waits.
            Assert.That(Answering(() => Task.Run(() => new SqlOldCopiesReminder(() => false, () => true, null).CheckAsync(DateTime.UtcNow.AddDays(40))).GetAwaiter().GetResult()), Is.Empty);
        });
    }

    /// <summary>One connection, encrypted anew, and then logins of every user with the shared passwords deleted.</summary>
    private void MakeBothCopies()
    {
        MakeEarlierList(null, Connection("a"));
        Upgrade(null);
        using IDatabaseConnector connector = Connect();
        SqlPersonalLogins.TurnOn(connector, true);
    }

    private static string Database => SqlOldCopiesPrompt.CurrentDatabase;

    private static IReadOnlyList<SqlOldCopy> FindOldCopies()
    {
        using IDatabaseConnector connector = Connect();
        return SqlOldCopies.Find(connector);
    }

    /// <param name="command">The answer to the first window with commands. The next ones are closed.</param>
    private static List<TaskPrompt> Answering(Action action, int command = -1, DialogResult button = DialogResult.No)
    {
        Func<TaskPrompt, IWin32Window, TaskAnswer> show = SqlOldCopiesPrompt.Show;
        List<TaskPrompt> prompts = [];
        SqlOldCopiesPrompt.Show = (prompt, _) =>
        {
            prompts.Add(prompt);
            bool isChoice = prompt.Commands.Count > 0;
            return new TaskAnswer(isChoice ? DialogResult.OK : button, isChoice && prompts.Count == 1 ? command : -1, false);
        };
        try
        {
            action();
        }
        finally
        {
            SqlOldCopiesPrompt.Show = show;
        }

        return prompts;
    }

    /// <summary>As if the program had opened the list of the database.</summary>
    private static void AsOpenList(Action action)
    {
        ConnectionsService service = Runtime.ConnectionsService;
        PropertyInfo usingDatabase = typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.UsingDatabase))!;
        PropertyInfo treeModel = typeof(ConnectionsService).GetProperty(nameof(ConnectionsService.ConnectionTreeModel))!;
        (bool, ConnectionTreeModel) before = (service.UsingDatabase, service.ConnectionTreeModel);
        try
        {
            usingDatabase.SetValue(service, true);
            treeModel.SetValue(service, LoadTree(null));
            action();
        }
        finally
        {
            usingDatabase.SetValue(service, before.Item1);
            treeModel.SetValue(service, before.Item2);
        }
    }
}
