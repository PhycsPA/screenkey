using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using ScreenKey.Windows.Core.Policy;
using ScreenKey.Windows.Schedule;

namespace ScreenKey.Windows.Core.Account;

public sealed class AccountClient
{
    public const string PlaceholderBaseUrl = "https://screenkey-account.fly.dev";
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(8) };

    public async Task<(bool Ok, string Message)> EnsureAccountAsync(LockPolicy policy, CancellationToken ct = default)
    {
        var baseUrl = string.IsNullOrWhiteSpace(policy.AccountApiUrl) ? PlaceholderBaseUrl : policy.AccountApiUrl.TrimEnd('/');
        policy.AccountApiUrl = baseUrl;
        try
        {
            if (string.IsNullOrEmpty(policy.AccountToken))
            {
                var created = await _http.PostAsJsonAsync($"{baseUrl}/v1/accounts", new { displayName = "ScreenKey Windows" }, ct);
                if (!created.IsSuccessStatusCode)
                    return (false, $"Account API {((int)created.StatusCode)} at {baseUrl}");
                var doc = await created.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
                policy.AccountId = doc.GetProperty("accountId").GetString();
                policy.AccountToken = doc.GetProperty("token").GetString();
                policy.AccountLinkCode = doc.GetProperty("linkCode").GetString();
            }

            using var req = new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}/health");
            using var health = await _http.SendAsync(req, ct);
            return health.IsSuccessStatusCode
                ? (true, $"Linked. Phone join code: {policy.AccountLinkCode}")
                : (false, "Account saved locally but health check failed.");
        }
        catch (Exception ex)
        {
            return (false, $"Cannot reach {baseUrl} yet ({ex.Message}). Placeholder until you deploy.");
        }
    }

    public async Task<TransitionPlan?> TryRemoteGraphAsync(LockPolicy policy, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(policy.AccountToken) || string.IsNullOrWhiteSpace(policy.AccountApiUrl))
            return null;
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"{policy.AccountApiUrl.TrimEnd('/')}/v1/accounts/me/graph");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", policy.AccountToken);
            using var resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;
            return null; // Local engine draws the graph; remote confirms the account is shared.
        }
        catch
        {
            return null;
        }
    }
}
