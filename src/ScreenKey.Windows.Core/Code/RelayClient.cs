using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace ScreenKey.Windows.Core.Code;

public sealed class RelayClient
{
    private readonly HttpClient _http;

    public RelayClient(HttpClient? http = null) => _http = http ?? new HttpClient();

    public string BaseUrl { get; set; } = "http://127.0.0.1:5088";
    public string? ApiKey { get; set; }

    public async Task<(bool Ok, string? Error)> DeliverAsync(
        string keyholderDiscordId,
        string plaintextCode,
        CancellationToken cancellationToken = default)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl.TrimEnd('/')}/v1/deliver");
        if (!string.IsNullOrWhiteSpace(ApiKey))
            req.Headers.TryAddWithoutValidation("X-Api-Key", ApiKey);

        req.Content = JsonContent.Create(new DeliverRequest
        {
            KeyholderDiscordId = keyholderDiscordId,
            Message = plaintextCode
        });

        try
        {
            using var resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var body = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return (false, $"Relay HTTP {(int)resp.StatusCode}: {body}");
            }

            var ack = await resp.Content.ReadFromJsonAsync<DeliverAck>(cancellationToken: cancellationToken)
                      .ConfigureAwait(false);
            if (ack is null || !ack.Ok)
                return (false, ack?.Error ?? "Relay returned unsuccessful ack");

            // Contract: relay must not echo plaintext. Ignore any unexpected fields.
            return (true, null);
        }
        catch (HttpRequestException ex)
        {
            return (false,
                "Cannot reach the delivery relay at " + BaseUrl +
                ". Start ScreenKey Windows.Relay first (Discord bot). Details: " + ex.Message);
        }
        catch (TaskCanceledException)
        {
            return (false, "Delivery timed out contacting the relay at " + BaseUrl);
        }
        catch (Exception ex)
        {
            return (false, "Delivery failed: " + ex.Message);
        }
    }

    private sealed class DeliverRequest
    {
        [JsonPropertyName("keyholderDiscordId")]
        public string KeyholderDiscordId { get; set; } = "";

        [JsonPropertyName("message")]
        public string Message { get; set; } = "";
    }

    private sealed class DeliverAck
    {
        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("error")]
        public string? Error { get; set; }
    }
}
