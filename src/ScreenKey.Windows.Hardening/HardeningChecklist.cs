using ScreenKey.Windows.Core.Policy;
using ScreenKey.Windows.Core.Protection;
using System.Diagnostics;
using System.Text;

namespace ScreenKey.Windows.Hardening;

public enum HardeningStatusKind
{
    Pass,
    Warn,
    Fail,
    Unknown
}

public sealed class HardeningItem
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required HardeningStatusKind Status { get; init; }
    public string? Guidance { get; init; }
    public bool IsApplied => Status == HardeningStatusKind.Pass;
    public string StatusLabel => Status switch
    {
        HardeningStatusKind.Pass => "Applied",
        HardeningStatusKind.Fail => "Not OK",
        HardeningStatusKind.Warn => "Not yet",
        _ => "Unknown"
    };
}

public sealed class HardeningChecklist
{
    private HardeningStatusKind? _bitLockerCache;
    private DateTime _bitLockerCacheAt;

    public IReadOnlyList<HardeningItem> Evaluate(LockPolicy policy, bool refreshBitLocker = false)
    {
        return new[]
        {
            Item("service", "ScreenKey Windows service",
                "Background service for the 22:00 lock and uninstall protection.",
                policy.Hardening.ServiceProtectedAck ? HardeningStatusKind.Pass : HardeningStatusKind.Warn,
                policy.Hardening.ServiceProtectedAck ? "Marked as set up." : "Optional: install the service, then mark as done."),

            Item("uninstall", "Uninstall / service-stop protection",
                "Removing ScreenKey Windows or stopping its service needs the authenticator code.",
                UninstallStatus(policy),
                UninstallGuidance(policy)),

            Item("bitlocker", "BitLocker disk encryption",
                "Encrypts the drive so another OS or removed disk cannot read your files easily.",
                GetBitLockerStatus(refreshBitLocker),
                BitLockerGuidance(GetBitLockerStatus(false))),

            Item("bitlocker-escrow", "BitLocker recovery key with keyholder",
                "Recovery key stored only with your keyholder, not locally.",
                policy.Hardening.BitLockerRecoveryEscrowed ? HardeningStatusKind.Pass : HardeningStatusKind.Warn,
                policy.Hardening.BitLockerRecoveryEscrowed ? "Marked as sent to keyholder." : "Optional — mark when you have done this."),

            Item("uefi", "UEFI / BIOS admin password",
                "Stops easy changes to boot settings in firmware.",
                policy.Hardening.UefiPasswordEscrowed ? HardeningStatusKind.Pass : HardeningStatusKind.Warn,
                policy.Hardening.UefiPasswordEscrowed ? "Marked as set + keyholder has it." : "Optional — set in BIOS, then mark done."),

            Item("usb-boot", "USB / alternate boot disabled",
                "Harder to boot from a USB stick to bypass the lock.",
                policy.Hardening.UsbBootDisabledAck ? HardeningStatusKind.Pass : HardeningStatusKind.Warn,
                policy.Hardening.UsbBootDisabledAck ? "Marked as disabled in firmware." : "Optional — change in BIOS, then mark done."),

            Item("bcd", "BCD recovery menus",
                "Makes Windows advanced boot / recovery menus harder to open.",
                policy.Hardening.BcdHardeningApplied ? HardeningStatusKind.Pass : HardeningStatusKind.Warn,
                policy.Hardening.BcdHardeningApplied ? "Applied (or marked done)." : "Optional — needs Administrator (UAC Yes)."),
        };
    }

    private static HardeningItem Item(string id, string title, string description, HardeningStatusKind status, string guidance) =>
        new()
        {
            Id = id,
            Title = title,
            Description = description,
            Status = status,
            Guidance = guidance
        };

    private static HardeningStatusKind UninstallStatus(LockPolicy policy)
    {
        // Fully on only when authenticator exists (otherwise there is nothing to gate uninstall with).
        if (policy.Hardening.UninstallProtectionAck
            && !string.IsNullOrEmpty(policy.UnlockCodeHash)
            && policy.SetupComplete)
            return HardeningStatusKind.Pass;
        return HardeningStatusKind.Warn;
    }

    private static string UninstallGuidance(LockPolicy policy)
    {
        if (UninstallProtection.IsAuthorized(policy))
            return "Temporarily authorized for uninstall/stop (code was entered).";
        if (string.IsNullOrEmpty(policy.UnlockCodeHash))
            return "Not fully on yet: finish Setup and send the authenticator code once. Acknowledge alone is not enough.";
        if (!policy.SetupComplete)
            return "Authenticator exists, but Setup is not marked complete — finish the wizard.";
        if (policy.Hardening.UninstallProtectionAck)
            return "Ready — marked applied when setup + code are done.";
        return "Click Acknowledge, or it turns Applied automatically when setup finishes with a code.";
    }

    private static string BitLockerGuidance(HardeningStatusKind status) => status switch
    {
        HardeningStatusKind.Pass => "BitLocker is on in Windows. Good.",
        HardeningStatusKind.Fail => "BitLocker is off in Windows. Optional: Settings → Privacy & security → Device encryption / BitLocker. ScreenKey Windows cannot turn it on for you.",
        _ => "Could not read BitLocker status quickly. Optional Windows feature — not required for the 22:00 lock."
    };

    public Task<(bool Ok, string Message)> ApplyBcdHardeningAsync() =>
        Task.Run(() => ApplyBcdHardening());

    public (bool Ok, string Message) ApplyBcdHardening()
    {
        var script = """
            @echo off
            bcdedit /set {bootmgr} displaybootmenu no
            if errorlevel 1 exit /b 1
            bcdedit /set {current} bootstatuspolicy IgnoreAllFailures
            if errorlevel 1 exit /b 1
            exit /b 0
            """;
        return RunElevatedCmd(
            script,
            "BCD hardening applied.",
            manualHint: """
                Windows asked for Administrator and it was denied or cancelled — that is required for BCD changes.
                Option A: Try again and choose Yes on the UAC prompt.
                Option B: Open Command Prompt as Administrator and run:
                  bcdedit /set {bootmgr} displaybootmenu no
                  bcdedit /set {current} bootstatuspolicy IgnoreAllFailures
                Then use “Mark BCD as done” in ScreenKey Windows.
                """);
    }

    public (bool Ok, string Message) RevertBcdHardening()
    {
        var script = """
            @echo off
            bcdedit /set {bootmgr} displaybootmenu yes
            bcdedit /deletevalue {current} bootstatuspolicy
            exit /b 0
            """;
        return RunElevatedCmd(script, "BCD hardening reverted.",
            manualHint: "Approve UAC or run the reverse bcdedit commands in an admin CMD.");
    }

    public string BuildBitLockerRecoveryExportHint() =>
        "While unlocked: run `manage-bde -protectors -get C:` as admin, then blind-send only the recovery password via ScreenKey Windows once.";

    private HardeningStatusKind GetBitLockerStatus(bool forceRefresh)
    {
        if (!forceRefresh && _bitLockerCache is { } cached && DateTime.UtcNow - _bitLockerCacheAt < TimeSpan.FromMinutes(2))
            return cached;

        // Do not block UI for long — short timeout; Unknown is fine.
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "manage-bde.exe",
                Arguments = "-status C:",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p is null)
            {
                _bitLockerCache = HardeningStatusKind.Unknown;
            }
            else if (!p.WaitForExit(1500))
            {
                try { p.Kill(true); } catch { /* ignore */ }
                _bitLockerCache = HardeningStatusKind.Unknown;
            }
            else
            {
                var output = p.StandardOutput.ReadToEnd();
                if (output.Contains("Protection On", StringComparison.OrdinalIgnoreCase))
                    _bitLockerCache = HardeningStatusKind.Pass;
                else if (output.Contains("Protection Off", StringComparison.OrdinalIgnoreCase))
                    _bitLockerCache = HardeningStatusKind.Fail;
                else
                    _bitLockerCache = HardeningStatusKind.Unknown;
            }
        }
        catch
        {
            _bitLockerCache = HardeningStatusKind.Unknown;
        }

        _bitLockerCacheAt = DateTime.UtcNow;
        return _bitLockerCache ?? HardeningStatusKind.Unknown;
    }

    private static (bool Ok, string Message) RunElevatedCmd(string batchScript, string successMessage, string? manualHint = null)
    {
        string? tempBat = null;
        try
        {
            tempBat = Path.Combine(Path.GetTempPath(), "pclock-bcd-" + Guid.NewGuid().ToString("N") + ".cmd");
            File.WriteAllText(tempBat, batchScript, Encoding.ASCII);

            var psi = new ProcessStartInfo
            {
                FileName = tempBat,
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetTempPath()
            };

            using var p = Process.Start(psi);
            if (p is null)
                return (false, FormatAdminFail("Could not start elevated process.", manualHint));

            p.WaitForExit(120_000);
            if (p.ExitCode == 0)
                return (true, successMessage);

            return (false, FormatAdminFail(
                $"Elevated command exited with code {p.ExitCode}. Admin rights are required for bcdedit.",
                manualHint));
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (false, FormatAdminFail(
                "Administrator approval was cancelled (UAC). BCD changes need admin.",
                manualHint));
        }
        catch (Exception ex)
        {
            return (false, FormatAdminFail(ex.Message, manualHint));
        }
        finally
        {
            if (tempBat is not null)
            {
                try { File.Delete(tempBat); } catch { /* ignore */ }
            }
        }
    }

    private static string FormatAdminFail(string head, string? manualHint) =>
        string.IsNullOrWhiteSpace(manualHint) ? head : head + Environment.NewLine + Environment.NewLine + manualHint.Trim();
}
