using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>Restart points saved by checkpoint things, per level file.</summary>
public static class StoryState
{
    static readonly Dictionary<string, Vector3> checkpoints = new();

    public static Vector3? CheckpointFor(string levelFile) => checkpoints.TryGetValue(levelFile, out var p) ? p : null;
    public static void SetCheckpoint(string levelFile, Vector3 feet) => checkpoints[levelFile] = feet;
    public static void ClearCheckpoint(string levelFile) => checkpoints.Remove(levelFile);
}

/// <summary>
/// Makes things in the level do what their properties say when the player touches them (or walks
/// into them, for things that aren't solid): show a subtitle, save a checkpoint, go to another level.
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
        if (player.IsDead || zones.Count == 0) return;
        var body = Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight);
        foreach (var z in zones)
        {
            bool inside = body.Intersects(z.Box);
            if (inside && !z.Inside && !(z.Done && z.Thing.Once)) Fire(z);
            z.Inside = inside;
        }
    }

    void Fire(Zone z)
    {
        z.Done = true;
        var t = z.Thing;
        string name = t.Tag.Length > 0 ? t.Tag : "something";
        if (!string.IsNullOrWhiteSpace(t.Say)) Hud.Say(t.Say);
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
