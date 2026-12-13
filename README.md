# ScreenKey

Windows usage lock: one-time setup sends an authenticator to a Discord keyholder once. After that, ScreenKey restricts the PC every day at **22:00**. It does **not** shut the PC down. While locked you can only enter the code or shut down. Uninstall / service stop also require that same code.

## What you get

- **One-time setup** — keyholder + single authenticator send (never resent at lock time)
- **22:00 lock** — usage restricted; shutdown is optional and user-initiated only
- **Uninstall protection** — service-gated; authenticator required to authorize removal/stop
- **Hardening checklist** — BitLocker / UEFI / BCD / uninstall protection status
- **Discord relay** — bot token never on the locked PC

Honest limit: physical ownership, OEM recovery, or a determined admin can still bypass. Friction, not absolute.

## Solution layout

| Project | Role |
| --- | --- |
| `src/ScreenKey.Windows` | WPF setup / home / schedule / keyholder / hardening / lock screen |
| `src/ScreenKey.Windows.Service` | Windows worker that arms lock from today’s curve times |
| `src/ScreenKey.Windows.Schedule` | Sleep-schedule engine (bounds, auto/manual duration, ease-out) |
| `src/ScreenKey.Windows.Core` | Policy store, lock state, code authority (hash + relay client) |
| `src/ScreenKey.Windows.Hardening` | BCD / BitLocker / boot checklist helpers |
| `src/ScreenKey.Relay` | ASP.NET relay that DMs the keyholder; holds Discord bot token |
| `tests/*` | Unit tests |

Docs: [RESEARCH.md](RESEARCH.md), [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/DRIVER.md](docs/DRIVER.md).

## Build

```powershell
$dotnet = "$env:LOCALAPPDATA\Microsoft\dotnet\dotnet.exe"
cd "C:\Projects aeneas\ScreenKey"
& $dotnet build PCLock.sln
& $dotnet test PCLock.sln
```

## Quick start (dev)

1. Set `DISCORD_BOT_TOKEN` and optional `RELAY_API_KEY` for the relay.
2. Run `ScreenKey.Relay`, then `ScreenKey.Windows`.
3. Complete the wizard: goal/current schedule, duration mode, Discord keyholder, send unlock code, optional hardening.

The unlock code is never shown in the UI.

## While locked

Only **authenticator code entry** and **Shut down** are available. Closing the window is blocked. Settings and uninstall are blocked until the code verifies. The service refuses stop/uninstall authorization without that code.
