using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Makes things in the level do what their properties say when the player touches them (or walks
/// into them, for things that aren't solid): show a subtitle, save a checkpoint, go to another level,
/// kill (a chasm), start a scripted event (Crumbling.StartEvent). Barks, hints and the chapter's end go to
/// the StoryDirector through Fired. A zone with When = "hanging" / "standing" waits until the player is.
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

    bool Ready(ThingData t) => t.When switch
    {
        "hanging" => player.State is PlayerState.Hanging or PlayerState.ClimbingUp,
        "standing" => player.State == PlayerState.Grounded,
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
        if (!string.IsNullOrWhiteSpace(t.Event)) parts.Add("event " + t.Event + (t.When != null ? " (" + t.When + ")" : ""));
        if (!string.IsNullOrWhiteSpace(t.Collapse)) parts.Add("collapse " + t.Collapse);
        if (t.Kill) parts.Add("kill");
        if (t.EndChapter) parts.Add("end of chapter");
        if (t.Checkpoint) parts.Add(t.Order is int o ? $"checkpoint {o}" : "checkpoint");
        if (!string.IsNullOrWhiteSpace(t.GoToLevel)) parts.Add("go to " + t.GoToLevel);
        return string.Join(", ", parts);
    }

    void Fire(Zone z)
    {
        z.Done = true;
        var t = z.Thing;
        EventLog.Add("zone", "triggered", What(t));
        Fired?.Invoke(t);
        string name = t.Tag.Length > 0 ? t.Tag : "something";
        if (!string.IsNullOrWhiteSpace(t.Say)) Hud.SayWhenFree(t.Say);   // one line, or a conversation; after the line showing now
        if (!string.IsNullOrWhiteSpace(t.Collapse))
            foreach (var c in Scene?.Entities.OfType<Crumbling>() ?? Enumerable.Empty<Crumbling>()) c.Collapse(t.Collapse);
        if (!string.IsNullOrWhiteSpace(t.Event))
            foreach (var c in Scene?.Entities.OfType<Crumbling>() ?? Enumerable.Empty<Crumbling>()) c.StartEvent(t.Event, z.Box);
        if (t.Kill) player.TakeDamage(1e6f);
        if (t.Checkpoint)
        {
            StoryState.SetCheckpoint(levelFile, player.Position);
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
