using System;
using System.Net;
using System.Net.Http;
using Wraeclast.Core;
using Wraeclast.Core.Data;
using Wraeclast.Core.Items;
using Wraeclast.Core.Net;
using Wraeclast.Core.Session;
using Wraeclast.Core.Stats;
using Wraeclast.Core.Trade;

var poe1 = GameDataStore.Load(Game.Poe1);
var poe2 = GameDataStore.Load(Game.Poe2);
Console.WriteLine("OK GameDataStore: PoE1 & PoE2 loaded");

var sampleItem = """
Item Class: Bows
Rarity: Rare
Horror Arch
Compound Bow
--------
Bow
Physical Damage: 85-160 (augmented)
Critical Strike Chance: 6.80% (augmented)
Attacks per Second: 1.50 (augmented)
--------
Requirements:
Level: 56
Dex: 155
--------
Sockets: G-G-G-G-G-G
--------
Item Level: 78
--------
+36% to Critical Strike Chance
120% increased Physical Damage
""";

var parsed = new ItemParser(poe1).Parse(sampleItem) ?? throw new Exception("ItemParser returned null");
var matched = new StatMatcher(poe1).Match(parsed);
var filters = new FilterFactory(poe1).Create(parsed, matched, "Standard", "online", 10);
var query = QueryBuilder.Build(filters);
if (filters.Stats.Count != 2 || filters.Properties.Count == 0)
    throw new Exception($"Unexpected filter counts: stats={filters.Stats.Count}, props={filters.Properties.Count}");
Console.WriteLine($"OK ItemParser + FilterFactory + QueryBuilder: {parsed.Name} ({parsed.Base?.Ref}), stats={filters.Stats.Count}, props={filters.Properties.Count}, json={query.ToJsonString().Length} chars");

var ev1 = LogParser.Parse("2026/11/28 12:00:00 123456 abc [INFO Client 1234] : You have entered Lioneye's Watch.");
var ev2 = LogParser.Parse("2026/11/28 12:00:01 123456 abc [INFO Client 1234] Generating level 83 area \"MapWorldsStrand\" with seed 999");
var ev3 = LogParser.Parse("2026/12/01 23:52:27 36212875 7fbd1225 [INFO Client 27868] [SCENE] Set Source [Hunting Grounds]");
var ev4 = LogParser.Parse("2026/12/01 23:53:32 36277296 7fbd1225 [INFO Client 27868] [SCENE] Set Source [Act 1]");
if (ev1 is not AreaEntered ae || ae.Name != "Lioneye's Watch") throw new Exception("AreaEntered parse failed");
if (ev2 is not AreaGenerated ag || ag.Level != 83 || ag.AreaId != "MapWorldsStrand") throw new Exception("AreaGenerated parse failed");
if (ev3 is not AreaEntered ae2 || ae2.Name != "Hunting Grounds") throw new Exception("PoE 2 SCENE AreaEntered parse failed");
if (ev4 != null) throw new Exception("PoE 2 SCENE noise should be ignored");
Console.WriteLine("OK LogParser: AreaEntered (PoE1 + PoE2 SCENE) & AreaGenerated verified");

// RateLimiter regression tests
{
    static HttpResponseMessage MakeResp(string rules, string ipRule, string ipState, HttpStatusCode status = HttpStatusCode.OK, int? retryAfterSec = null)
    {
        var resp = new HttpResponseMessage(status);
        resp.Headers.Add("X-Rate-Limit-Rules", rules);
        resp.Headers.Add("X-Rate-Limit-Ip", ipRule);
        resp.Headers.Add("X-Rate-Limit-Ip-State", ipState);
        if (retryAfterSec.HasValue)
            resp.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSec.Value));
        return resp;
    }

    var clock = new FakeClock(new DateTimeOffset(2026, 12, 1, 17, 23, 12, TimeSpan.Zero));
    var limiter = new RateLimiter(clock);

    // 1. Exact GGG headers with high 6-hour counter (524/600) must NOT poison shorter 10s/60s/300s windows
    limiter.Record("search");
    clock.Advance(TimeSpan.FromSeconds(1));
    using (var r1 = MakeResp("Ip", "5:10:60,15:60:300,30:300:1800,600:21600:3600", "1:10:0,1:60:0,2:300:0,524:21600:0"))
        limiter.Update("search", r1.Headers, (int)r1.StatusCode);

    clock.Advance(TimeSpan.FromSeconds(9));
    var w1 = limiter.WaitTime("search");
    if (w1 != TimeSpan.Zero)
        throw new Exception($"Expected 0 wait after 1 request with 524/600 6h state, got {w1}");

    // 2. Local burst pacing still works: 4 requests in 10s triggers wait until oldest + 10s
    limiter.Record("search"); // t=10
    clock.Advance(TimeSpan.FromSeconds(1));
    limiter.Record("search"); // t=11
    clock.Advance(TimeSpan.FromSeconds(1));
    limiter.Record("search"); // t=12
    clock.Advance(TimeSpan.FromSeconds(1));
    limiter.Record("search"); // t=13 (4 hits in [3..13])
    clock.Advance(TimeSpan.FromSeconds(1)); // t=14 -> oldest of 4 is t=10, expires at t=20 -> wait=6s
    var w2 = limiter.WaitTime("search");
    if (w2 < TimeSpan.FromSeconds(5.9) || w2 > TimeSpan.FromSeconds(6.1))
        throw new Exception($"Expected ~6s burst wait, got {w2}");

    // 3. External IP saturation on 6h bucket (600/600) caps backoff to 15s (never 21600s)
    clock.Advance(TimeSpan.FromSeconds(20)); // t=34 (local 10s window clear)
    using (var r2 = MakeResp("Ip", "5:10:60,600:21600:3600", "1:10:0,600:21600:0"))
        limiter.Update("search", r2.Headers, (int)r2.StatusCode);
    var w3 = limiter.WaitTime("search");
    if (w3 != TimeSpan.FromSeconds(15))
        throw new Exception($"Expected 15s capped external wait, got {w3}");

    // 4. Real server 429 / blockedSeconds penalty is strictly respected
    clock.Advance(TimeSpan.FromSeconds(20));
    using (var r3 = MakeResp("Ip", "5:10:60", "6:10:60", HttpStatusCode.TooManyRequests, retryAfterSec: 120))
        limiter.Update("search", r3.Headers, (int)r3.StatusCode);
    var w4 = limiter.WaitTime("search");
    if (w4 != TimeSpan.FromSeconds(120))
        throw new Exception($"Expected 120s server 429 wait, got {w4}");

    Console.WriteLine("OK RateLimiter: all 4 regression scenarios passed");
}

// SettingsStore WindowBounds persistence test
{
    var tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wraeclast-test-" + Guid.NewGuid().ToString("N"));
    try
    {
        var store1 = new Wraeclast.Core.Config.SettingsStore(tmpDir);
        store1.Update(s =>
        {
            s.OpenMainOnGameStart = true;
            s.MainWindow = new Wraeclast.Core.Config.WindowBounds { X = 120, Y = 80, Width = 1280, Height = 820, Maximized = false };
            s.Ancients.PanelRegion = new Wraeclast.Core.Config.ScreenRect { X = 100, Y = 200, Width = 420, Height = 640 };
            s.Ancients.RitualEnabled = true;
            s.Ancients.RumoursEnabled = true;
            s.Ancients.OcrLanguage = "ru";
            s.CampaignHud.Enabled = true;
            s.CampaignHud.ZoneHintsEnabled = true;
            s.CampaignHud.AutoTrackEnabled = false;
            s.CampaignHud.LayoutCompassEnabled = true;
            s.CampaignHud.Opacity = 65;
            s.CampaignHud.X = 48;
            s.CampaignHud.Y = 120;
            s.CampaignHud.CompassX = 32;
            s.CampaignHud.CompassY = 410;
            s.Poe2.CampaignSkipped.Add("p2-a1-beira");
        });
        var store2 = new Wraeclast.Core.Config.SettingsStore(tmpDir);
        var b = store2.Current.MainWindow ?? throw new Exception("MainWindow bounds not persisted");
        if (b.X != 120 || b.Y != 80 || b.Width != 1280 || b.Height != 820 || !store2.Current.OpenMainOnGameStart)
            throw new Exception("MainWindow bounds mismatch after reload");
        var anc = store2.Current.Ancients;
        if (anc.PanelRegion == null || !anc.PanelRegion.IsValid || anc.PanelRegion.Width != 420 || !anc.RitualEnabled || !anc.RumoursEnabled || anc.OcrLanguage != "ru")
            throw new Exception("AncientsSettings mismatch after reload");
        var hud = store2.Current.CampaignHud;
        if (!hud.Enabled || !hud.ZoneHintsEnabled || hud.AutoTrackEnabled || !hud.LayoutCompassEnabled || hud.Opacity != 65 || hud.X != 48 || hud.Y != 120 || hud.CompassX != 32 || hud.CompassY != 410 || !store2.Current.Poe2.CampaignSkipped.Contains("p2-a1-beira"))
            throw new Exception("CampaignHudSettings / CampaignSkipped mismatch after reload");
        bool snapHasSkip = store2.Read(s => s.Poe2.CampaignSkipped.Contains("p2-a1-beira"));
        if (!snapHasSkip) throw new Exception("SettingsStore.Read snapshot failed");

        // Corrupted JSON resilience test
        System.IO.File.WriteAllText(System.IO.Path.Combine(tmpDir, "settings.json"), "{ broken json");
        var store3 = new Wraeclast.Core.Config.SettingsStore(tmpDir);
        if (store3.Current.Ancients == null || store3.Current.CampaignHud == null)
            throw new Exception("Corrupted settings recovery failed");
        Console.WriteLine("OK SettingsStore: persistence, Read<T> snapshot & corrupt JSON recovery verified");
    }
    finally
    {
        if (System.IO.Directory.Exists(tmpDir)) System.IO.Directory.Delete(tmpDir, true);
    }
}

// MapTracker lifecycle test
{
    var tracker = new MapTracker();
    MapRun? finished = null;
    tracker.RunFinished += r => finished = r;
    var t0 = new DateTime(2026, 12, 2, 12, 0, 0);
    tracker.Apply(new AreaGenerated(t0, 83, "MapWorldsStrand", 12345));
    tracker.Apply(new AreaEntered(t0.AddSeconds(1), "Strand"));
    tracker.Apply(new Died(t0.AddSeconds(30), "Exile"));
    tracker.Apply(new AreaGenerated(t0.AddSeconds(40), 60, "HideoutCanal", 1));
    tracker.Apply(new AreaEntered(t0.AddSeconds(41), "Canal Hideout"));
    if (tracker.InMap) throw new Exception("MapTracker should pause in hideout");
    tracker.Apply(new AreaGenerated(t0.AddSeconds(60), 83, "MapWorldsStrand", 12345));
    tracker.Apply(new AreaGenerated(t0.AddSeconds(90), 83, "MapWorldsDunes", 67890));
    if (finished == null || finished.Name != "Strand" || finished.Deaths != 1 || finished.Seconds < 69 || finished.Seconds > 71)
        throw new Exception($"MapTracker run mismatch: name={finished?.Name}, deaths={finished?.Deaths}, sec={finished?.Seconds}");
    Console.WriteLine($"OK MapTracker: lifecycle verified ({finished.Name}, {finished.Seconds:0}s, {finished.Deaths} death)");
}

// PoE 2 ItemParser + Unique/Currency parsing test
{
    var poe2Currency = """
Item Class: Stackable Currency
Rarity: Currency
Divine Orb
--------
Stack Size: 5/20
""";
    var parsedCur = new ItemParser(poe2).Parse(poe2Currency) ?? throw new Exception("PoE2 currency parse returned null");
    if (parsedCur.Rarity != Rarity.Currency || parsedCur.StackSize != 5)
        throw new Exception($"PoE2 currency mismatch: rarity={parsedCur.Rarity}, stack={parsedCur.StackSize}");
    var fCur = new FilterFactory(poe2).Create(parsedCur, new StatMatcher(poe2).Match(parsedCur), "Standard", "online", 10);
    var qCur = QueryBuilder.Build(fCur);
    if (qCur.ToJsonString().Length < 20) throw new Exception("PoE2 currency QueryBuilder empty");
    Console.WriteLine($"OK PoE2 ItemParser + QueryBuilder: {parsedCur.Name} x{parsedCur.StackSize}");
}

// LogParser extended events (LevelUp, Died, RU area)
{
    var ruArea = LogParser.Parse("2026/12/02 12:00:00 123456 abc [INFO Client 1] : Вы вошли в область \"Заражённые пустоши\".");
    var lvl = LogParser.Parse("2026/12/02 12:00:02 123456 abc [INFO Client 1] : Exile (Witch) is now level 42");
    var died = LogParser.Parse("2026/12/02 12:00:03 123456 abc [INFO Client 1] : Exile has been slain.");
    if (ruArea is not AreaEntered ra || ra.Name != "Заражённые пустоши") throw new Exception("RU AreaEntered parse failed");
    if (lvl is not LevelUp lu || lu.Level != 42) throw new Exception("LevelUp parse failed");
    if (died is not Died d || d.Character != "Exile") throw new Exception("Died parse failed");
    Console.WriteLine("OK LogParser extended: RU AreaEntered, LevelUp (42), Died verified");
}

// RunHistory persistence test
{
    var tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "wraeclast-runs-" + Guid.NewGuid().ToString("N"));
    try
    {
        var histPath = System.IO.Path.Combine(tmpDir, "runs-poe2.json");
        var hist1 = new RunHistory(histPath);
        hist1.Add(new MapRun { Seed = 101, AreaId = "G3_4", Name = "Chimeral Wetlands", Level = 68, Started = DateTime.UtcNow, Seconds = 145.5, Deaths = 0 });
        hist1.Add(new MapRun { Seed = 102, AreaId = "G3_5", Name = "Jiquani's Machinarium", Level = 69, Started = DateTime.UtcNow, Seconds = 210.0, Deaths = 1 });
        // Short (<5s) run must be rejected
        if (hist1.Add(new MapRun { Seed = 103, AreaId = "G3_6", Name = "Short", Level = 69, Started = DateTime.UtcNow, Seconds = 2.0 }))
            throw new Exception("RunHistory should reject <5s runs");
        var hist2 = new RunHistory(histPath);
        if (hist2.Runs.Count != 2) throw new Exception($"RunHistory reload count mismatch: {hist2.Runs.Count}");
        Console.WriteLine("OK RunHistory: atomic JSON persistence, <5s guard & reload verified (2 runs)");
    }
    finally
    {
        if (System.IO.Directory.Exists(tmpDir)) System.IO.Directory.Delete(tmpDir, true);
    }
}

// Campaign, Layouts, Vectors & Rumours JSON integrity tests
{
    var uiData = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "WraeclastDesk", "ui", "data"));
    var ancientsData = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "WraeclastDesk", "data", "ancients"));

    foreach (var cf in new[] { "campaign-poe1.json", "campaign-poe2.json" })
    {
        using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(uiData, cf)));
        var ids = new System.Collections.Generic.HashSet<string>();
        int steps = 0;
        foreach (var act in doc.RootElement.GetProperty("acts").EnumerateArray())
        {
            foreach (var st in act.GetProperty("steps").EnumerateArray())
            {
                string id = st.GetProperty("id").GetString() ?? throw new Exception($"{cf}: empty step id");
                if (!ids.Add(id)) throw new Exception($"{cf}: duplicate step id {id}");
                steps++;
            }
        }
        if (steps < 25) throw new Exception($"{cf}: unexpectedly few steps ({steps})");
    }

    using var layDoc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(uiData, "layouts-poe2.json")));
    using var vecDoc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(uiData, "layouts-poe2-vectors.json")));
    int act14Count = 0;
    foreach (var z in layDoc.RootElement.GetProperty("zones").EnumerateArray())
    {
        string act = z.GetProperty("act").GetString() ?? "";
        if (act is not ("1" or "2" or "3" or "4")) continue;
        act14Count++;
        string name = z.GetProperty("name").GetString() ?? "";
        if (vecDoc.RootElement.TryGetProperty(name, out var seeds))
        {
            foreach (var s in seeds.EnumerateArray())
            {
                if (!s.TryGetProperty("entrance", out var ent) || ent.ValueKind != System.Text.Json.JsonValueKind.Array)
                    throw new Exception($"Vector seed missing entrance: {name}");
                if (!s.TryGetProperty("pins", out var pins) || pins.GetArrayLength() == 0)
                    throw new Exception($"Vector seed missing pins: {name}");
                if (!s.TryGetProperty("outers", out var outers) || outers.GetArrayLength() == 0)
                    throw new Exception($"Vector seed missing outers: {name}");
            }
        }
    }
    if (act14Count < 55) throw new Exception($"Expected >= 55 Act 1-4 zones, got {act14Count}");

    using var rumDoc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(ancientsData, "rumours.json")));
    int rumCount = rumDoc.RootElement.GetArrayLength();
    if (rumCount < 20) throw new Exception($"Expected >= 20 rumours, got {rumCount}");

    Console.WriteLine($"OK Data Integrity: campaign-poe1/2, {act14Count} Act 1-4 PoE2 layouts+vectors, {rumCount} island rumours verified");
}

// Isometric world-space transform identity & involution math test
{
    static (float X, float Y) IsoTransform(float nx, float ny, int rotSteps, bool flipH, bool flipV, float isoRatio = 0.80f)
    {
        float x = nx - 0.5f;
        float y = (ny - 0.5f) / isoRatio;
        const float invSqrt2 = 0.70710678f;
        float u = (x + y) * invSqrt2;
        float v = (y - x) * invSqrt2;
        if (flipH) (u, v) = (v, u);
        if (flipV) (u, v) = (-v, -u);
        for (int i = 0; i < ((rotSteps % 4) + 4) % 4; i++) (u, v) = (-v, u);
        return ((u - v) * invSqrt2 + 0.5f, (u + v) * invSqrt2 * isoRatio + 0.5f);
    }

    var p = (X: 0.23f, Y: 0.77f);
    var cur = p;
    for (int i = 0; i < 4; i++) cur = IsoTransform(cur.X, cur.Y, 1, false, false);
    if (MathF.Abs(cur.X - p.X) > 1e-4f || MathF.Abs(cur.Y - p.Y) > 1e-4f)
        throw new Exception($"IsoTransform 4x90 identity failed: {cur}");
    var fh = IsoTransform(p.X, p.Y, 0, true, false);
    fh = IsoTransform(fh.X, fh.Y, 0, true, false);
    if (MathF.Abs(fh.X - p.X) > 1e-4f || MathF.Abs(fh.Y - p.Y) > 1e-4f)
        throw new Exception($"IsoTransform flipH involution failed: {fh}");
    Console.WriteLine("OK Isometric Transform: 4x90 identity & mirror involution verified");
}

sealed class FakeClock : TimeProvider
{
    private DateTimeOffset _now;
    public FakeClock(DateTimeOffset start) => _now = start;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan delta) => _now += delta;
}
