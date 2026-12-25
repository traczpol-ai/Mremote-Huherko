using System.Net;

namespace ExternalConnectors;

/// <summary>The server redirects to another one. The message names both.</summary>
public sealed class RedirectRefusedException(string message) : Exception(message);

/// <summary>
/// Follows redirects only within the server of the request, or from http:// to https:// on the same host. HttpClient
/// follows them to any server and takes only the Authorization header away, so that server would get the token or API
/// key that the connectors send in headers of their own.
/// </summary>
internal sealed class SameServerRedirectHandler : DelegatingHandler
{
    private const int MaxRedirects = 10;

    /// <param name="inner">Must not follow redirects itself.</param>
    private SameServerRedirectHandler(HttpMessageHandler inner) : base(inner)
    {
    }

    /// <param name="inner">For tests. The default handler checks the certificate and uses the proxy of the system.</param>
    internal static HttpClient CreateClient(HttpMessageHandler? inner = null, bool useDefaultCredentials = false) =>
        new(new SameServerRedirectHandler(inner ?? new HttpClientHandler { AllowAutoRedirect = false, UseDefaultCredentials = useDefaultCredentials }));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        for (int redirects = 0; ; redirects++)
        {
            HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (Target(request, response) is not { } target) return response;

            if (!IsSameServer(request.RequestUri!, target))
            {
                response.Dispose();
                throw new RedirectRefusedException(ServerAddress.RedirectRefusedText(
                    request.RequestUri!.GetLeftPart(UriPartial.Authority), target.GetLeftPart(UriPartial.Authority)));
            }

            // After the other codes, a request with a body would have to become a GET, which means something else.
            bool repeatable = request.Method == HttpMethod.Get
                || response.StatusCode is HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;
            if (!repeatable || redirects == MaxRedirects) return response;

            response.Dispose();
            request.RequestUri = target;
        }
    }

    private static Uri? Target(HttpRequestMessage request, HttpResponseMessage response) =>
        response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
            or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect
        && response.Headers.Location is { } location
            ? new Uri(request.RequestUri!, location)
            : null;

    private static bool IsSameServer(Uri from, Uri to) =>
        string.Equals(from.IdnHost, to.IdnHost, StringComparison.OrdinalIgnoreCase)
        && ((from.Scheme == to.Scheme && from.Port == to.Port)
            || (from.Scheme == Uri.UriSchemeHttp && to.Scheme == Uri.UriSchemeHttps));
}
