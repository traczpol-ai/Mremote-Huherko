using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using HuherkoRemote.App;
using HuherkoRemote.Connection;
using HuherkoRemote.Resources.Language;
using HuherkoRemote.Tree;
using HuherkoRemote.Tree.Root;
using HuherkoRemote.UI.Controls.ConnectionTree;
using HuherkoRemote.UI.Panels;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.Tree
{
    public class PreviousSessionOpenerTests
    {
        private IConnectionInitiator _initiator;
        private RootNodeInfo _root;
        private ConnectionInfo _first;
        private ConnectionInfo _second;
        private ConnectionInfo _third;
        private List<(ConnectionInfo Connection, ReopenRequest Request, TaskCompletionSource<ReopenResult> Result)> _opened;
        private List<string> _active;

        [SetUp]
        public void Setup()
        {
            Runtime.MessageCollector.ClearMessages();
            _root = new RootNodeInfo(RootNodeType.Connection);
            _first = new ConnectionInfo { Name = "first", PleaseConnect = true };
            _second = new ConnectionInfo { Name = "second", PleaseConnect = true };
            _third = new ConnectionInfo { Name = "third", PleaseConnect = true };
            foreach (ConnectionInfo connection in new[] { _first, new ConnectionInfo { Name = "was closed" }, _second, _third })
                _root.AddChild(connection);

            _opened = [];
            _active = [];
            _initiator = Substitute.For<IConnectionInitiator>();
            _initiator.ActiveConnections.Returns(_ => _active.ToArray());
            _initiator.ReopenConnectionAsync(null, null).ReturnsForAnyArgs(call =>
            {
                TaskCompletionSource<ReopenResult> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
                lock (_opened) _opened.Add((call.Arg<ConnectionInfo>(), call.Arg<ReopenRequest>(), result));
                return result.Task;
            });
        }

        [TearDown]
        public void TearDown() => Runtime.MessageCollector.ClearMessages();

        [Test]
        public async Task TheNextConnectionWaitsForTheOneBefore()
        {
            Task all = new PreviousSessionOpener(_initiator).ReopenAsync(Tree());

            foreach ((ConnectionInfo connection, ReopenResult result) in new[]
                     {
                         (_first, ReopenResult.Connected), (_second, ReopenResult.NotConnected), (_third, ReopenResult.Connected)
                     })
            {
                int index = Array.IndexOf([_first, _second, _third], connection);
                await Until(() => Opened().Length > index);
                await Task.Delay(50);
                Assert.That(Opened().Select(o => o.Connection), Is.EqualTo(new[] { _first, _second, _third }.Take(index + 1)));
                // The list that is saved now still has all of them.
                Assert.That(connection.BelongsToSession && _third.BelongsToSession, Is.True);
                _opened[index].Result.SetResult(result);
            }

            await all.WaitAsync(TimeSpan.FromSeconds(20));
            Assert.That(new[] { _first, _second, _third }.Any(connection => connection.IsWaitingToReopen), Is.False);
        }

        [Test]
        public async Task AConnectionOpensInThePanelItWasIn()
        {
            FloatingPanelPlacement placement = new(new Rectangle(10, 20, 300, 200), true);
            SessionPanels panels = new(new Dictionary<string, string> { [_first.ConstantID] = "A & B", [_second.ConstantID] = "Servers" },
                                       new Dictionary<string, FloatingPanelPlacement> { ["A & B"] = placement });

            await RunAll(new PreviousSessionOpener(_initiator, () => panels), ReopenResult.Connected);

            Assert.That(_opened.Select(o => (o.Request.PanelName, o.Request.FloatingPanel)),
                        Is.EqualTo(new[] { ("A & B", placement), ("Servers", null), (null, null) }));
        }

        [Test]
        public async Task AfterOneCancelledQuestionNothingElseIsAsked()
        {
            Task all = new PreviousSessionOpener(_initiator).ReopenAsync(Tree());
            await Answer(0, ReopenResult.Cancelled);
            await Answer(1, ReopenResult.NeedsAnswer);
            await Answer(2, ReopenResult.Connected);
            await all.WaitAsync(TimeSpan.FromSeconds(20));

            Assert.That(_opened.Select(o => o.Request.MayAsk), Is.EqualTo(new[] { true, false, false }));
            Assert.That(Runtime.MessageCollector.Messages.Select(message => message.Text),
                        Is.EqualTo(new[] { string.Format(Language.PreviousSessionNotAsked, 1) }));
        }

        [Test]
        public async Task WhatStillWaitsWhenTheProgramClosesBelongsToTheNextSession()
        {
            bool isClosing = false;
            Task all = new PreviousSessionOpener(_initiator, null, () => Task.FromResult(!isClosing)).ReopenAsync(Tree());
            await Until(() => Opened().Length == 1);
            isClosing = true;
            await Answer(0, ReopenResult.NotConnected);
            await all.WaitAsync(TimeSpan.FromSeconds(20));

            Assert.That(_opened, Has.Count.EqualTo(1));
            Assert.That((_first.BelongsToSession, _second.BelongsToSession, _third.BelongsToSession), Is.EqualTo((false, true, true)));
        }

        [Test]
        public async Task ConnectionsOpenedOrDeletedMeanwhileAreLeftAlone()
        {
            Task all = new PreviousSessionOpener(_initiator).ReopenAsync(Tree());
            await Until(() => Opened().Length == 1);
            _active.Add(_second.ConstantID);
            _root.RemoveChild(_third);
            await Answer(0, ReopenResult.Connected);
            await all.WaitAsync(TimeSpan.FromSeconds(20));

            Assert.That(_opened, Has.Count.EqualTo(1));
        }

        // A shared list is loaded again when someone else has changed it.
        [Test]
        public async Task AListLoadedAgainTakesOverAfterTheCurrentConnection()
        {
            PreviousSessionOpener opener = new(_initiator);
            Task before = opener.ReopenAsync(Tree());
            await Until(() => Opened().Length == 1);

            RootNodeInfo newRoot = new(RootNodeType.Connection);
            ConnectionInfo sameFirst = new(_first.ConstantID) { PleaseConnect = true };
            ConnectionInfo sameSecond = new(_second.ConstantID) { PleaseConnect = true };
            newRoot.AddChild(sameFirst);
            newRoot.AddChild(sameSecond);
            _root = newRoot;
            Task after = opener.ReopenAsync(Tree());
            await Task.Delay(50);
            Assert.That(Opened(), Has.Length.EqualTo(1));

            _active.Add(_first.ConstantID);
            await Answer(0, ReopenResult.Connected);
            await Answer(1, ReopenResult.Connected);
            await Task.WhenAll(before, after).WaitAsync(TimeSpan.FromSeconds(20));

            Assert.That(_opened.Select(o => o.Connection), Is.EqualTo(new[] { _first, sameSecond }));
        }

        [Test]
        public async Task AnErrorDoesNotStopTheOthers()
        {
            Task all = new PreviousSessionOpener(_initiator).ReopenAsync(Tree());
            await Until(() => Opened().Length == 1);
            _opened[0].Result.SetException(new InvalidOperationException("test"));
            await Answer(1, ReopenResult.Connected);
            await Answer(2, ReopenResult.Connected);
            await all.WaitAsync(TimeSpan.FromSeconds(20));

            Assert.That(Runtime.MessageCollector.Messages.Single().Text, Does.Contain("test"));
        }

        [Test]
        public void ExceptionThrownWhenConstructorGivenNullArg()
        {
            // ReSharper disable once ObjectCreationAsStatement
            Assert.Throws<ArgumentNullException>(() => new PreviousSessionOpener(null));
        }

        private IConnectionTree Tree()
        {
            IConnectionTree tree = Substitute.For<IConnectionTree>();
            tree.GetRootConnectionNode().Returns(_root);
            return tree;
        }

        private async Task RunAll(PreviousSessionOpener opener, ReopenResult result)
        {
            Task all = opener.ReopenAsync(Tree());
            for (int i = 0; i < 3; i++) await Answer(i, result);
            await all.WaitAsync(TimeSpan.FromSeconds(20));
        }

        private async Task Answer(int index, ReopenResult result)
        {
            await Until(() => Opened().Length > index);
            _opened[index].Result.SetResult(result);
        }

        private (ConnectionInfo Connection, ReopenRequest Request, TaskCompletionSource<ReopenResult> Result)[] Opened()
        {
            lock (_opened) return _opened.ToArray();
        }

        private static async Task Until(Func<bool> condition)
        {
            for (int i = 0; i < 500 && !condition(); i++) await Task.Delay(10);
            Assert.That(condition(), Is.True);
        }
    }
}
