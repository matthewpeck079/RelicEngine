using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Sends enemy boats one at a time on a fixed schedule (first after FirstBoatDelay, then every
/// BoatInterval, up to MaxBoats), cycling through the level's lanes. With a StartTag the schedule waits
/// for a story moment (the player entering that zone, or StartAfter seconds). Shows only story-style cues
/// on screen (boat incoming, they're swimming over, they're aboard): no counters or timers.
/// </summary>
public sealed class EnemyWaveDirector : Entity, IStoryDebug
{

    readonly EnemyWaveData data;
    readonly EnemyDefinition enemyType;
    readonly Water water;
    readonly PhysicsWorld world;
    readonly Player player;
    readonly ShotEffects effects;
    readonly Aabb boardTarget;
    readonly List<Enemy> enemies = new();

    float clock, waitClock;
    bool started;
    int boatsSent;
    EnemyBoat? currentBoat;
    float bannerTimer;
    string banner = "";
    bool skipped;
    bool loggedDone;

    public int Kills { get; private set; }

    /// <summary>
    /// True once the last scheduled boat has come and every enemy is down.
    /// Story events (like the rescue plane) wait on this. Always false if boats keep coming forever.
    /// </summary>
    public bool AllBoatsDone =>
        skipped ||
        data.MaxBoats > 0 && boatsSent >= data.MaxBoats
        && enemies.All(e => e.IsDefeated)
        && (currentBoat == null || currentBoat.IsLeaving);

    public EnemyWaveDirector(EnemyWaveData data, Water water, PhysicsWorld world, Player player,
                             ShotEffects effects, Aabb boardTarget)
    {
        this.data = data;
        this.water = water;
        this.world = world;
        this.player = player;
        this.effects = effects;
        this.boardTarget = boardTarget;
        enemyType = EnemyTypes.Find(data.EnemyType);
        started = string.IsNullOrWhiteSpace(data.StartTag);
    }

    /// <summary>The fight's schedule is running (true from the start without a StartTag).</summary>
    public bool Started => started;

    /// <summary>Start the schedule now (the StartTag zone was entered); does nothing once started.</summary>
    public void Start(string why)
    {
        if (started) return;
        started = true;
        StoryLog.Add($"Boat fight starts ({why})");
        OnStarted?.Invoke();
    }

    /// <summary>Called once, when the fight's schedule starts.</summary>
    public Action? OnStarted;

    bool MoreBoatsComing => !skipped && (data.MaxBoats <= 0 || boatsSent < data.MaxBoats);

    /// <summary>Debug: end the boat fight right now. Clears every enemy and enemy boat; no more come.</summary>
    public void SkipToEnd()
    {
        skipped = true;
        foreach (var e in enemies) e.Remove();
        enemies.Clear();
        currentBoat?.Remove();
        currentBoat = null;
        bannerTimer = 0f;
    }
    float NextBoatTime => data.FirstBoatDelay + boatsSent * data.BoatInterval;

    // ---------------------------------------------------------------- F3 menu (testing)

    public string DebugTitle => "Enemy boats";

    public string DebugStatus
    {
        get
        {
            if (skipped) return "Skipped: no more boats.";
            if (!started)
                return $"Waiting for the player to reach \"{data.StartTag}\"" +
                       (data.StartAfter > 0 ? $" (or {MathF.Max(0f, data.StartAfter - waitClock):0}s more)." : ".");
            int alive = enemies.Count(e => !e.IsDefeated);
            int onBoat = enemies.Count(e => e.State == EnemyState.OnBoat);
            int swimming = enemies.Count(e => e.State is EnemyState.Jumping or EnemyState.Swimming);
            int aboard = enemies.Count(e => e.State is EnemyState.Climbing or EnemyState.OnDeck);
            string max = data.MaxBoats > 0 ? data.MaxBoats.ToString() : "endless";
            string next = MoreBoatsComing ? $"next boat in {MathF.Max(0f, NextBoatTime - clock):0}s" : "no more boats coming";
            string boarding = currentBoat != null && currentBoat.HasArrived && !currentBoat.IsLeaving && onBoat > 0
                ? $", boarding in {currentBoat.TimeUntilBoarding:0}s" : "";
            string done = AllBoatsDone ? "\nFight over: the next story beat can start." : "";
            return $"Boat {boatsSent} of {max} sent, {next}{boarding}.\n" +
                   $"Enemies left: {alive} ({onBoat} on boat, {swimming} swimming, {aboard} aboard). Killed: {Kills}.{done}";
        }
    }

    public IEnumerable<(string Label, Action Run)> DebugActions
    {
        get
        {
            if (!started) yield return ("Start the fight now", () => Start("[test] started from the menu"));
            if (MoreBoatsComing) yield return ("Send the next boat now", () => { Start("[test] boat sent from the menu"); clock = MathF.Max(clock, NextBoatTime); });
            if (enemies.Any(e => e.State == EnemyState.OnBoat))
                yield return ("Make them board now", () =>
                {
                    StoryLog.Add("[test] Crew told to board now");
                    foreach (var e in enemies.ToList()) e.StartBoarding();
                });
            if (enemies.Any(e => !e.IsDefeated))
                yield return ("Defeat every enemy", () =>
                {
                    StoryLog.Add("[test] Every enemy defeated");
                    foreach (var e in enemies.ToList())
                        if (!e.IsDefeated) e.TakeDamage(1e6f, e.Position);
                });
            if (!skipped) yield return ("End the boat fight", () =>
            {
                StoryLog.Add("[test] Boat fight skipped");
                SkipToEnd();
            });
        }
    }

    public override void Update(float dt)
    {
        if (!started)
        {
            waitClock += dt;
            if (data.StartAfter > 0f && waitClock >= data.StartAfter) Start($"nobody reached \"{data.StartTag}\" in {data.StartAfter:0} s");
            if (!started) return;
        }
        clock += dt;
        bannerTimer -= dt;

        if (data.Lanes.Count > 0 && MoreBoatsComing && clock >= NextBoatTime)
            SendBoat();

        enemies.RemoveAll(e => !e.IsAlive);
        if (currentBoat != null && !currentBoat.IsAlive) currentBoat = null;

        // A crew calls out as its boat pulls up (the level's barks, taken in turn); only while the screen is free of
        // other lines, since a shout that comes late makes no sense.
        if (currentBoat != null && currentBoat != barkedBoat && currentBoat.HasArrived && !currentBoat.IsLeaving && currentBoat.CrewAboard > 0)
        {
            var barks = Hud.Lines(data.Barks);
            if (barks.Count == 0 || Hud.SayIfFree(barks[barksSaid % barks.Count])) { barkedBoat = currentBoat; barksSaid++; }
        }

        if (!loggedDone && AllBoatsDone)
        {
            loggedDone = true;
            StoryLog.Add("Boat fight over");
            if (!skipped && !string.IsNullOrWhiteSpace(data.DoneLine)) Hud.SayWhenFree(data.DoneLine);
        }
    }

    EnemyBoat? barkedBoat;
    int barksSaid;

    void SendBoat()
    {
        if (Scene == null) return;
        var lane = data.Lanes[boatsSent % data.Lanes.Count];
        boatsSent++;

        Vector3 from = new(lane.From.ElementAtOrDefault(0), water.Level, lane.From.ElementAtOrDefault(1));
        Vector3 to = new(lane.To.ElementAtOrDefault(0), water.Level, lane.To.ElementAtOrDefault(1));

        var boat = Scene.Add(new EnemyBoat(water, world, from, to, data.BoardingTime));
        boat.SpawnCrew(data.CrewPerBoat, feet =>
        {
            var e = new Enemy(enemyType, world, player, water, effects, boardTarget, feet);
            e.OnKilled = () =>
            {
                Kills++;
                StoryLog.Add($"Enemy killed ({Kills} so far)");
            };
            enemies.Add(e);
            return e;
        });
        int number = boatsSent;
        boat.OnArrived = () =>
        {
            StoryLog.Add($"Enemy boat {number} stopped near the boat");
            ShowBanner("They've stopped. Take them out!");
        };
        currentBoat = boat;
        StoryLog.Add($"Enemy boat {number} sent ({data.CrewPerBoat} crew)");
        ShowBanner("Enemy boat incoming!");
    }

    void ShowBanner(string text)
    {
        banner = text;
        bannerTimer = GameSettings.EnemyBannerTime;
    }

    public override void DrawUi()
    {
        int w = GetScreenWidth();
        if (player.IsDead) return;

        if (bannerTimer > 0f)
        {
            // A story cue across the top, in the same style as the rest of the HUD.
            float a = Math.Clamp(bannerTimer / 0.5f, 0f, 1f);
            float tw = HudStyle.Measure(banner, 30, bold: true);
            HudStyle.Panel(new Rectangle((w - tw) / 2 - HudStyle.Px(26), HudStyle.Px(70), tw + HudStyle.Px(52), HudStyle.Px(54)), a * 0.8f, 14f);
            HudStyle.Centered(banner, HudStyle.Px(80), 30, HudStyle.Fade(HudStyle.Danger, a), bold: true);
        }

        int swimming = enemies.Count(e => e.State is EnemyState.Jumping or EnemyState.Swimming);
        int boarding = enemies.Count(e => e.State is EnemyState.Climbing or EnemyState.OnDeck);
        // Story-style cues only: no counters, timers or scores on screen.
        float y = HudStyle.Px(140);
        foreach (string cue in new[] { swimming > 0 ? "They're swimming for the boat!" : "", boarding > 0 ? "They're on board!" : "" })
        {
            if (cue.Length == 0) continue;
            HudStyle.Centered(cue, y, 22, HudStyle.Fade(HudStyle.Danger, 0.95f), bold: true);
            y += HudStyle.Px(32);
        }
    }
}
