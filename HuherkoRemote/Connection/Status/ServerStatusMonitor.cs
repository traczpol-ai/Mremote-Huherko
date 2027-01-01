using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using HuherkoRemote.App;

namespace HuherkoRemote.Connection.Status
{
    /// <summary>
    /// Checks servers again and again, as long as somebody can see the result. A round begins only after the one before has
    /// ended, and only a few servers are checked at the same time. Apart from the checks it works on the thread that starts it.
    /// </summary>
    /// <param name="endpoints">The servers whose status is shown now. Empty while nobody sees it.</param>
    /// <param name="check">Checks one port.</param>
    [SupportedOSPlatform("windows")]
    internal sealed class ServerStatusMonitor(Func<IEnumerable<ServerEndpoint>> endpoints, Func<string, int, CancellationToken, Task<ServerStatus>> check) : IDisposable
    {
        internal const int MostAtOnce = 8;

        private readonly Dictionary<ServerEndpoint, (ServerStatus Status, long CheckedAt)> _known = [];
        private CancellationTokenSource _running;

        /// <summary>How long a result counts.</summary>
        internal TimeSpan Lifetime { get; init; } = TimeSpan.FromSeconds(60);

        /// <summary>How soon servers that have just come into view are checked.</summary>
        internal TimeSpan Pause { get; init; } = TimeSpan.FromSeconds(2);

        /// <summary>A status is another one than before. Also after <see cref="Stop"/>, when all are unknown again.</summary>
        public event Action Changed;

        public ServerStatus StatusOf(ServerEndpoint endpoint)
        {
            if (endpoint == null) return ServerStatus.Unknown;
            lock (_known)
                return _known.TryGetValue(endpoint, out (ServerStatus Status, long) known) ? known.Status : ServerStatus.Unknown;
        }

        public void Start()
        {
            if (_running != null) return;
            _running = new CancellationTokenSource();
            _ = RunAsync(_running.Token);
        }

        public void Stop()
        {
            if (_running == null) return;
            _running.Cancel();
            _running.Dispose();
            _running = null;
            lock (_known) _known.Clear();
            Changed?.Invoke();
        }

        private async Task RunAsync(CancellationToken cancellation)
        {
            try
            {
                while (true)
                {
                    await CheckOnceAsync(cancellation);
                    await Task.Delay(Pause, cancellation);
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                // Stopped
            }
            catch (Exception ex)
            {
                // Without a status the list can be used as before.
                Runtime.MessageCollector.AddExceptionStackTrace("Checking the status of the servers stopped", ex);
            }
        }

        /// <summary>Checks the servers whose status is missing or too old. Completes after the last one.</summary>
        internal async Task CheckOnceAsync(CancellationToken cancellation)
        {
            List<ServerEndpoint> due;
            HashSet<ServerEndpoint> shown = endpoints().Where(endpoint => endpoint != null).ToHashSet();
            lock (_known)
            {
                long now = Environment.TickCount64;
                due = shown.Where(endpoint => !_known.TryGetValue(endpoint, out (ServerStatus, long CheckedAt) known) || now - known.CheckedAt >= Lifetime.TotalMilliseconds).ToList();
            }

            if (due.Count == 0) return;

            using SemaphoreSlim places = new(MostAtOnce);
            await Task.WhenAll(due.Select(CheckAsync));

            async Task CheckAsync(ServerEndpoint endpoint)
            {
                await places.WaitAsync(cancellation);
                try
                {
                    // Looking up a name can block although it is asynchronous.
                    ServerStatus status = await Task.Run(() => check(endpoint.Host, endpoint.Port, cancellation), cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    Remember(endpoint, status);
                }
                finally
                {
                    places.Release();
                }
            }
        }

        private void Remember(ServerEndpoint endpoint, ServerStatus status)
        {
            bool isOther = StatusOf(endpoint) != status;
            lock (_known) _known[endpoint] = (status, Environment.TickCount64);
            if (isOther) Changed?.Invoke();
        }

        public void Dispose() => Stop();
    }
}
