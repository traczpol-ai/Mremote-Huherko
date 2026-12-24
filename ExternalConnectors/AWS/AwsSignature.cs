// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace ExternalConnectors.AWS;

/// <summary>Signs requests to AWS with Signature Version 4.</summary>
internal static class AwsSignature
{
    private const string Algorithm = "AWS4-HMAC-SHA256";

    /// <summary>The form of a time in the header x-amz-date and in the signature.</summary>
    internal static string FormatTime(DateTimeOffset time) => time.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    /// <param name="headers">The headers to sign. They have to be sent with exactly these values.</param>
    /// <returns>The value of the header Authorization.</returns>
    internal static string CreateAuthorization(string method, Uri uri, IReadOnlyDictionary<string, string> headers, byte[] body,
        string accessKeyId, string secretAccessKey, string region, string service, DateTimeOffset time)
    {
        KeyValuePair<string, string>[] sorted = [.. headers
            .Select(header => KeyValuePair.Create(header.Key.ToLowerInvariant(), header.Value.Trim()))
            .OrderBy(header => header.Key, StringComparer.Ordinal)];
        string names = string.Join(';', sorted.Select(header => header.Key));
        string query = string.Join('&', uri.Query.TrimStart('?').Split('&').Order(StringComparer.Ordinal));
        string request = string.Join('\n',
            method, uri.AbsolutePath, query, string.Concat(sorted.Select(header => $"{header.Key}:{header.Value}\n")), names, Hash(body));

        string timestamp = FormatTime(time);
        string date = timestamp[..8];
        string scope = $"{date}/{region}/{service}/aws4_request";
        string text = string.Join('\n', Algorithm, timestamp, scope, Hash(Encoding.UTF8.GetBytes(request)));

        // The key is only valid for one day, region and service.
        byte[] key = new[] { date, region, service, "aws4_request" }.Aggregate(Encoding.UTF8.GetBytes("AWS4" + secretAccessKey), Hmac);
        return $"{Algorithm} Credential={accessKeyId}/{scope}, SignedHeaders={names}, Signature={Convert.ToHexStringLower(Hmac(key, text))}";
    }

    private static byte[] Hmac(byte[] key, string text) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(text));

    private static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
}
