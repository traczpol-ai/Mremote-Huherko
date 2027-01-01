using System;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using HuherkoRemote.Connection.Protocol;

namespace HuherkoRemote.Connection
{
    /// <summary>Follows one connection of the previous session until it is known how it ended.</summary>
    [SupportedOSPlatform("windows")]
    internal sealed class ReopenAttempt(ReopenRequest request)
    {
        private readonly TaskCompletionSource<ReopenResult> _result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private bool _isConnecting;
        private volatile bool _isAbandoned;

        public ReopenRequest Request { get; } = request;

        public Task<ReopenResult> Result => _result.Task;

        /// <summary>The time since the start, without the time that the user took to answer.</summary>
        public TimeSpan Elapsed => _clock.Elapsed;

        /// <summary>Nobody waits any more, and the next connection has its turn. This one must not show anything from now on.</summary>
        public bool IsAbandoned => _isAbandoned;

        public void Abandon()
        {
            _isAbandoned = true;
            End(ReopenResult.NotConnected);
        }

        /// <summary>The clock stands still until the returned object is disposed.</summary>
        public IDisposable WaitForUser()
        {
            _clock.Stop();
            return new Resume(_clock);
        }

        public async Task<bool> IsReadyAsync()
        {
            if (Request.WhenReady == null) return true;
            using (WaitForUser())
                return await Request.WhenReady();
        }

        /// <summary>Before it connects, because most protocols report that they are connected while they do.</summary>
        public void Watch(ProtocolBase protocol)
        {
            protocol.Connected += _ => End(ReopenResult.Connected);
            protocol.Disconnected += (_, _, _) => End(ReopenResult.NotConnected);
            protocol.Closed += _ => End(ReopenResult.NotConnected);
            protocol.ErrorOccured += (_, _, errorCode) =>
            {
                // Code 0 is for problems it goes on after, such as a password vault that cannot be reached.
                if (errorCode is not (null or 0)) End(ReopenResult.NotConnected);
            };
        }

        /// <summary>The protocol has started, and reports the rest itself.</summary>
        public void ConnectingHasStarted() => _isConnecting = true;

        /// <summary>Nothing more happens, unless the protocol has started.</summary>
        public void OpeningHasEnded()
        {
            if (!_isConnecting) End(ReopenResult.NotConnected);
        }

        /// <summary>Only the first result counts.</summary>
        public void End(ReopenResult result) => _result.TrySetResult(result);

        private sealed class Resume(Stopwatch clock) : IDisposable
        {
            public void Dispose() => clock.Start();
        }
    }
}
