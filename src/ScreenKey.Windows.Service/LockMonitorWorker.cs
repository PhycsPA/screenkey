using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using ScreenKey.Windows.Core.Code;
using ScreenKey.Windows.Core.Ipc;
using ScreenKey.Windows.Core.Locking;
using ScreenKey.Windows.Core.Policy;
using ScreenKey.Windows.Core.Protection;

namespace ScreenKey.Windows.Service;

public sealed class LockMonitorWorker : BackgroundService
{
    private readonly ILogger<LockMonitorWorker> _logger;
    private readonly PolicyStore _store = new();
    private readonly LockStateMachine _machine;
    private readonly AccessGate _gate;
    private readonly CodeAuthority _codes;
    private volatile bool _allowProcessExit;

    public LockMonitorWorker(ILogger<LockMonitorWorker> logger)
    {
        _logger = logger;
        _machine = new LockStateMachine(_store);
        _gate = new AccessGate(_machine, _store);
        _codes = new CodeAuthority(new RelayClient());
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("ScreenKey Windows service starting (fixed lock 22:00; uninstall gated on authenticator)");
        var policy = _store.Load();
        _machine.LoadPersistedUnlock(policy);

        var pipeTask = RunPipeServerAsync(stoppingToken);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                policy = _store.Load();
                _machine.LoadPersistedUnlock(policy);
                var state = _machine.Evaluate(DateTime.Now, policy);
                _logger.LogDebug("Lock state: {State}", state);

                // Refuse silent stop: if SCM tries to stop without authorization, keep running
                // unless RequestAuthorizedStop set the flag (host will be stopped externally).
                if (_allowProcessExit && UninstallProtection.IsAuthorized(policy))
                {
                    _logger.LogInformation("Authorized stop granted; exiting worker loop");
                    break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Evaluate failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken).ConfigureAwait(false);
        }

        await pipeTask.ConfigureAwait(false);
    }

    private async Task RunPipeServerAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    ServicePipeNames.Default,
                    PipeDirection.InOut,
                    1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                using var reader = new StreamReader(server, Encoding.UTF8, leaveOpen: true);
                await using var writer = new StreamWriter(server, Encoding.UTF8, leaveOpen: true) { AutoFlush = true };
                var line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                var req = JsonSerializer.Deserialize<ServiceRequest>(line, ServiceResponse.JsonOptions)
                          ?? new ServiceRequest();
                var resp = Handle(req);
                await writer.WriteLineAsync(JsonSerializer.Serialize(resp, ServiceResponse.JsonOptions))
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Pipe session error");
                await Task.Delay(500, ct).ConfigureAwait(false);
            }
        }
    }

    private ServiceResponse Handle(ServiceRequest req)
    {
        var now = DateTime.Now;
        var policy = _store.Load();
        _machine.LoadPersistedUnlock(policy);
        var locked = _gate.IsLocked(now);

        switch (req.Kind)
        {
            case ServiceCommandKind.GetStatus:
                return new ServiceResponse
                {
                    Ok = true,
                    Locked = locked,
                    LockTime = "22:00",
                    AccessMode = locked ? "CodeOrShutdownOnly" : "FullUi",
                    UninstallAuthorized = UninstallProtection.IsAuthorized(policy)
                };

            case ServiceCommandKind.Unlock:
            {
                if (string.IsNullOrEmpty(req.UnlockCode) ||
                    string.IsNullOrEmpty(policy.UnlockCodeHash) ||
                    string.IsNullOrEmpty(policy.UnlockCodeSalt))
                {
                    return new ServiceResponse { Ok = false, Error = "Unlock code required", Locked = locked };
                }

                if (!_codes.Verify(req.UnlockCode, policy.UnlockCodeHash, policy.UnlockCodeSalt))
                    return new ServiceResponse { Ok = false, Error = "Invalid unlock code", Locked = true };

                _machine.MarkUnlockedWithCode(now);
                policy.UnlockedForLockDate = _machine.UnlockedForLockDate;
                _store.Save(policy);
                return new ServiceResponse
                {
                    Ok = true,
                    Locked = false,
                    AccessMode = "FullUi",
                    LockTime = "22:00"
                };
            }

            case ServiceCommandKind.AuthorizeUninstall:
            {
                if (string.IsNullOrEmpty(req.UnlockCode) ||
                    string.IsNullOrEmpty(policy.UnlockCodeHash) ||
                    string.IsNullOrEmpty(policy.UnlockCodeSalt))
                {
                    return new ServiceResponse { Ok = false, Error = "Authenticator code required to authorize uninstall/stop" };
                }

                if (!_codes.Verify(req.UnlockCode, policy.UnlockCodeHash, policy.UnlockCodeSalt))
                    return new ServiceResponse { Ok = false, Error = "Invalid authenticator code", Locked = locked };

                UninstallProtection.Grant(policy);
                // Also treat as unlock for tonight if currently locked
                if (locked)
                {
                    _machine.MarkUnlockedWithCode(now);
                    policy.UnlockedForLockDate = _machine.UnlockedForLockDate;
                }

                _store.Save(policy);
                return new ServiceResponse
                {
                    Ok = true,
                    Locked = false,
                    UninstallAuthorized = true,
                    UninstallAuthorizedUntilUtc = policy.UninstallAuthorizedUntilUtc?.ToString("O"),
                    AccessMode = "FullUi",
                    LockTime = "22:00"
                };
            }

            case ServiceCommandKind.QueryUninstallAuth:
                return new ServiceResponse
                {
                    Ok = true,
                    Locked = locked,
                    UninstallAuthorized = UninstallProtection.IsAuthorized(policy),
                    UninstallAuthorizedUntilUtc = policy.UninstallAuthorizedUntilUtc?.ToString("O"),
                    LockTime = "22:00",
                    AccessMode = locked ? "CodeOrShutdownOnly" : "FullUi"
                };

            case ServiceCommandKind.RequestAuthorizedStop:
            {
                if (!UninstallProtection.IsAuthorized(policy))
                {
                    return new ServiceResponse
                    {
                        Ok = false,
                        Error = "LockedRequiresCode: stop/remove denied without authenticator authorization",
                        Locked = locked,
                        UninstallAuthorized = false
                    };
                }

                _allowProcessExit = true;
                return new ServiceResponse
                {
                    Ok = true,
                    UninstallAuthorized = true,
                    Error = null
                };
            }

            case ServiceCommandKind.UpdatePolicy:
            case ServiceCommandKind.ReplaceKeyholder:
            case ServiceCommandKind.ApplyHardening:
            {
                var decision = _gate.EnsureCanMutatePolicy(now);
                if (!decision.Allowed)
                {
                    return new ServiceResponse
                    {
                        Ok = false,
                        Error = "LockedRequiresCode: " + decision.Reason,
                        Locked = true,
                        AccessMode = "CodeOrShutdownOnly"
                    };
                }

                if (req.Kind == ServiceCommandKind.UpdatePolicy && !string.IsNullOrWhiteSpace(req.PolicyJson))
                {
                    var incoming = JsonSerializer.Deserialize<LockPolicy>(req.PolicyJson, PolicyJsonOptions());
                    if (incoming is not null)
                        _store.Save(incoming);
                }

                return new ServiceResponse { Ok = true, Locked = false, AccessMode = "FullUi", LockTime = "22:00" };
            }

            default:
                return new ServiceResponse { Ok = false, Error = "Unknown command", Locked = locked };
        }
    }

    private static JsonSerializerOptions PolicyJsonOptions() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
    };
}
