using ScreenKey.Windows.Core.Code;
using ScreenKey.Windows.Core.Locking;
using ScreenKey.Windows.Core.Policy;
using ScreenKey.Windows.Core.Protection;

namespace ScreenKey.Windows.Core.Tests;

public class AccessGateTests
{
    [Fact]
    public void Locks_after_2200_until_code()
    {
        var path = Path.Combine(Path.GetTempPath(), "pclock-test-" + Guid.NewGuid() + ".json");
        try
        {
            var store = new PolicyStore(path);
            var today = DateOnly.FromDateTime(DateTime.Today);
            var policy = new LockPolicy
            {
                SetupComplete = true,
                SetupCompletedOn = today,
                UnlockCodeHash = "x",
                UnlockCodeSalt = "y"
            };
            store.Save(policy);

            var machine = new LockStateMachine(store);
            var gate = new AccessGate(machine, store);

            var before = DateTime.Today.AddHours(21).AddMinutes(30);
            Assert.False(gate.IsLocked(before));
            Assert.True(gate.EnsureCanViewFullUi(before).Allowed);

            var after = DateTime.Today.AddHours(22).AddMinutes(5);
            Assert.True(gate.IsLocked(after));
            Assert.False(gate.EnsureCanMutatePolicy(after).Allowed);
            Assert.True(gate.EnsureCanEnterCode(after).Allowed);
            Assert.True(gate.EnsureCanShutdown(after).Allowed);

            machine.MarkUnlockedWithCode(after);
            policy.UnlockedForLockDate = machine.UnlockedForLockDate;
            store.Save(policy);
            machine.LoadPersistedUnlock(policy);
            Assert.False(gate.IsLocked(after.AddMinutes(30)));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Overnight_stays_locked_without_code()
    {
        var path = Path.Combine(Path.GetTempPath(), "pclock-test-" + Guid.NewGuid() + ".json");
        try
        {
            var store = new PolicyStore(path);
            var today = DateOnly.FromDateTime(DateTime.Today);
            store.Save(new LockPolicy
            {
                SetupComplete = true,
                SetupCompletedOn = today.AddDays(-3),
                UnlockCodeHash = "x",
                UnlockCodeSalt = "y"
            });
            var gate = new AccessGate(new LockStateMachine(store), store);
            var morning = DateTime.Today.AddHours(9);
            Assert.True(gate.IsLocked(morning));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Uninstall_requires_code_when_armed()
    {
        var path = Path.Combine(Path.GetTempPath(), "pclock-test-" + Guid.NewGuid() + ".json");
        try
        {
            var store = new PolicyStore(path);
            store.Save(new LockPolicy { SetupComplete = true, UnlockCodeHash = "h", UnlockCodeSalt = "s" });
            var gate = new AccessGate(new LockStateMachine(store), store);
            Assert.False(gate.EnsureCanUninstallOrRemoveService(codeVerifiedThisSession: false).Allowed);
            Assert.True(gate.EnsureCanUninstallOrRemoveService(codeVerifiedThisSession: true).Allowed);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Uninstall_protection_grant_expires()
    {
        var policy = new LockPolicy();
        var now = DateTimeOffset.Parse("2026-12-11T20:00:00Z");
        UninstallProtection.Grant(policy, now);
        Assert.True(UninstallProtection.IsAuthorized(policy, now.AddMinutes(1)));
        Assert.False(UninstallProtection.IsAuthorized(policy, now.AddMinutes(11)));
    }

    [Fact]
    public void Hash_verify_roundtrip()
    {
        var auth = new CodeAuthority(new RelayClient());
        var code = auth.GenerateCode();
        var (hash, salt) = auth.HashCode(code);
        Assert.True(auth.Verify(code, hash, salt));
        Assert.False(auth.Verify(code + "x", hash, salt));
    }
}
