// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace ExternalConnectors.AWS;

/// <summary>An error that Amazon EC2 reports. The message is the one of AWS.</summary>
public sealed class Ec2Exception(HttpStatusCode statusCode, string errorCode, string message, string requestId) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
    public string ErrorCode { get; } = errorCode;
    public string RequestId { get; } = requestId;
}

/// <summary>Lists the instances of an account in one region with the Query API of Amazon EC2.</summary>
internal sealed partial class Ec2Client : IDisposable
{
    private const string ApiVersion = "2016-11-15";
    private const int MaxAttempts = 3;
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(20);
    // AWS refuses a signature that is more than five minutes old.
    private static readonly TimeSpan MaxClockSkew = TimeSpan.FromMinutes(5);

    private static readonly HashSet<string> RetriedErrors =
    [
        "RequestLimitExceeded", "Throttling", "ThrottlingException", "ThrottledException", "RequestThrottled", "RequestThrottledException",
        "TooManyRequestsException", "EC2ThrottledException", "BandwidthLimitExceeded", "SlowDown", "PriorRequestNotComplete",
        "RequestTimeout", "RequestTimeoutException"
    ];

    private static readonly HashSet<string> ClockErrors =
        ["RequestExpired", "RequestTimeTooSkewed", "RequestInTheFuture", "AuthFailure", "SignatureDoesNotMatch", "InvalidSignatureException"];

    private readonly string _accessKeyId;
    private readonly string _secretAccessKey;
    private readonly string _region;
    private readonly Uri _endpoint;
    private readonly HttpClient _http;
    private readonly TimeProvider _clock;
    private readonly Func<TimeSpan, Task> _delay;
    private TimeSpan _clockOffset;

    /// <param name="handler">For tests. The default handler checks the certificate and uses the proxy of the system.</param>
    /// <param name="clock">For tests.</param>
    /// <param name="delay">For tests: waits before the next attempt.</param>
    internal Ec2Client(string accessKeyId, string secretAccessKey, string region,
        HttpMessageHandler? handler = null, TimeProvider? clock = null, Func<TimeSpan, Task>? delay = null)
    {
        if (string.IsNullOrEmpty(accessKeyId) || string.IsNullOrEmpty(secretAccessKey))
            throw new ArgumentException("The AWS access key ID and the AWS access key are required.");
        _accessKeyId = accessKeyId;
        _secretAccessKey = secretAccessKey;
        _region = region;
        _endpoint = GetEndpoint(region);
        _http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false });
        _clock = clock ?? TimeProvider.System;
        _delay = delay ?? Task.Delay;
    }

    public void Dispose() => _http.Dispose();

    internal static bool IsRegionName(string region) => RegionName().IsMatch(region);

    /// <summary>
    /// The address of EC2 in a region. The start of the name gives the partition and with it the domain, so new regions need no change.
    /// </summary>
    internal static Uri GetEndpoint(string region)
    {
        // The name becomes a part of the host that the signed request goes to.
        if (!IsRegionName(region)) throw new ArgumentException($"'{region}' is not the name of an AWS region.");
        string domain = region switch
        {
            _ when region.StartsWith("cn-", StringComparison.Ordinal) => "amazonaws.com.cn",
            _ when region.StartsWith("eusc-", StringComparison.Ordinal) => "amazonaws.eu",
            _ when region.StartsWith("us-iso-", StringComparison.Ordinal) => "c2s.ic.gov",
            _ when region.StartsWith("us-isob-", StringComparison.Ordinal) => "sc2s.sgov.gov",
            _ when region.StartsWith("us-isof-", StringComparison.Ordinal) => "csp.hci.ic.gov",
            _ when region.StartsWith("eu-isoe-", StringComparison.Ordinal) => "cloud.adc-e.uk",
            // Also AWS GovCloud (us-gov-...)
            _ => "amazonaws.com"
        };
        return new Uri($"https://ec2.{region}.{domain}/");
    }

    /// <summary>All instances, also if the answer of AWS has several pages.</summary>
    internal async Task<List<InstanceInfo>> DescribeInstancesAsync()
    {
        List<InstanceInfo> instances = [];
        string? nextToken = null;
        HashSet<string> usedTokens = [];
        do
        {
            string body = $"Action=DescribeInstances&Version={ApiVersion}";
            if (nextToken != null) body += $"&NextToken={Uri.EscapeDataString(nextToken)}";
            XElement answer = await SendAsync(Encoding.UTF8.GetBytes(body)).ConfigureAwait(false);
            instances.AddRange(Items(answer, "reservationSet").SelectMany(reservation => Items(reservation, "instancesSet")).Select(ReadInstance));
            nextToken = Value(answer, "nextToken");
            // Asking for a page again would give the same answer, without end.
            if (!string.IsNullOrEmpty(nextToken) && !usedTokens.Add(nextToken))
                throw new Ec2Exception(HttpStatusCode.OK, "", "The answer of AWS refers to a page that was already read.", "");
        } while (!string.IsNullOrEmpty(nextToken));

        return instances;
    }

    /// <summary>Sends a request and repeats it after a short wait if AWS is busy or the connection fails.</summary>
    private async Task<XElement> SendAsync(byte[] body)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return await SendOnceAsync(body).ConfigureAwait(false);
            }
            catch (Ec2Exception ex) when (attempt < MaxAttempts && ex.Data[nameof(_clockOffset)] is TimeSpan offset)
            {
                _clockOffset = offset;
            }
            catch (Exception ex) when (attempt < MaxAttempts && IsTemporary(ex))
            {
                double seconds = Math.Min(Math.Pow(2, attempt - 1), MaxDelay.TotalSeconds);
                await _delay(TimeSpan.FromSeconds(seconds * Random.Shared.NextDouble())).ConfigureAwait(false);
            }
        }
    }

    // HttpClient reports the end of its time limit as a TaskCanceledException.
    private static bool IsTemporary(Exception ex) => ex switch
    {
        Ec2Exception error => RetriedErrors.Contains(error.ErrorCode) || (int)error.StatusCode is 429 or 500 or 502 or 503 or 504,
        _ => ex is HttpRequestException or TaskCanceledException
    };

    private async Task<XElement> SendOnceAsync(byte[] body)
    {
        DateTimeOffset time = _clock.GetUtcNow() + _clockOffset;
        using HttpRequestMessage request = new(HttpMethod.Post, _endpoint) { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded", "utf-8");
        Dictionary<string, string> signed = new()
        {
            ["content-type"] = request.Content.Headers.ContentType.ToString(),
            ["host"] = _endpoint.Authority,
            ["x-amz-date"] = AwsSignature.FormatTime(time)
        };
        request.Headers.Add("X-Amz-Date", signed["x-amz-date"]);
        request.Headers.TryAddWithoutValidation("Authorization",
            AwsSignature.CreateAuthorization("POST", _endpoint, signed, body, _accessKeyId, _secretAccessKey, _region, "ec2", time));

        using HttpResponseMessage response = await _http.SendAsync(request).ConfigureAwait(false);
        string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        XElement? answer = ParseXml(text);
        if (response.IsSuccessStatusCode)
            return answer ?? throw new Ec2Exception(response.StatusCode, "", "The answer of AWS is not valid XML.", "");

        Ec2Exception error = ReadError(response, answer);
        if (ClockErrors.Contains(error.ErrorCode) && response.Headers.Date is { } serverTime && (serverTime - time).Duration() > MaxClockSkew)
            error.Data[nameof(_clockOffset)] = serverTime - _clock.GetUtcNow();
        throw error;
    }

    private static Ec2Exception ReadError(HttpResponseMessage response, XElement? answer)
    {
        XElement? error = answer?.Descendants().FirstOrDefault(element => element.Name.LocalName == "Error");
        string code = Value(error, "Code") ?? "";
        string message = Value(error, "Message") ?? "";
        if (message.Length == 0) message = $"AWS error {code} (HTTP {(int)response.StatusCode} {response.ReasonPhrase})".Replace("  ", " ");
        return new Ec2Exception(response.StatusCode, code, message, Value(answer, "RequestID") ?? "");
    }

    /// <summary>Null if the text is not XML, such as the error page of a proxy.</summary>
    private static XElement? ParseXml(string text)
    {
        XmlReaderSettings settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        try
        {
            using XmlReader reader = XmlReader.Create(new StringReader(text), settings);
            return XElement.Load(reader);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static InstanceInfo ReadInstance(XElement instance)
    {
        string name = Items(instance, "tagSet").Where(tag => Value(tag, "key") == "Name").Select(tag => Value(tag, "value")).LastOrDefault() ?? "";
        int? state = int.TryParse(Value(Child(instance, "instanceState"), "code"), NumberStyles.None, CultureInfo.InvariantCulture, out int code) ? code : null;
        return new InstanceInfo(Value(instance, "instanceId") ?? "", name, state, Value(instance, "ipAddress"), Value(instance, "privateIpAddress"));
    }

    // The namespace names the version of the API and is not needed to find an element.
    private static XElement? Child(XElement? parent, string name) => parent?.Elements().FirstOrDefault(element => element.Name.LocalName == name);

    private static string? Value(XElement? parent, string name) => Child(parent, name)?.Value;

    private static IEnumerable<XElement> Items(XElement parent, string list) =>
        Child(parent, list)?.Elements().Where(element => element.Name.LocalName == "item") ?? [];

    [GeneratedRegex(@"\A[a-z]+(-[a-z0-9]+)+\z")]
    private static partial Regex RegionName();
}
