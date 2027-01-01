using System;
using System.Linq;
using HuherkoRemote.Config.Serializers.Versioning;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Serializers.Versioning;

public class SqlOldCopyRemindersTests
{
    private static readonly DateTime Start = new(2026, 12, 27, 10, 15, 0, DateTimeKind.Utc);
    private static readonly SqlOldCopy First = new(SqlOldCopyKind.EarlierEncryption, Start, ["tblCons_backup_20261227101500"]);
    private static readonly SqlOldCopy Second = new(SqlOldCopyKind.SharedPasswords, Start, ["tblCons_shared_20261227101500000"]);

    [Test]
    public void TablesOfTheSameTimeAreOneCopy()
    {
        SqlOldCopy[] copies = SqlOldCopies.Group(["tblCons", "tblcons_shared_20261227101500000", "tblRoot_backup_20261227101500", "TBLCONS_BACKUP_20261227101500",
            "tblCons_backup_20261227101500\n", "tblCons_backup_20261327101500", "tblCons_backup_٢٠٢٦١٢٢٧١٠١٥٠٠", "tblCons_backup_20250101000000"]).ToArray();

        Assert.That(copies.Select(copy => copy.Id), Is.EqualTo(new[] { "EarlierEncryption-20250101000000000", First.Id, Second.Id }));
        Assert.That(copies[1].Tables, Is.EqualTo(new[] { "TBLCONS_BACKUP_20261227101500", "tblRoot_backup_20261227101500" }));
        Assert.That((copies[1].Created, copies[1].Created.Kind), Is.EqualTo((Start, DateTimeKind.Utc)));
    }

    [Test]
    public void AnAnswerIsOnlyForOneCopyInOneDatabase()
    {
        string answers = SqlOldCopyReminders.Answer("", "a", First, null, [First, Second]);
        answers = SqlOldCopyReminders.Answer(answers, "b", First, Start.AddDays(20), [First]);

        Assert.That(IsDue("a", First, 1000), Is.False);
        Assert.That((IsDue("a", Second, 13), IsDue("a", Second, 14)), Is.EqualTo((false, true)));
        Assert.That((IsDue("b", First, 19), IsDue("b", First, 20)), Is.EqualTo((false, true)));
        Assert.That(IsDue("c", First, 14), Is.True);

        bool IsDue(string database, SqlOldCopy copy, int days) => SqlOldCopyReminders.IsDue(answers, database, copy, Start.AddDays(days));
    }

    [Test]
    public void AnswersAboutCopiesThatAreGoneAreForgotten()
    {
        string answers = SqlOldCopyReminders.Answer("", "a", First, null, [First, Second]);
        answers = SqlOldCopyReminders.Answer(answers, "b", First, null, [First]);

        answers = SqlOldCopyReminders.Answer(answers, "a", Second, null, [Second]);

        Assert.That(answers, Is.EqualTo($"b\t{First.Id}\tnever\na\t{Second.Id}\tnever"));
    }

    [TestCase(null)]
    [TestCase("damaged")]
    [TestCase("a\tEarlierEncryption-20261227101500000\ttomorrow")]
    public void ADamagedSettingOnlyRemindsAgain(string answers)
    {
        Assert.That(SqlOldCopyReminders.IsDue(answers, "a", First, Start.AddDays(14)), Is.True);
    }
}
