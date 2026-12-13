using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls(builder.Configuration["Urls"] ?? "http://127.0.0.1:5088");
builder.Services.AddHttpClient("discord");

var app = builder.Build();

var apiKey = Environment.GetEnvironmentVariable("RELAY_API_KEY")
             ?? builder.Configuration["Relay:ApiKey"];
var botToken = Environment.GetEnvironmentVariable("DISCORD_BOT_TOKEN")
               ?? builder.Configuration["Discord:BotToken"];

var rate = new ConcurrentDictionary<string, DateTimeOffset>();

app.MapGet("/", () => Results.Text("ScreenKey delivery relay"));

app.MapPost("/v1/deliver", async (DeliverRequest body, IHttpClientFactory httpFactory, HttpRequest http) =>
{
    if (!string.IsNullOrEmpty(apiKey))
    {
        if (!http.Headers.TryGetValue("X-Api-Key", out var provided) || provided != apiKey)
            return Results.Json(new DeliverAck(false, "Unauthorized"), statusCode: 401);
    }

    if (string.IsNullOrWhiteSpace(body.KeyholderDiscordId) || string.IsNullOrWhiteSpace(body.Message))
        return Results.Json(new DeliverAck(false, "keyholderDiscordId and message are required"), statusCode: 400);

    if (string.IsNullOrWhiteSpace(botToken))
        return Results.Json(new DeliverAck(false, "DISCORD_BOT_TOKEN not configured on relay"), statusCode: 503);

    var now = DateTimeOffset.UtcNow;
    if (rate.TryGetValue(body.KeyholderDiscordId, out var last) && now - last < TimeSpan.FromSeconds(10))
        return Results.Json(new DeliverAck(false, "Rate limited"), statusCode: 429);
    rate[body.KeyholderDiscordId] = now;

    var client = httpFactory.CreateClient("discord");
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bot", botToken);

    // Open (or reuse) DM channel
    using var dmResp = await client.PostAsJsonAsync(
        "https://discord.com/api/v10/users/@me/channels",
        new { recipient_id = body.KeyholderDiscordId });
    if (!dmResp.IsSuccessStatusCode)
    {
        var err = await dmResp.Content.ReadAsStringAsync();
        return Results.Json(new DeliverAck(false, $"Discord DM open failed: {err}"), statusCode: 502);
    }

    var dm = await dmResp.Content.ReadFromJsonAsync<DiscordChannel>();
    if (dm?.Id is null)
        return Results.Json(new DeliverAck(false, "Discord DM channel missing id"), statusCode: 502);

    // Low-salience body: opaque notice + code. Never log plaintext.
    var content = $"ScreenKey notice\n{body.Message}";
    using var msgResp = await client.PostAsJsonAsync(
        $"https://discord.com/api/v10/channels/{dm.Id}/messages",
        new { content });

    // Zeroize local copy of content reference where possible
    content = new string('\0', content.Length);

    if (!msgResp.IsSuccessStatusCode)
    {
        var err = await msgResp.Content.ReadAsStringAsync();
        return Results.Json(new DeliverAck(false, $"Discord send failed: {err}"), statusCode: 502);
    }

    // Ack only — never echo message
    return Results.Json(new DeliverAck(true, null));
});

app.Run();

internal sealed record DeliverRequest(
    [property: JsonPropertyName("keyholderDiscordId")] string KeyholderDiscordId,
    [property: JsonPropertyName("message")] string Message);

internal sealed record DeliverAck(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("error")] string? Error);

internal sealed class DiscordChannel
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }
}
