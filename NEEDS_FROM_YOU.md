# What you must do when you return

The account API is **not deployed**. This machine has no Fly or Render login. Render is the path with no credit card.

## 1. Deploy on Render (no card)

Sign up at https://render.com (email only). Connect a Git host, or use the Render dashboard and point it at this folder once the project is in Git. `render.yaml` is already set to the free plan.

Free-tier behavior:

- No credit card.
- Public `https://….onrender.com` URL, reachable from another city.
- The service sleeps after 15 minutes with no requests. The next request waits about a minute while it wakes.
- 750 free hours per month. One service that sleeps most of the time stays inside that. Keeping it awake all month uses almost the whole allowance.
- The SQLite file is deleted every time the service sleeps or restarts. The PC–phone link code does not survive that. A paid disk, or a rewrite onto Cloudflare D1, is what keeps the account.

## Always-on alternative (needs a card)

Fly.io stays on only with a card on file. One small machine is about $2 of a $5 monthly credit. Without a card, Fly stops the machine after 5 minutes. Going over $5 bills the whole month.

```powershell
fly auth login
cd "C:\Projects aeneas\ScreenKey"
fly launch --copy-config --yes
fly volumes create screenkey_data --region fra --size 1
fly deploy
```

The volume is what keeps SQLite across restarts.

## 2. Point both apps at that URL

- PC: saved in `%LocalAppData%\ScreenKey\policy.json` as `accountApiUrl` (default placeholder `https://screenkey-account.fly.dev`).
- Android: `BuildConfig.ACCOUNT_API` in `android/app/build.gradle.kts`. Change the string and rebuild.

## 3. Android build

Android Studio (SDK) is not on this PC, so the Gradle project was not compiled here. Open `ScreenKey\android` in Android Studio and run it. Turn on the ScreenKey accessibility service for per-app timing.

## 4. Discord bot (unchanged from ScreenKey Windows)

Sending the authenticator still needs `DISCORD_BOT_TOKEN` on the local delivery relay. That is separate from the account API.
