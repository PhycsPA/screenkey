# ScreenKey — Research

Windows-only. Defensive / limits documentation. No exploit procedures.

## Delivery channel comparison

Criteria: programmatic send; user copy never created or reliably erased; encryption and/or no readable copy in the user’s account; low-salience message for a blind keyholder; ToS-safe automation.

| Channel | Programmatic | User copy | Privacy | Blind | Verdict |
| --- | --- | --- | --- | --- | --- |
| **Discord bot DM** | Official Bot API | **None in user’s account** (bot authors the DM) | Not E2EE. If bot token is on the locked PC, user can re-read bot DM history | Neutral bot notice + opaque string | **Primary** — token must live only on the delivery relay |
| WhatsApp Cloud API | Business-only | None on personal WA if from business number | API sees plaintext | Possible | **Reject v1** — Meta Business / templates / personal-use ToS mismatch |
| SMS (Twilio) | Excellent | None on user’s phone | Not E2EE; redact Message body or user can `GET` logs with local creds | Can look like OTP | **Secondary** via same relay later |
| Email | SMTP/Graph | Sent Items wipe ≠ server retention | Optional S/MIME/PGP | Easy | **Deprioritized** |
| Signal | No official public API | — | E2EE | — | **Reject v1** |
| Telegram bot | Official API | None if bot sends | Not E2EE | Similar to Discord | Viable alternate |

**Recommendation:** Discord bot DM through `ScreenKey.Relay`. Bot token never on the bedtime-locked PC.

## Lock clock (enforcement)

- Fixed **22:00** local every day after setup.
- Unlock = authenticator code only (until next 22:00).
- Authenticator sent **once** at setup — never on each lock.
- **No forced shutdown**; shutdown is a lock-screen option the user chooses.
- Uninstall / service stop require the same code via `UninstallProtection` (short-lived auth).

## Sleep-schedule engine (planning only; does not drive 22:00 lock)

### Bounds

| Field | Range |
| --- | --- |
| Goal bedtime | ≥ 19:00, ≤ 24:00 (midnight) |
| Goal wake | 02:00–10:00 |
| Current bedtime | ≥ 19:00, ≤ 01:00 next day |
| Current wake | ≥ 10:00, ≤ 14:00 |
| Sleep window | 5–12 hours per pair |

Times use schedule minutes (post-midnight bedtime as 24:00+).

### Transition duration — two modes

Both modes feed the **same** quadratic ease-out curve. Only `N` (total days on the curve) differs.

#### Automatic mode (default)

```text
maxGapMin = max(|bedGap|, |wakeGap|)
weeks = clamp(ceil(maxGapMin / 75), 2, 8)
N = weeks * 7
```

ScreenKey calculates duration from the gap: ~75 minutes of max-gap per week, at least 2 weeks, at most 8.

#### Manual mode

User sets a specific length in **weeks** (allowed **1–12**) or **days** (allowed **7–84**). Engine converts to `N` days:

```text
N = manualWeeks * 7   // or manualDays directly
```

UI shows the automatic suggestion alongside the manual picker so the user can accept auto or override.

### Curve (both modes)

```text
t = d / N
easeOut(t) = 1 - (1 - t)^2
lockBed(d)  = round5(lerp(currentBed, goalBed, easeOut(t)))
lockWake(d) = round5(lerp(currentWake, goalWake, easeOut(t)))
```

Front-loaded: larger nightly shifts early, smaller later. After day `N`, times stick at the goal until a new transition starts.

Service uses **today’s** `lockBed` / `lockWake` only — never raw goal alone while a transition is active.

### Schedule transition graph (UI)

Shown on the Schedule screen (and setup schedule step preview):

- **X-axis:** entire transition duration (`N` days / weeks from auto or manual mode).
- **Curves:** projected bedtime and wake over time. Underlying values are **discrete per day**; the graph **smoothly interpolates** between daily steps for readability (catmull-rom / polyline with tension), not fractional intra-day lock times.
- **Horizontal lines:** goal bedtime; current (start) bedtime.
- **Vertical “now” line:** today’s day index on the curve so progress is obvious at a glance.

## Honest enforcement ceiling

| Layer | Stops | Still bypasses |
| --- | --- | --- |
| Secure desktop / app | Casual quit | Admin kill, Safe Mode, boot media |
| Signed driver + protected service | Easy kill/uninstall | Unsigned boot, determined admin |
| BCD + UEFI admin password (blind-sent) | Casual Safe Mode / USB | Case open, CMOS, OEM |
| BitLocker; recovery key blind-sent | Drive pull / other OS | Second key copy; advanced physical |
| Secure Boot customization | Unauthorized loaders | Consumer-hard; BitLocker reseal |
| AMT / vPro | OS-independent mgmt | Rare HW; AMT creds are a bypass |

Do not claim “literally zero bypasses.”

## UI access control while locked

Hard rule: from tonight’s derived bedtime until wake unlock (or valid code), the user may **only** see:

- the transition schedule graph (read-only), and
- the unlock code entry field.

No schedule edits, keyholder changes, settings, or hardening — even if someone navigates or spawns a second app instance. The Windows service rejects policy mutations while locked unless unlock has succeeded; the UI mirrors that gate.

## Discord encryption note

Discord DMs are not E2EE. User non-retrieval comes from relay-held bot token + hash-only local storage.
