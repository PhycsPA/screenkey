using ScreenKey.Windows.Core.Locking;

namespace ScreenKey.Windows.Core.Policy;

/// <summary>
/// Policy persistence that blocks mutations while the lock window is active.
/// </summary>
public sealed class GuardedPolicyStore
{
    private readonly PolicyStore _inner;
    private readonly AccessGate _gate;

    public GuardedPolicyStore(PolicyStore inner, AccessGate gate)
    {
        _inner = inner;
        _gate = gate;
    }

    public string FilePath => _inner.FilePath;

    public LockPolicy Load() => _inner.Load();

    public void Save(LockPolicy policy, DateTime? localNow = null)
    {
        var decision = _gate.EnsureCanMutatePolicy(localNow);
        if (!decision.Allowed)
            throw new InvalidOperationException(decision.Reason);

        // While unlocked, allow full save. Generation counter helps the service detect stale/forged writes.
        _inner.Save(policy);
    }

    /// <summary>
    /// Persist unlock hash after blind delivery — only when unlocked (setup / replace keyholder).
    /// </summary>
    public void SaveAfterUnlockCodeDelivery(LockPolicy policy, DateTime? localNow = null) =>
        Save(policy, localNow);
}

