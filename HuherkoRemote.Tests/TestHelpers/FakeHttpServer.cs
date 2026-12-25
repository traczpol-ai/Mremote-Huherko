using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace HuherkoRemote.Tests.TestHelpers;

/// <summary>Answers the requests of an HttpClient without a network and records them.</summary>
public sealed class FakeHttpServer : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _answers = new();

    public List<Request> Requests { get; } = [];

    public FakeHttpServer Answer(string body, HttpStatusCode status = HttpStatusCode.OK, DateTimeOffset? date = null)
    {
        _answers.Enqueue(() =>
        {
            HttpResponseMessage response = new(status) { Content = new StringContent(body, Encoding.UTF8) };
            response.Headers.Date = date;
            return response;
        });
        return this;
    }

    public FakeHttpServer Redirect(string location, HttpStatusCode status = HttpStatusCode.TemporaryRedirect)
    {
        _answers.Enqueue(() =>
        {
            HttpResponseMessage response = new(status) { Content = new StringContent("moved") };
            response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
            return response;
        });
        return this;
    }

    public FakeHttpServer Fail(Exception exception)
    {
        _answers.Enqueue(() => throw exception);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        IEnumerable<KeyValuePair<string, IEnumerable<string>>> headers = request.Headers;
        if (request.Content != null) headers = headers.Concat(request.Content.Headers);
        Requests.Add(new Request(
            request.Method.Method,
            request.RequestUri!.AbsoluteUri,
            headers.ToDictionary(header => header.Key, header => string.Join(",", header.Value), StringComparer.OrdinalIgnoreCase),
            request.Content == null ? "" : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false)));
        return _answers.Dequeue()();
    }

    public sealed record Request(string Method, string Url, Dictionary<string, string> Headers, string Body);
}
