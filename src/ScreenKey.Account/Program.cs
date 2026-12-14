using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using ScreenKey.Windows.Schedule;

var builder = WebApplication.CreateBuilder(args);
var dbPath = Environment.GetEnvironmentVariable("SCREENKEY_DATA_PATH")
             ?? Path.Combine(builder.Environment.ContentRootPath, "data", "screenkey.db");
Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
var store = new AccountStore(dbPath);
builder.Services.AddSingleton(store);

var app = builder.Build();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-ScreenKey-FreeTier"] =
        "Disk is local SQLite. On Render/Railway free, spin-down wipes it unless you add a volume. Fly volume persists.";
    await next();
});

app.MapGet("/health", () => Results.Ok(new { ok = true, service = "ScreenKey.Account" }));

app.MapPost("/v1/accounts", (CreateAccount body, AccountStore db) =>
{
    var account = db.Create(string.IsNullOrWhiteSpace(body.DisplayName) ? "ScreenKey" : body.DisplayName.Trim());
    return Results.Ok(account);
});

app.MapPost("/v1/accounts/join", (JoinBody body, AccountStore db) =>
{
    var joined = db.Join(body.LinkCode, body.DeviceName, body.Platform);
    return joined is null ? Results.NotFound(new { error = "Unknown link code" }) : Results.Ok(joined);
});

app.MapGet("/v1/accounts/me", (HttpRequest req, AccountStore db) =>
{
    var me = db.Me(Token(req));
    return me is null ? Results.Unauthorized() : Results.Ok(me);
});

app.MapPut("/v1/accounts/me/schedule", (ScheduleBody body, HttpRequest req, AccountStore db) =>
{
    var updated = db.SaveSchedule(Token(req), body);
    return updated is null ? Results.Unauthorized() : Results.Ok(updated);
});

app.MapPut("/v1/accounts/me/unlock", (UnlockBody body, HttpRequest req, AccountStore db) =>
{
    var (status, payload) = db.SaveUnlock(Token(req), body.UnlockedForLockDate);
    return status switch
    {
        UnlockSaveStatus.Unauthorized => Results.Unauthorized(),
        UnlockSaveStatus.BadRequest => Results.BadRequest(payload),
        _ => Results.Ok(payload)
    };
});

app.MapGet("/v1/accounts/me/graph", (HttpRequest req, AccountStore db, string? date) =>
{
    var graph = db.Graph(Token(req), date);
    return graph is null ? Results.Unauthorized() : Results.Ok(graph);
});

app.MapGet("/v1/accounts/me/screen-time", (HttpRequest req, AccountStore db) =>
{
    var rows = db.ScreenTime(Token(req));
    return rows is null ? Results.Unauthorized() : Results.Ok(rows);
});

app.MapPost("/v1/accounts/me/screen-time", (ScreenTimeBody body, HttpRequest req, AccountStore db) =>
{
    var ok = db.UpsertScreenTime(Token(req), body);
    return ok ? Results.Ok(new { ok = true }) : Results.Unauthorized();
});

app.Run();

static string? Token(HttpRequest req)
{
    var h = req.Headers.Authorization.ToString();
    return h.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? h[7..].Trim() : null;
}

internal sealed record CreateAccount(string? DisplayName);
internal sealed record JoinBody(string LinkCode, string DeviceName, string Platform);
internal sealed record ScheduleBody(
    int GoalBedtimeMinutes, int GoalWakeMinutes,
    int CurrentBedtimeMinutes, int CurrentWakeMinutes,
    string DurationMode, int? ManualWeeks, string TransitionStart);
internal sealed record UnlockBody(string? UnlockedForLockDate);
internal enum UnlockSaveStatus { Ok, Unauthorized, BadRequest }
internal sealed record ScreenTimeBody(string DeviceId, string AppKey, string Label, int CurrentMinutes, int GoalMinutes);

internal sealed class AccountStore
{
    private readonly string _cs;

    public AccountStore(string path)
    {
        _cs = new SqliteConnectionStringBuilder { DataSource = path }.ToString();
        using var c = Open();
        c.Execute("""
            CREATE TABLE IF NOT EXISTS accounts (
              id TEXT PRIMARY KEY,
              token TEXT NOT NULL,
              link_code TEXT NOT NULL UNIQUE,
              display_name TEXT NOT NULL,
              keyholder_discord_id TEXT NOT NULL,
              keyholder_name TEXT NOT NULL,
              goal_bed INTEGER NOT NULL,
              goal_wake INTEGER NOT NULL,
              current_bed INTEGER NOT NULL,
              current_wake INTEGER NOT NULL,
              duration_mode TEXT NOT NULL,
              manual_weeks INTEGER,
              transition_start TEXT NOT NULL,
              unlocked_for_lock_date TEXT
            );
            CREATE TABLE IF NOT EXISTS devices (
              id TEXT PRIMARY KEY,
              account_id TEXT NOT NULL,
              name TEXT NOT NULL,
              platform TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS screen_time (
              account_id TEXT NOT NULL,
              device_id TEXT NOT NULL,
              app_key TEXT NOT NULL,
              label TEXT NOT NULL,
              current_minutes INTEGER NOT NULL,
              goal_minutes INTEGER NOT NULL,
              PRIMARY KEY (account_id, device_id, app_key)
            );
            """);
        try { c.Execute("ALTER TABLE accounts ADD COLUMN unlocked_for_lock_date TEXT"); }
        catch { /* column already present */ }
    }

    public object Create(string name)
    {
        var id = Guid.NewGuid().ToString("N");
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
        var start = DateOnly.FromDateTime(DateTime.UtcNow).ToString("O");
        using var c = Open();
        c.Execute("""
            INSERT INTO accounts (id, token, link_code, display_name, keyholder_discord_id, keyholder_name,
              goal_bed, goal_wake, current_bed, current_wake, duration_mode, manual_weeks, transition_start)
            VALUES ($id,$token,$code,$name,'481833544885207042','Philos',1320,420,1320,600,'Automatic',NULL,$start)
            """,
            ("$id", id), ("$token", token), ("$code", code), ("$name", name), ("$start", start));
        return new { accountId = id, token, linkCode = code, keyholderDiscordId = "481833544885207042", keyholderName = "Philos" };
    }

    public object? Join(string linkCode, string deviceName, string platform)
    {
        using var c = Open();
        var id = c.Scalar("SELECT id FROM accounts WHERE link_code=$c", ("$c", linkCode.Trim().ToUpperInvariant())) as string
                 ?? c.Scalar("SELECT id FROM accounts WHERE link_code=$c", ("$c", linkCode.Trim())) as string;
        if (id is null) return null;
        var token = c.Scalar("SELECT token FROM accounts WHERE id=$id", ("$id", id)) as string;
        var deviceId = Guid.NewGuid().ToString("N");
        c.Execute("INSERT INTO devices (id, account_id, name, platform) VALUES ($d,$a,$n,$p)",
            ("$d", deviceId), ("$a", id), ("$n", deviceName), ("$p", platform));
        return new { accountId = id, token, deviceId };
    }

    public object? Me(string? token)
    {
        var row = Load(token);
        if (row is null) return null;
        using var c = Open();
        var devices = new List<object>();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT id, name, platform FROM devices WHERE account_id=$a";
        cmd.Parameters.AddWithValue("$a", row.Id);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            devices.Add(new { id = r.GetString(0), name = r.GetString(1), platform = r.GetString(2) });
        return new
        {
            row.Id,
            row.DisplayName,
            row.LinkCode,
            keyholderDiscordId = row.KeyholderId,
            keyholderName = row.KeyholderName,
            devices,
            goalBedtimeMinutes = row.GoalBed,
            goalWakeMinutes = row.GoalWake,
            currentBedtimeMinutes = row.CurrentBed,
            currentWakeMinutes = row.CurrentWake,
            durationMode = row.DurationMode,
            manualWeeks = row.ManualWeeks,
            transitionStart = row.TransitionStart,
            unlockedForLockDate = row.UnlockedForLockDate
        };
    }

    public (UnlockSaveStatus Status, object Payload) SaveUnlock(string? token, string? unlockedForLockDate)
    {
        var row = Load(token);
        if (row is null) return (UnlockSaveStatus.Unauthorized, new { error = "Unauthorized" });
        string? normalized = null;
        if (!string.IsNullOrWhiteSpace(unlockedForLockDate))
        {
            var raw = unlockedForLockDate.Trim();
            var slice = raw.Length >= 10 ? raw[..10] : raw;
            if (!DateOnly.TryParse(slice, out var day))
                return (UnlockSaveStatus.BadRequest, new { error = "unlockedForLockDate must be YYYY-MM-DD" });
            normalized = day.ToString("O");
        }
        using var c = Open();
        c.Execute("UPDATE accounts SET unlocked_for_lock_date=$u WHERE id=$id",
            ("$u", (object?)normalized ?? DBNull.Value), ("$id", row.Id));
        return (UnlockSaveStatus.Ok, new { ok = true, unlockedForLockDate = normalized });
    }

    public object? SaveSchedule(string? token, ScheduleBody body)
    {
        var row = Load(token);
        if (row is null) return null;
        using var c = Open();
        c.Execute("""
            UPDATE accounts SET goal_bed=$gb, goal_wake=$gw, current_bed=$cb, current_wake=$cw,
              duration_mode=$m, manual_weeks=$w, transition_start=$s WHERE id=$id
            """,
            ("$gb", body.GoalBedtimeMinutes), ("$gw", body.GoalWakeMinutes),
            ("$cb", body.CurrentBedtimeMinutes), ("$cw", body.CurrentWakeMinutes),
            ("$m", body.DurationMode), ("$w", (object?)body.ManualWeeks ?? DBNull.Value),
            ("$s", body.TransitionStart), ("$id", row.Id));
        return new { ok = true };
    }

    public object? Graph(string? token, string? date)
    {
        var row = Load(token);
        if (row is null) return null;
        var input = new SleepScheduleInput
        {
            GoalBedtime = new ScheduleTime(row.GoalBed),
            GoalWake = new ScheduleTime(row.GoalWake),
            CurrentBedtime = new ScheduleTime(row.CurrentBed),
            CurrentWake = new ScheduleTime(row.CurrentWake),
            TransitionStart = DateOnly.Parse(row.TransitionStart),
            DurationMode = Enum.TryParse<DurationMode>(row.DurationMode, out var mode) ? mode : DurationMode.Automatic,
            ManualWeeks = row.ManualWeeks
        };
        TransitionPlan plan;
        try { plan = SleepScheduleEngine.Compute(input); }
        catch (Exception ex) { return new { error = ex.Message }; }

        var today = DateOnly.TryParse(date, out var d) ? d : DateOnly.FromDateTime(DateTime.UtcNow);
        return new
        {
            plan.Weeks,
            plan.TotalDays,
            summary = plan.SummaryText,
            goalBed = plan.GoalBedtime.ScheduleMinutes,
            currentBed = plan.CurrentBedtime.ScheduleMinutes,
            now = today.ToString("O"),
            points = plan.Preview.Select(p => new
            {
                day = p.DayIndex,
                date = p.Date.ToString("O"),
                bed = p.LockBedtime.ScheduleMinutes,
                wake = p.LockWake.ScheduleMinutes
            })
        };
    }

    public object? ScreenTime(string? token)
    {
        var row = Load(token);
        if (row is null) return null;
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT device_id, app_key, label, current_minutes, goal_minutes FROM screen_time WHERE account_id=$a";
        cmd.Parameters.AddWithValue("$a", row.Id);
        var list = new List<object>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new
            {
                deviceId = r.GetString(0),
                appKey = r.GetString(1),
                label = r.GetString(2),
                currentMinutes = r.GetInt32(3),
                goalMinutes = r.GetInt32(4)
            });
        return list;
    }

    public bool UpsertScreenTime(string? token, ScreenTimeBody body)
    {
        var row = Load(token);
        if (row is null) return false;
        using var c = Open();
        c.Execute("""
            INSERT INTO screen_time (account_id, device_id, app_key, label, current_minutes, goal_minutes)
            VALUES ($a,$d,$k,$l,$c,$g)
            ON CONFLICT(account_id, device_id, app_key) DO UPDATE SET
              label=$l, current_minutes=$c, goal_minutes=$g
            """,
            ("$a", row.Id), ("$d", body.DeviceId), ("$k", body.AppKey), ("$l", body.Label),
            ("$c", body.CurrentMinutes), ("$g", body.GoalMinutes));
        return true;
    }

    private AccountRow? Load(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            SELECT id, link_code, display_name, keyholder_discord_id, keyholder_name,
                   goal_bed, goal_wake, current_bed, current_wake, duration_mode, manual_weeks, transition_start,
                   unlocked_for_lock_date
            FROM accounts WHERE token=$t
            """;
        cmd.Parameters.AddWithValue("$t", token);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return new AccountRow(
            r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
            r.GetInt32(5), r.GetInt32(6), r.GetInt32(7), r.GetInt32(8), r.GetString(9),
            r.IsDBNull(10) ? null : r.GetInt32(10), r.GetString(11),
            r.FieldCount > 12 && !r.IsDBNull(12) ? r.GetString(12) : null);
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_cs);
        c.Open();
        return c;
    }

    private sealed record AccountRow(
        string Id, string LinkCode, string DisplayName, string KeyholderId, string KeyholderName,
        int GoalBed, int GoalWake, int CurrentBed, int CurrentWake, string DurationMode, int? ManualWeeks, string TransitionStart,
        string? UnlockedForLockDate);
}

internal static class SqliteExt
{
    public static void Execute(this SqliteConnection c, string sql, params (string Name, object Value)[] args)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public static object? Scalar(this SqliteConnection c, string sql, params (string Name, object Value)[] args)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args)
            cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd.ExecuteScalar();
    }
}
