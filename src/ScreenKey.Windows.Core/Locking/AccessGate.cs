using ScreenKey.Windows.Core.Policy;

namespace ScreenKey.Windows.Core.Locking;

/// <summary>
/// While locked: only code entry and shutdown are allowed in the UI.
/// Policy mutations, uninstall, and service stop/removal require a verified authenticator code.
/// </summary>
public sealed class AccessGate
{
    private readonly LockStateMachine _machine;
    private readonly PolicyStore _store;

    public AccessGate(LockStateMachine machine, PolicyStore store)
    {
        _machine = machine;
        _store = store;
    }

    public bool IsLocked(DateTime? localNow = null)
    {
        var now = localNow ?? DateTime.Now;
        return _machine.Evaluate(now) == LockState.Locked;
    }

    public AccessDecision EnsureCanViewFullUi(DateTime? localNow = null) =>
        IsLocked(localNow)
            ? AccessDecision.Denied("Lock active: enter the unlock code or shut down. Nothing else is available.")
            : AccessDecision.Allow();

    public AccessDecision EnsureCanMutatePolicy(DateTime? localNow = null) =>
        IsLocked(localNow)
            ? AccessDecision.Denied("Lock active: enter a valid unlock code before changing any settings.")
            : AccessDecision.Allow();

    public AccessDecision EnsureCanEnterCode(DateTime? localNow = null) =>
        AccessDecision.Allow();

    public AccessDecision EnsureCanShutdown(DateTime? localNow = null) =>
        AccessDecision.Allow();

    /// <summary>Uninstall / service stop / removal always needs code when setup is armed — even if currently unlocked.</summary>
    public AccessDecision EnsureCanUninstallOrRemoveService(bool codeVerifiedThisSession)
    {
        var policy = _store.Load();
        if (!policy.SetupComplete || string.IsNullOrEmpty(policy.UnlockCodeHash))
            return AccessDecision.Allow(); // not armed yet

        if (!codeVerifiedThisSession)
            return AccessDecision.Denied("Authenticator code required to uninstall ScreenKey Windows or stop/remove its service.");

        return AccessDecision.Allow();
    }
}

public readonly record struct AccessDecision(bool Allowed, string? Reason)
{
    public static AccessDecision Allow() => new(true, null);
    public static AccessDecision Denied(string reason) => new(false, reason);
}
