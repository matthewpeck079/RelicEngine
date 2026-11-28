using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Sends enemy boats one at a time on a fixed schedule (first after FirstBoatDelay, then every
/// BoatInterval, up to MaxBoats), cycling through the level's lanes. Shows only story-style cues
/// on screen (boat incoming, they're swimming over, they're aboard): no counters or timers.
/// </summary>
public sealed class EnemyWaveDirector : Entity, IStoryDebug
{
    static readonly Color Warning = new((byte)255, (byte)120, (byte)90, (byte)255);

    readonly EnemyWaveData data;
    readonly EnemyDefinition enemyType;
    readonly Water water;
    readonly PhysicsWorld world;
    readonly Player player;
    readonly ShotEffects effects;
    readonly Aabb boardTarget;
    readonly List<Enemy> enemies = new();

    float clock;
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
    }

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
            if (MoreBoatsComing) yield return ("Send the next boat now", () => clock = MathF.Max(clock, NextBoatTime));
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
        clock += dt;
        bannerTimer -= dt;

        if (data.Lanes.Count > 0 && MoreBoatsComing && clock >= NextBoatTime)
            SendBoat();

        enemies.RemoveAll(e => !e.IsAlive);
        if (currentBoat != null && !currentBoat.IsAlive) currentBoat = null;

        if (!loggedDone && AllBoatsDone)
        {
            loggedDone = true;
            StoryLog.Add("Boat fight over");
        }
    }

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
        int y = 20;

        void Line(string text, int size, Color color)
        {
            int x = w - MeasureText(text, size) - 24;
            DrawText(text, x + 2, y + 2, size, new Color((byte)0, (byte)0, (byte)0, (byte)160));
            DrawText(text, x, y, size, color);
            y += size + 8;
        }

        if (player.IsDead) return;

        if (bannerTimer > 0f)
        {
            int size = 34;
            int x = (w - MeasureText(banner, size)) / 2;
            DrawText(banner, x + 2, 82, size, new Color((byte)0, (byte)0, (byte)0, (byte)170));
            DrawText(banner, x, 80, size, Warning);
        }

        int swimming = enemies.Count(e => e.State is EnemyState.Jumping or EnemyState.Swimming);
        int boarding = enemies.Count(e => e.State is EnemyState.Climbing or EnemyState.OnDeck);
        // Story-style cues only: no counters, timers or scores on screen.
        if (swimming > 0) Line("They're swimming for the boat!", 22, Warning);
        if (boarding > 0) Line("They're on board!", 26, Warning);
    }
}
