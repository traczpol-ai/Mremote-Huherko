using NUnit.Framework;

namespace HuherkoRemote.Tests.Config.Connections;

public partial class SqlServerIntegrationTests
{
    [TestCaseSource(typeof(DatabaseMarkScenario), nameof(DatabaseMarkScenario.Changes))]
    public void AChangeWithoutTheMasterPasswordIsRecognized(string change) => DatabaseMarkScenario.AChangeIsRecognized(change);

    [Test]
    public void EveryValueIsTheSameWhenItIsReadAgain() => DatabaseMarkScenario.EveryValueIsTheSameWhenItIsReadAgain();

    [Test]
    public void AChangedListStaysOneUntilSomebodyTrustsIt() => DatabaseMarkScenario.AChangedListStaysOneUntilSomebodyTrustsIt();

    [Test]
    public void ARefreshOpensNoWindowButTheConnectionsAsk() => DatabaseMarkScenario.ARefreshOpensNoWindowButTheConnectionsAsk();

    [Test]
    public void AnOlderCopyIsAskedAboutOnce() => DatabaseMarkScenario.AnOlderCopyIsAskedAboutOnce();

    [Test]
    public void AListWithoutAMarkGetsOneAndMustNotLoseIt() => DatabaseMarkScenario.AListWithoutAMarkGetsOneAndMustNotLoseIt();

    [Test]
    public void AnotherMasterPasswordKeepsTheMark() => DatabaseMarkScenario.AnotherMasterPasswordKeepsTheMark();

    [Test]
    public void LoginsOfEveryUserKeepTheMark() => DatabaseMarkScenario.LoginsOfEveryUserKeepTheMark();

    [Test]
    public void AReadOnlyUserIsNotAskedAgainAboutTheSameList() => DatabaseMarkScenario.AReadOnlyUserIsNotAskedAgainAboutTheSameList();

    [Test]
    public void WithoutAMasterPasswordThereIsNoMark() => DatabaseMarkScenario.WithoutAMasterPasswordThereIsNoMark();

    [Test]
    public void TheEarlierEncryptionHasNoMarkUntilItIsChanged() => DatabaseMarkScenario.TheEarlierEncryptionHasNoMarkUntilItIsChanged();

    [Test]
    public void ClientsAtTheSameTimeCauseNoFalseAlarm() => DatabaseMarkScenario.ClientsAtTheSameTimeCauseNoFalseAlarm();
}
