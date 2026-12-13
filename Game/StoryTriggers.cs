using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Makes things in the level do what their properties say when the player touches them (or walks
/// into them, for things that aren't solid): show a subtitle, save a checkpoint, go to another level,
/// kill (a chasm), start a scripted event (Crumbling.StartEvent). Barks, hints, mid-chapter cutscenes and the chapter's end go to
/// the StoryDirector through Fired. A zone with When = "hanging" / "standing" waits until the player is. A kill zone with
/// When = "falling" (the start flat's balcony) waits for a fall too far, and he dies when he hits the ground (Player.Doom).
/// </summary>
public sealed class StoryTriggers : Entity
{
    sealed class Zone
    {
        public required ThingData Thing;
        public required Aabb Box;
        public bool Inside;
        public bool Done;
    }

    readonly List<Zone> zones = new();
    readonly Player player;
    readonly string levelFile;
    readonly Func<Scene>? backToEditor;

    /// <summary>Called whenever a zone fires (GameScene uses it to start story beats keyed to a zone's tag).</summary>
    public Action<ThingData>? Fired;

    public StoryTriggers(LevelData level, string levelFile, Player player, Func<Scene>? backToEditor)
    {
        this.player = player;
        this.levelFile = levelFile;
        this.backToEditor = backToEditor;
        float pad = GameSettings.TriggerPadding; // touching counts, not just overlapping
        foreach (var (thing, box) in LevelLoader.Behaviors(level))
            zones.Add(new Zone { Thing = thing, Box = new Aabb(box.Min - new Vector3(pad), box.Max + new Vector3(pad)) });
    }

    public override void Update(float dt)
    {
        if (DebugDraw.On)
            foreach (var z in zones)
            {
                DebugDraw.Box(z.Box, z.Done && z.Thing.Once ? new Raylib_cs.Color((byte)120, (byte)120, (byte)120, (byte)255) : DebugDraw.Info);
                DebugDraw.Text(new Vector3(z.Box.Center.X, z.Box.Max.Y + 0.2f, z.Box.Center.Z), What(z.Thing), DebugDraw.Info);
            }
        if (player.IsDead || zones.Count == 0) return;
        // During a cutscene the hero stands where its shots put him: the intro's marker is inside the yard checkpoint, which
        // set the restart point there (and used the checkpoint up) before play had even begun in the flat.
        if (Scene?.Entities.OfType<StoryDirector>().FirstOrDefault() is { Busy: true }) return;
        var body = Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight);
        foreach (var z in zones)
        {
            bool inside = body.Intersects(z.Box) && Ready(z.Thing);
            if (inside && !z.Inside && !(z.Done && z.Thing.Once)) Fire(z);
            z.Inside = inside;
        }
    }

    /// <summary>The story has moved past these zones: the once-only ones with this tag won't fire any more.</summary>
    public void MarkDone(string tag)
    {
        foreach (var z in zones) if (z.Thing.Tag == tag) z.Done = true;
    }

    bool Ready(ThingData t) => StoryState.HasFlag(t.Needs) && t.When switch
    {
        // a checkpoint counts once he's standing in it: a fall from the balcony through the street's zone isn't one
        null when t.Checkpoint => player.State == PlayerState.Grounded && !player.Doomed,
        "hanging" => player.State is PlayerState.Hanging or PlayerState.ClimbingUp,
        "standing" => player.State == PlayerState.Grounded,
        // a drop too far to live through: falling fast with a long way still to go (a hop in the street under it is neither)
        "falling" => player.State == PlayerState.Airborne && player.Velocity.Y < GameSettings.FallDeathSpeed && player.DropBelow() > GameSettings.FallDeathHeight,

        _ => true,
    };

    /// <summary>What a zone does, in a few words (debug drawing and the event log).</summary>
    static string What(ThingData t)
    {
        var parts = new List<string>();
        if (t.Tag.Length > 0) parts.Add(t.Tag);
        if (!string.IsNullOrWhiteSpace(t.Say)) parts.Add("say \"" + (t.Say.Length > 24 ? t.Say[..24] + "..." : t.Say) + "\"");
        if (!string.IsNullOrWhiteSpace(t.Bark)) parts.Add("bark " + t.Bark);
        if (!string.IsNullOrWhiteSpace(t.Hint)) parts.Add("hint " + t.Hint);
        if (!string.IsNullOrWhiteSpace(t.Cutscene)) parts.Add("cutscene " + t.Cutscene);
        if (!string.IsNullOrWhiteSpace(t.Event)) parts.Add("event " + t.Event + (t.When != null ? " (" + t.When + ")" : ""));
        if (!string.IsNullOrWhiteSpace(t.Collapse)) parts.Add("collapse " + t.Collapse);
        if (!string.IsNullOrWhiteSpace(t.Encounter)) parts.Add("encounter " + t.Encounter);
        if (t.Kill) parts.Add(t.When == "falling" ? "kill (a fall too far)" : "kill");
        if (t.EndChapter) parts.Add("end of chapter");
        if (t.Checkpoint) parts.Add(t.Order is int o ? $"checkpoint {o}" : "checkpoint");
        if (!string.IsNullOrWhiteSpace(t.GoToLevel)) parts.Add("go to " + t.GoToLevel);
        if (!string.IsNullOrWhiteSpace(t.Needs)) parts.Add("needs " + t.Needs);
        if (!string.IsNullOrWhiteSpace(t.Sets)) parts.Add("sets " + t.Sets);
        return string.Join(", ", parts);
    }

    void Fire(Zone z)
    {
        z.Done = true;
        var t = z.Thing;
        EventLog.Add("zone", "triggered", What(t));
        if (!string.IsNullOrWhiteSpace(t.Sets)) StoryState.SetFlag(t.Sets);   // before the story hears of it (it saves the flag)
        Fired?.Invoke(t);
        string name = t.Tag.Length > 0 ? t.Tag : "something";
        if (!string.IsNullOrWhiteSpace(t.Say)) Hud.SayWhenFree(t.Say);   // one line, or a conversation; after the line showing now
        if (!string.IsNullOrWhiteSpace(t.Collapse))
            foreach (var c in Scene?.Entities.OfType<Crumbling>() ?? Enumerable.Empty<Crumbling>()) c.Collapse(t.Collapse);
        if (!string.IsNullOrWhiteSpace(t.Event))
            foreach (var c in Scene?.Entities.OfType<Crumbling>() ?? Enumerable.Empty<Crumbling>()) c.StartEvent(t.Event, z.Box);
        if (!string.IsNullOrWhiteSpace(t.Encounter))
        {   // its guards join the fight; the last one down logs "encounter_clear" (Enemy.Die)
            var group = (Scene?.Entities.OfType<Enemy>() ?? Enumerable.Empty<Enemy>()).Where(e => e.Group == t.Encounter && e.Dormant && !e.WaitingForWave).ToList();   // reinforcements wait for their wave
            foreach (var e in group) e.Wake("encounter");
            if (group.Count == 0) EventLog.Add("zone", "encounter_empty", $"no waiting guards in group {t.Encounter}");
        }
        if (t.Kill && t.When == "falling") player.Doom();   // he dies when he hits the ground, not in the air
        else if (t.Kill) player.TakeDamage(1e6f);
        if (t.Checkpoint)
        {
            // a restart faces on along the way: the zone's turn, or else the way he was going when he touched it
            float yaw = t.Turn is int k ? k * MathF.PI / 2f : MathF.Atan2(player.Facing.X, player.Facing.Z);
            StoryState.SetCheckpoint(levelFile, player.Position, yaw);
            StoryLog.Add($"Checkpoint at {name}");
        }
        if (!string.IsNullOrWhiteSpace(t.GoToLevel))
        {
            string next = t.GoToLevel;
            string text = t.CutsceneText ?? "";
            var back = backToEditor;
            StoryLog.Add($"Touched {name}: going to {next}");
            EngineApp.Instance?.ChangeScene(() => text.Trim().Length > 0
                ? new LoadingScene(next, text, back)
                : new GameScene(next, backToEditor: back));
        }
    }
}
