using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

public partial class SqlServerIntegrationTests
{
    [Test]
    public void TheLoginOfAUserNeverGetsIntoTheDatabase() => PersonalLoginsScenario.TheLoginOfAUserNeverGetsIntoTheDatabase();

    [Test]
    public void SharedPasswordsAreCopiedBeforeTheyAreDeleted() => PersonalLoginsScenario.SharedPasswordsAreCopiedBeforeTheyAreDeleted();

    [Test]
    public void AListFromBeforeTheLoginModeWasChangedIsNotSaved() => PersonalLoginsScenario.AListFromBeforeTheChangeIsNotSaved();

    [Test]
    public void TheLoginModeIsNotGuessedIfItCannotBeRead() => PersonalLoginsScenario.TheSettingIsNotGuessedIfItCannotBeRead();

    [Test]
    public void AnUpgradeKeepsTheLoginMode() => PersonalLoginsScenario.AnUpgradeKeepsTheSetting();

    [Test]
    public void TheLoginModeOfALaterVersionIsNotChanged() => PersonalLoginsScenario.ADatabaseOfALaterVersionIsNotChanged();
}
