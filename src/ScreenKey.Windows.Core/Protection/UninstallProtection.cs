using ScreenKey.Windows.Core.Policy;

namespace ScreenKey.Windows.Core.Protection;

/// <summary>
/// Short-lived authorization after authenticator code verify, required to uninstall the app
/// or stop/remove the Windows service. Enforced by the service IPC surface; UI cannot bypass.
/// </summary>
public static class UninstallProtection
{
    public static readonly TimeSpan AuthTtl = TimeSpan.FromMinutes(10);

    public static bool IsAuthorized(LockPolicy policy, DateTimeOffset? utcNow = null)
    {
        var now = utcNow ?? DateTimeOffset.UtcNow;
        return policy.UninstallAuthorizedUntilUtc is { } until && until > now;
    }

    public static void Grant(LockPolicy policy, DateTimeOffset? utcNow = null)
    {
        var now = utcNow ?? DateTimeOffset.UtcNow;
        policy.UninstallAuthorizedUntilUtc = now.Add(AuthTtl);
    }

    public static void Clear(LockPolicy policy) =>
        policy.UninstallAuthorizedUntilUtc = null;
}
