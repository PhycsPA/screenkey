# ScreenKey — Kernel driver path (design only)

Day-one enforcement is user-mode service + secure desktop + BCD/BitLocker guidance. A signed kernel driver is a **later** layer for stronger tamper resistance.

## Goals

- Resist casual service stop / process kill while a lock window is active.
- Optionally harden against some Safe Mode / early-boot bypasses when combined with Secure Boot.
- Never ship unsigned “test signing” as a production recommendation.

## Signing path

1. **Microsoft attestation signing** (Hardware Dev Center) for Windows 10/11 compatible drivers — preferred starting point for a small team.
2. **EV code signing certificate** + attestation for broader trust / enterprise scenarios.
3. Cost and org verification are required; document budget before writing driver code.

## Suggested responsibilities (when implemented)

- Watchdog that restarts the ScreenKey service if terminated during an active lock.
- Block unregistering the service / deleting protected binaries while locked (defense in depth; not absolute).
- Communicate lock-active state via a tightly scoped IOCTL from the service only.

## Out of scope for v1 code

- Writing the actual `.sys` sources in this repository milestone.
- Disabling PatchGuard or any OS integrity features.
- Exploit or bypass research beyond documenting honest limits in `RESEARCH.md`.

## Prerequisites checklist before coding the driver

- [ ] EV or attestation signing account ready
- [ ] Spec for IOCTL surface reviewed
- [ ] Service ACLs and protected install path already shipping
- [ ] Test plan on Hyper-V VMs with Secure Boot on/off
