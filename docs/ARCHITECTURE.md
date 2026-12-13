# ScreenKey — Architecture

## Lock model (current)

1. **One-time setup** (any time): choose Discord keyholder → send authenticator **once** via delivery relay → store hash only.
2. **Every day at 22:00** local: enter `LockState.Locked`. Does **not** shut down the PC.
3. **While locked:** UI allows only **code entry** or **user-initiated Shut down**. No settings, no schedule edits, window close blocked.
4. **Valid code:** unlocked until the **next** 22:00 (persisted across reboot via `UnlockedForLockDate`).
5. **No** nightly code resend. **No** forced shutdown.

Planning schedule / transition graph (if present) does **not** drive the lock clock.

## Components

```
ScreenKey.Windows ──► ScreenKey.Windows.Core ──► LockStateMachine (22:00 fixed)
     │              ├── CodeAuthority (one-time blind send)
     │              ├── AccessGate (locked → code|shutdown only)
     │              ├── UninstallProtection (code → 10 min auth token)
     │              └── PolicyStore
     └── ScreenKey.Windows.Hardening
ScreenKey.Windows.Service ──► same Core; IPC AuthorizeUninstall / RequestAuthorizedStop
ScreenKey.Relay ──► Discord bot DM (setup only)
```

## Uninstall / service-stop protection

When setup is armed (hash present):

| Path | Enforcement |
| --- | --- |
| In-app / Hardening “Authorize uninstall with code” | Verifies authenticator → sets `UninstallAuthorizedUntilUtc` (~10 minutes) |
| Service IPC `AuthorizeUninstall` | Same verify + grant |
| Service IPC `RequestAuthorizedStop` | Refuses unless authorization valid |
| Casual `sc stop` / Settings uninstall | Friction: service keeps running without auth; checklist documents that admin+recovery can still win |
| UI hide-only | **Not sufficient** — gate lives in Core + service |

Hardening checklist includes **Uninstall / service-stop protection**.

## Honest limits

Physical access, Safe Mode, firmware reset, and a determined admin can still remove software. ScreenKey maximizes friction; it does not claim absolute non-removability.
