using System.Collections.Generic;
using HuherkoRemote.App.Initialization;
using HuherkoRemote.Messages;
using HuherkoRemote.Messages.MessageWriters;
using NSubstitute;
using NUnit.Framework;

namespace HuherkoRemote.Tests.App.Initialization
{
    public class MessageCollectorSetupTests
    {
        [Test]
        public void MessagesCollectedBeforeTheWritersExistedAreWritten()
        {
            MessageCollector collector = new();
            IMessage early = Substitute.For<IMessage>();
            collector.AddMessage(early);
            IMessageWriter writer = Substitute.For<IMessageWriter>();
            List<IMessageWriter> writers = [];

            MessageCollectorSetup.SetupMessageCollector(collector, writers);
            writers.Add(writer);
            MessageCollectorSetup.WriteCollectedMessages(collector, writers);

            writer.Received(1).Write(early);
        }

        [Test]
        public void MessagesAddedAfterwardsAreWrittenOnce()
        {
            MessageCollector collector = new();
            IMessageWriter writer = Substitute.For<IMessageWriter>();
            List<IMessageWriter> writers = [];

            MessageCollectorSetup.SetupMessageCollector(collector, writers);
            writers.Add(writer);
            MessageCollectorSetup.WriteCollectedMessages(collector, writers);
            IMessage later = Substitute.For<IMessage>();
            collector.AddMessage(later);

            writer.Received(1).Write(later);
        }
    }
}
