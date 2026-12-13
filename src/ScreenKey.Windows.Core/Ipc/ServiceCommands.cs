using System.Text.Json;
using System.Text.Json.Serialization;

namespace ScreenKey.Windows.Core.Ipc;

public enum ServiceCommandKind
{
    GetStatus = 0,
    Unlock = 2,
    UpdatePolicy = 3,
    ReplaceKeyholder = 4,
    ApplyHardening = 5,
    /// <summary>Verify authenticator code and grant a short-lived uninstall/stop authorization.</summary>
    AuthorizeUninstall = 6,
    /// <summary>Query whether uninstall/stop is currently authorized.</summary>
    QueryUninstallAuth = 7,
    /// <summary>Request controlled service stop only if uninstall auth is valid.</summary>
    RequestAuthorizedStop = 8
}

public sealed class ServiceRequest
{
    [JsonPropertyName("kind")]
    public ServiceCommandKind Kind { get; set; }

    [JsonPropertyName("unlockCode")]
    public string? UnlockCode { get; set; }

    [JsonPropertyName("policyJson")]
    public string? PolicyJson { get; set; }
}

public sealed class ServiceResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("error")]
    public string? Error { get; set; }

    [JsonPropertyName("locked")]
    public bool Locked { get; set; }

    [JsonPropertyName("lockTime")]
    public string? LockTime { get; set; }

    [JsonPropertyName("accessMode")]
    public string? AccessMode { get; set; }

    [JsonPropertyName("uninstallAuthorized")]
    public bool UninstallAuthorized { get; set; }

    [JsonPropertyName("uninstallAuthorizedUntilUtc")]
    public string? UninstallAuthorizedUntilUtc { get; set; }

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };
}

public static class ServicePipeNames
{
    public const string Default = "ScreenKey.Windows.Service.Command";
}
