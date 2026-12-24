// SPDX-License-Identifier: GPL-2.0-or-later
using System.Net;
using System.Text;
using System.Text.Json;

namespace ExternalConnectors.VO;

/// <summary>An answer of the server that is not a success. The message is the text the server sent.</summary>
public sealed class VaultOpenbaoApiException(HttpStatusCode statusCode, string message) : Exception(message)
{
    public HttpStatusCode StatusCode { get; } = statusCode;
}

/// <summary>
/// The requests of the HTTP API that HashiCorp Vault and OpenBao have in common and that the connector needs.
/// </summary>
internal sealed class VaultOpenbaoClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly Uri _server;
    private readonly string _token;

    /// <param name="url">The address of the server, without the path of the API. A path before that needs a slash at its end.</param>
    /// <param name="token">Only sent in a header, and removed from every error text.</param>
    /// <param name="handler">For tests. The default handler checks the certificate and uses the proxy of the system.</param>
    internal VaultOpenbaoClient(string url, string token, HttpMessageHandler? handler = null)
    {
        _server = new Uri(url);
        if (_server.Scheme != Uri.UriSchemeHttps && _server.Scheme != Uri.UriSchemeHttp)
            throw new UriFormatException("The address of the server has to start with https:// or http://");
        _token = token;
        _http = handler == null ? new HttpClient() : new HttpClient(handler);
    }

    public void Dispose() => _http.Dispose();

    internal async Task<bool> IsInitializedAsync()
    {
        using JsonDocument answer = await SendAsync(HttpMethod.Get, "sys/init").ConfigureAwait(false);
        return Property(answer.RootElement, "initialized").GetBoolean();
    }

    /// <summary>The type of the secrets engine at a mount, such as "kv".</summary>
    internal async Task<string> GetMountTypeAsync(string mount)
    {
        using JsonDocument answer = await SendAsync(HttpMethod.Get, $"sys/mounts/{Escape(mount)}").ConfigureAwait(false);
        return Text(Property(Data(answer), "type"));
    }

    /// <summary>One value of the latest version of a secret in a key/value engine of version 2.</summary>
    internal async Task<string> ReadKeyValueAsync(string mount, string path, string key)
    {
        using JsonDocument answer = await SendAsync(HttpMethod.Get, $"{Escape(mount)}/data/{Escape(path)}").ConfigureAwait(false);
        return Text(Property(Property(Data(answer), "data"), key));
    }

    internal Task<(string Username, string Password)> GetLdapDynamicCredentialsAsync(string mount, string role) =>
        GetCredentialsAsync($"{Escape(mount)}/creds/{Escape(role)}");

    internal Task<(string Username, string Password)> GetLdapStaticCredentialsAsync(string mount, string role) =>
        GetCredentialsAsync($"{Escape(mount)}/static-cred/{Escape(role)}");

    /// <summary>A one-time password for a login over SSH.</summary>
    internal async Task<string> GetSshOtpAsync(string mount, string role, string ip, string? username)
    {
        Dictionary<string, string> body = new() { ["ip"] = ip };
        if (username != null) body["username"] = username;
        using JsonDocument answer = await SendAsync(HttpMethod.Post, $"{Escape(mount)}/creds/{Escape(role)}", JsonSerializer.Serialize(body)).ConfigureAwait(false);
        return Text(Property(Data(answer), "key"));
    }

    private async Task<(string Username, string Password)> GetCredentialsAsync(string path)
    {
        using JsonDocument answer = await SendAsync(HttpMethod.Get, path).ConfigureAwait(false);
        JsonElement data = Data(answer);
        return (Text(Property(data, "username")), Text(Property(data, "password")));
    }

    private async Task<JsonDocument> SendAsync(HttpMethod method, string path, string? body = null)
    {
        using HttpRequestMessage request = new(method, new Uri(_server, $"v1/{path}"));
        // An empty token is left to the server, which refuses it with a message of its own.
        request.Headers.Add("X-Vault-Token", _token);
        // Asked for by Vault Agent and Proxy if they are set up against request forgery
        request.Headers.Add("X-Vault-Request", "true");
        if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        using HttpResponseMessage response = await _http.SendAsync(request).ConfigureAwait(false);
        string text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new VaultOpenbaoApiException(response.StatusCode, ErrorText(response, text));
        // A page of a proxy or an answer without content is not JSON; the text may hold a secret, so it is not shown.
        try
        {
            return JsonDocument.Parse(text);
        }
        catch (JsonException)
        {
            throw new VaultOpenbaoApiException(response.StatusCode, $"The answer of the server to {method} v1/{path} is not valid JSON");
        }
    }

    private string ErrorText(HttpResponseMessage response, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}".TrimEnd();
        return _token.Length == 0 ? text : text.Replace(_token, "***", StringComparison.Ordinal);
    }

    private static JsonElement Data(JsonDocument answer) => Property(answer.RootElement, "data");

    private static JsonElement Property(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out JsonElement value)
            ? value
            : throw new KeyNotFoundException($"The given key '{name}' was not present in the answer of the server.");

    // Numbers and logical values can be stored in a key/value engine too.
    private static string Text(JsonElement value) => value.ToString();

    /// <summary>Mounts and secrets can be nested, so slashes separate the parts and everything else belongs to a name.</summary>
    private static string Escape(string path) => string.Join('/', path.Trim('/').Split('/').Select(Uri.EscapeDataString));
}
