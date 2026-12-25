using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>A web server on this computer for code that makes its HttpClient itself. It records the requests.</summary>
internal sealed class LocalWebServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly ConcurrentQueue<Request> _requests = new();
    private readonly Func<Request, (int Status, string Body)> _answer;
    private readonly Task _loop;

    public LocalWebServer(Func<Request, (int Status, string Body)> answer)
    {
        _answer = answer;
        using (TcpListener free = new(IPAddress.Loopback, 0))
        {
            free.Start();
            Address = $"http://localhost:{((IPEndPoint)free.LocalEndpoint).Port}";
        }

        _listener.Prefixes.Add(Address + "/");
        _listener.Start();
        _loop = Task.Run(Answer);
    }

    public string Address { get; }

    public IReadOnlyList<Request> Requests => _requests.ToArray();

    public void Dispose()
    {
        _listener.Close();
        _loop.Wait(TimeSpan.FromSeconds(10));
    }

    private async Task Answer()
    {
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                return; // closed
            }

            using StreamReader reader = new(context.Request.InputStream, Encoding.UTF8);
            Request request = new(
                context.Request.HttpMethod,
                context.Request.RawUrl,
                context.Request.Headers.AllKeys.ToDictionary(key => key!, key => context.Request.Headers[key], StringComparer.OrdinalIgnoreCase),
                await reader.ReadToEndAsync());
            _requests.Enqueue(request);
            (int status, string body) = _answer(request);
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(body));
            context.Response.Close();
        }
    }

    internal sealed record Request(string Method, string Path, IReadOnlyDictionary<string, string> Headers, string Body);
}
