using System.Numerics;
using System.Text.Json;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

// ---------------------------------------------------------------- the story as data (Content/story.json)

public sealed class StoryData
{
    public Dictionary<string, CastData> Cast { get; set; } = new();
    public List<ChapterData> Chapters { get; set; } = new();
    public Dictionary<string, List<ShotData>> Cutscenes { get; set; } = new();
    public Dictionary<string, List<LineData>> Barks { get; set; } = new();
    public Dictionary<string, HintData> Hints { get; set; } = new();
}

public sealed class CastData { public string Name { get; set; } = ""; public string Color { get; set; } = "#F0ECE2"; }

public sealed class ChapterData
{
    public int Number { get; set; }
    public string Title { get; set; } = "";
    public string Level { get; set; } = "";
    public string Start { get; set; } = "";            // marker the hero starts at
    public string End { get; set; } = "";              // tag of the endChapter zone
    public int FirstCheckpoint { get; set; }
    public string? Intro { get; set; }
    public string? Outro { get; set; }
    public string? Objective { get; set; }             // the "what now" line at the chapter's start
    public List<ObjectiveData> Objectives { get; set; } = new();   // later ones, in order: a zone with that tag moves it on (never back)
}

public sealed class ObjectiveData
{
    public string Zone { get; set; } = "";
    public string Text { get; set; } = "";
    public string? Encounter { get; set; }   // instead of a zone: this guard group all down moves it on (the calm after a fight)
    public string? Sets { get; set; }        // a story flag set when this step is reached
    public string? Bark { get; set; }        // banter (story.json "barks") played when this step is reached
}

public sealed class ShotData
{
    public string From { get; set; } = "";
    public string? To { get; set; }
    public float Time { get; set; }
    public string? Ease { get; set; }                  // "inout" (default), "out", "linear"
    public float? Fov { get; set; }
    public string? Hero { get; set; }
    public string? Pose { get; set; }                  // with hero: a clip of his body held at its first frame there (e.g. "lie_to_idle")
    public float? PosePlay { get; set; }               // with pose: seconds into the shot the clip starts playing (else held)
    public bool PoseLoop { get; set; }                 // with pose: the clip plays round and round from the shot's start (asleep: "sleep")
    public float? Boom { get; set; }                   // seconds into the shot something hits the building: shake, dust, flash, flicker, the bang
    public string? PoseTo { get; set; }                // with pose and boom: the marker the blast throws him to (his hips land there)
    public string? Event { get; set; }                 // with boom: the level's scripted event it sets off (Crumbling.Events.cs), its flag set so it stays done
    public float? FadeIn { get; set; }
    public float? FadeOut { get; set; }
    public List<LineData> Lines { get; set; } = new();
}

public sealed class LineData
{
    public float At { get; set; }                      // cutscene lines: seconds into the shot
    public string Who { get; set; } = "";
    public string Text { get; set; } = "";
    public float? Hold { get; set; }
    public string? Id { get; set; }
}

public sealed class HintData
{
    public string Keys { get; set; } = "";
    public string Text { get; set; } = "";
    public string? Until { get; set; }          // stays up until done: an action (Jump, Fire...) or player state (Hanging...) or InCover, "|" between several
    public float? StuckAfter { get; set; }      // seconds in its zone without doing it: shown once more
    public string? StuckText { get; set; }      // what that second showing says (else Text)
    public string? Then { get; set; }           // the hint taught next, once this one is done (Aim, then Fire)
}

public static class Story
{
    static StoryData? data;
    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
    };

    /// <summary>Content/story.json (no file, or a broken one: no story, the game still plays its levels).</summary>
    public static StoryData Data => data ??= Load();

    static StoryData Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Content", "story.json");
        try { if (File.Exists(path)) return JsonSerializer.Deserialize<StoryData>(File.ReadAllText(path), Json) ?? new(); }
        catch (Exception ex) { StoryLog.Add("story.json didn't load: " + ex.Message); }
        return new StoryData();
    }

    public static ChapterData? Chapter(int n) => Data.Chapters.FirstOrDefault(c => c.Number == n);
    public static ChapterData? ForLevel(string levelFile) => Data.Chapters.FirstOrDefault(c => c.Level == Path.GetFileName(levelFile));

    /// <summary>"WADE: words": how a line goes to the subtitles (Hud splits the speaker off).</summary>
    public static string Say(LineData l) => (Data.Cast.TryGetValue(l.Who, out var c) ? c.Name : l.Who) + ": " + l.Text;

    internal static JsonSerializerOptions Options => Json;
}

// ---------------------------------------------------------------- where you are: the save

/// <summary>The save (the Roblox game's DataStore entry, same fields): chapter, furthest checkpoint, unlocked, done, found.</summary>
public sealed class StorySave
{
    public int Version { get; set; } = 2;
    public int Chapter { get; set; } = 1;
    public int Checkpoint { get; set; }                // its order number (0 = the chapter's start)
    public int Unlocked { get; set; } = 1;
    public int Objective { get; set; } = -1;          // the chapter's objective step (-1 = its opening one)
    public Dictionary<string, bool> Done { get; set; } = new();
    public Dictionary<string, bool> Found { get; set; } = new();
    public Dictionary<string, bool> Flags { get; set; } = new();   // story flags (level things' "sets"/"needs")
    public Dictionary<string, bool> Hints { get; set; } = new();   // control hints already taught: never taught again after a Continue
    public bool Finished { get; set; }                 // the last chapter's end was reached ("TO BE CONTINUED"): nothing to Continue till a New game

    [System.Text.Json.Serialization.JsonIgnore]
    public bool HasSave => Checkpoint > 0 || Done.Count > 0;
}

/// <summary>How the next chapter scene starts: its opening cutscene, or at a checkpoint (Continue).</summary>
public readonly record struct StoryBegin(int Chapter, bool Intro, int Checkpoint)
{
    public override string ToString() => FormattableString.Invariant($"{Chapter} {(Intro ? 1 : 0)} {Checkpoint}");
    public static StoryBegin? Parse(string s)
    {
        var p = s.Split(' ');
        return p.Length == 3 && int.TryParse(p[0], out int c) && int.TryParse(p[2], out int k) ? new StoryBegin(c, p[1] == "1", k) : null;
    }
}

/// <summary>Restart points saved by checkpoint things, per level file; and the save file.</summary>
public static class StoryState
{
    static readonly Dictionary<string, Vector3> checkpoints = new();
    static readonly Dictionary<string, float> checkpointYaws = new();   // the way a restart faces (Player.facingYaw)

    public static Vector3? CheckpointFor(string levelFile) => checkpoints.TryGetValue(levelFile, out var p) ? p : null;
    public static float? CheckpointYawFor(string levelFile) => checkpointYaws.TryGetValue(levelFile, out var y) ? y : null;
    public static void SetCheckpoint(string levelFile, Vector3 feet, float? yaw = null)
    {
        checkpoints[levelFile] = feet;
        if (yaw is float y) checkpointYaws[levelFile] = y; else checkpointYaws.Remove(levelFile);
    }
    public static void ClearCheckpoint(string levelFile)
    {
        checkpoints.Remove(levelFile); checkpointYaws.Remove(levelFile); objectives.Remove(levelFile); kits.Remove(levelFile);
        if (Playing == 0) Flags.Clear();   // a fresh test-play (editor, scenario) starts with no story so far; a chapter run keeps it
    }

    /// <summary>The guns and ammo held when the checkpoint was touched (GameScene): kept through a death like the checkpoint.</summary>
    static readonly Dictionary<string, PlayerShooting.Kit> kits = new();
    public static PlayerShooting.Kit? KitFor(string levelFile) => kits.TryGetValue(levelFile, out var k) ? k : null;
    public static void SetKit(string levelFile, PlayerShooting.Kit kit) => kits[levelFile] = kit;

    /// <summary>The objective step reached in a level: kept through a death like the checkpoint.</summary>
    static readonly Dictionary<string, int> objectives = new();
    public static int? ObjectiveFor(string levelFile) => objectives.TryGetValue(levelFile, out var o) ? o : null;
    public static void SetObjective(string levelFile, int step) => objectives[levelFile] = step;

    /// <summary>Story flags ("talked_to_wade", "took_note"): set by level things' "sets", read by their "needs" gates.
    /// Kept through deaths for the session; a chapter run also puts them in the save (written at its next autosave).</summary>
    public static readonly HashSet<string> Flags = new();
    public static bool HasFlag(string? name) => string.IsNullOrWhiteSpace(name) || Flags.Contains(name.Trim());
    public static bool Cleared(string? group) => !string.IsNullOrWhiteSpace(group) && Flags.Contains(group.Trim() + "_clear");
    public static void SetFlag(string name)
    {
        name = name.Trim();
        if (name.Length == 0 || !Flags.Add(name)) return;
        if (Playing != 0) Save.Flags[name] = true;
        StoryLog.Add("Flag: " + name);
        EventLog.Add("Story", "flag", name);
    }

    /// <summary>Set by the launcher or a chapter's end; the next chapter scene takes it (and recordings keep it).</summary>
    public static StoryBegin? Pending;

    /// <summary>The save file. Background runs (scenarios, replays, bots) never touch it: they save to memory instead,
    /// through the same code, so saving and Continue can be tested and a run never depends on this machine's save.</summary>
    public static string SavePath = Path.Combine(AppContext.BaseDirectory, "Saves", "story_save.json");
    static string? memory;          // background runs: the "file"
    static StorySave? save;
    static bool canWrite = true;    // false when the file was there but couldn't be read: never overwrite it

    public static StorySave Save => save ??= Read();

    /// <summary>Tests: true forces the file (and SavePath) even in a background run.</summary>
    public static bool? UseFile;
    static bool InMemory => !(UseFile ?? !Input.Headless);

    /// <summary>The chapter a New game / Continue started in this run: only then does the game save (an editor test-play
    /// or a replay of a chapter level never writes over the player's save).</summary>
    public static int Playing;

    static StorySave Read()
    {
        canWrite = true;
        try
        {
            string? text = InMemory ? memory : File.Exists(SavePath) ? File.ReadAllText(SavePath) : null;
            if (text == null) return new StorySave();
            return Clean(JsonSerializer.Deserialize<StorySave>(text, Story.Options));
        }
        catch (Exception ex)
        {
            canWrite = false;
            StoryLog.Add($"The save couldn't be read ({ex.Message}): this session won't be saved");
            return new StorySave();
        }
    }

    static StorySave Clean(StorySave? s)
    {
        var d = new StorySave();
        if (s == null) return d;
        if (Story.Chapter(s.Chapter) != null) d.Chapter = s.Chapter;
        d.Checkpoint = Math.Max(0, s.Checkpoint);
        d.Unlocked = Math.Clamp(s.Unlocked, 1, 99);
        d.Objective = Math.Max(-1, s.Objective);
        d.Finished = s.Finished;
        foreach (var (k, v) in s.Done ?? new()) if (v) d.Done[k] = true;
        foreach (var (k, v) in s.Found ?? new()) if (v) d.Found[k] = true;
        foreach (var (k, v) in s.Flags ?? new()) if (v) d.Flags[k] = true;
        foreach (var (k, v) in s.Hints ?? new()) if (v) d.Hints[k] = true;
        return d;
    }

    /// <summary>Writes the save (whole file, then swapped in: a crash mid-write never leaves half a save).</summary>
    public static bool Write()
    {
        if (!canWrite) return false;
        string json = JsonSerializer.Serialize(Save, Story.Options);
        if (InMemory) { memory = json; return true; }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath)!);
            string tmp = SavePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, SavePath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            StoryLog.Add("Autosave failed: " + ex.Message);
            return false;
        }
    }

    /// <summary>Forget what's loaded and read the save again: exactly like quitting and starting the game again.</summary>
    public static void Reload() => save = null;
}

// ---------------------------------------------------------------- playing it

/// <summary>
/// Plays the story in a chapter's level (Content/story.json): the opening and closing cutscenes (the camera moving
/// between named markers, the hero placed, lines as subtitles, fades, cinema bars, press twice to skip), the chapter
/// card, autosaving at checkpoints, finishing the chapter, banter zones (barks) and control hints.
/// While a cutscene plays the player's controls are off (Input.Blocked) and the scene's camera is CutsceneCamera.
/// </summary>
public sealed class StoryDirector : Entity, IStoryDebug
{
    readonly LevelData level;
    readonly string levelFile;
    readonly Player player;
    readonly PhysicsWorld world;
    readonly Dictionary<string, MarkerData> markers;
    public ChapterData? Chapter { get; }

    // the cutscene playing
    List<ShotData>? shots;
    string cutsceneId = "";
    int shot;
    float shotTime;
    int nextLine;
    Action? afterCutscene;
    float skipArmed = -1f;          // seconds since the first press, or -1
    public Camera3D? CutsceneCamera { get; private set; }
    public bool InCutscene => shots != null;
    /// <summary>0..1: the letterbox bars (eases in and out with a cutscene; the depth of field follows it).</summary>
    public float Bars => bars;
    public bool Busy => InCutscene || ending;    // controls off

    // the screen: black (0 clear .. 1 black) easing toward a target, cinema bars, the chapter card, hint, autosave
    float black, blackTarget, blackRate = 1f, bars;
    (string Top, string Title, string Bottom)? card;
    float cardTime = -1f, cardHold;
    HintData? hint;
    float hintTime = -1f;
    // the hint being taught: shown until its Until is done (or 30 s), and shown once more after StuckAfter s in its zone
    const float HintShow = 6.8f, HintMax = 30f;
    float hintEnd = HintShow, hintStuck;
    string hintText = "", hintId = "";
    HintData? hintGoal;
    Aabb? hintZone;
    bool hintDone, hintRestuck;
    (string Id, Aabb? Zone)? pendingHint;   // one hint waiting while another, a cutscene or the chapter card is up
    bool HintFree => (hint == null || hintDone) && !InCutscene && card == null;   // a done one fading out gives way
    float autosaveTime = -1f;
    bool ending;
    // the objective line, top left: bright for a while after it changes, then faint
    int objectiveStep = -1;
    float objectiveTime = -1f;
    const float ObjectiveBright = 8f;
    string Objective => Chapter == null ? "" : objectiveStep >= 0 ? Chapter.Objectives[objectiveStep].Text : Chapter.Objective ?? "";

    // banter
    List<LineData>? bark;
    int barkLine;
    float barkTimer;
    bool barkWaited;
    static readonly HashSet<string> spokenBarks = new(), shownHints = new(), spokenCutscenes = new();   // once a session, like the Roblox game

    bool begun;
    WadeNpc? wade;

    /// <summary>Actions that still work while a cutscene has the controls (skipping, pausing, dev keys).</summary>
    internal static readonly HashSet<string> passThrough = new()
    {
        GameActions.Confirm, GameActions.ReleaseMouse, GameActions.ToggleDebug, GameActions.ToggleDebugMenu,
        GameActions.ToggleColliders, GameActions.ReloadLevel, GameActions.BackToEditor, GameActions.NextLevel,
    };

    public StoryDirector(LevelData level, string levelFile, Player player, PhysicsWorld world)
    {
        this.level = level;
        this.levelFile = levelFile;
        this.player = player;
        this.world = world;
        markers = level.Markers.Where(m => m.Name.Length > 0).GroupBy(m => m.Name).ToDictionary(g => g.Key, g => g.First());
        Chapter = Story.ForLevel(levelFile);
        Input.Blocked = null;
    }

    // ---------------------------------------------------------------- beginning and ending a chapter

    /// <summary>The launcher's New game / Continue: start the chapter's level the way the save says.</summary>
    public static Scene StartChapter(int number, bool intro, int checkpoint = 0)
    {
        var ch = Story.Chapter(number) ?? throw new InvalidOperationException($"no chapter {number} in story.json");
        StoryState.Pending = new StoryBegin(number, intro, checkpoint);
        StoryState.Playing = number;
        var s = StoryState.Save;
        s.Chapter = number;
        s.Finished = false;
        if (intro) { s.Checkpoint = 0; s.Objective = -1; }
        if (intro && number == Story.Data.Chapters.Min(c => c.Number))
        {   // a new game forgets the story so far (and teaches again, and says it all again)
            s.Flags.Clear(); s.Hints.Clear();
            spokenBarks.Clear(); spokenCutscenes.Clear();
        }
        StoryState.Flags.Clear();
        StoryState.Flags.UnionWith(s.Flags.Keys);
        shownHints.Clear();
        shownHints.UnionWith(s.Hints.Keys);
        return new GameScene(ch.Level);
    }

    /// <summary>The launcher's Continue.</summary>
    public static Scene Continue() => StartChapter(StoryState.Save.Chapter, intro: false, StoryState.Save.Checkpoint);

    void Begin()
    {
        begun = true;
        if (WadeNpc.For(level, player, world, () => Busy) is { } w) Scene?.Add(wade = w);
        if (Chapter == null) return;
        if (StoryState.Pending is not StoryBegin b || b.Chapter != Chapter.Number)
        {
            SetObjective(StoryState.ObjectiveFor(levelFile) ?? -1, quiet: true);   // a restart keeps it
            return;
        }
        StoryState.Pending = null;
        SetObjective(b.Intro ? -1 : StoryState.Save.Objective, quiet: true);
        StoryLog.Add($"Chapter {Chapter.Number} \"{Chapter.Title}\": {(b.Intro ? "from the start" : $"continue at checkpoint {b.Checkpoint}")}");
        EventLog.Add("Story", "chapter begins", $"{Chapter.Number} intro={b.Intro} checkpoint={b.Checkpoint}");
        var cp = b.Intro || b.Checkpoint == Chapter.FirstCheckpoint ? null
            : level.Boxes.FirstOrDefault(t => t.Checkpoint && t.Order == b.Checkpoint);
        if (cp != null)
        {
            // the bottom of the checkpoint zone, facing on along the way (its turn)
            var feet = new Vector3(cp.Position[0], cp.Position[1] - cp.Size[1] / 2f, cp.Position[2]);
            player.TeleportTo(feet);
            float yaw = (cp.Turn ?? 0) * MathF.PI / 2f;
            player.FaceDirection(new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw)));
            StoryState.SetCheckpoint(levelFile, feet, yaw);
        }
        else PlaceHero(Chapter.Start);
        black = 1f;
        if (b.Intro && Chapter.Intro != null && Story.Data.Cutscenes.ContainsKey(Chapter.Intro))
            Play(Chapter.Intro, () => { PlaceHero(Chapter.Start); FadeTo(0f, 1f); ShowChapterCard(); });
        else { FadeTo(0f, 1f); ShowChapterCard(); }
    }

    void ShowChapterCard()
    {
        if (Chapter == null) return;
        card = (Spaced($"CHAPTER {Chapter.Number}"), Chapter.Title, "");
        cardTime = 0f;
        cardHold = 4f;
    }

    /// <summary>Reached the end zone: the next chapter unlocks, the game saves, the closing cutscene plays.</summary>
    public void FinishChapter()
    {
        if (Chapter == null || ending) return;
        ending = true;
        int n = Chapter.Number;
        var next = Story.Chapter(n + 1);
        if (Saving)
        {
            var s = StoryState.Save;
            s.Done[n.ToString()] = true;
            s.Unlocked = Math.Max(s.Unlocked, n + 1);
            if (next != null) { s.Chapter = n + 1; s.Checkpoint = 0; s.Objective = -1; }
            else s.Finished = true;   // the story's end: the launcher offers no Continue (it would replay the last checkpoint)
            Autosave();
        }
        StoryLog.Add($"Chapter {n} finished" + (next != null ? $"; chapter {n + 1} unlocked" : ""));
        EventLog.Add("Story", "chapter finished", n.ToString());
        Bark(null);
        Input.Blocked = a => !passThrough.Contains(a);
        void Card()
        {
            FadeTo(1f, 1f);
            card = (Spaced($"CHAPTER {n} COMPLETE"), Chapter.Title, next == null ? "TO BE CONTINUED" : "");
            cardTime = 0f;
            cardHold = 5f;
            afterCard = () =>
            {
                Input.Blocked = null;
                if (next != null) EngineApp.Instance?.ChangeScene(() => StartChapter(next.Number, intro: true));
                else EngineApp.Instance?.ChangeScene(() => new LauncherScene());
            };
        }
        if (Chapter.Outro != null && Story.Data.Cutscenes.ContainsKey(Chapter.Outro)) Play(Chapter.Outro, Card);
        else Card();
    }
    Action? afterCard;

    bool Saving => Chapter != null && StoryState.Playing == Chapter.Number;

    void Autosave()
    {
        bool ok = StoryState.Write();
        ShowSave(ok ? "AUTOSAVING" : "SAVE FAILED");
        EventLog.Add("Story", "autosaved", ok ? $"chapter {StoryState.Save.Chapter} checkpoint {StoryState.Save.Checkpoint}" : "FAILED");
    }

    /// <summary>A save with no "autosaving" corner (objective moved on, a flag set): only a failure shows.</summary>
    void QuietSave() { if (!StoryState.Write()) { ShowSave("SAVE FAILED"); EventLog.Add("Story", "autosaved", "FAILED"); } }

    /// <summary>The bottom-left corner: "AUTOSAVING", "CHECKPOINT" (a restart point, nothing written) or "SAVE FAILED".</summary>
    void ShowSave(string label) { saveLabel = label; autosaveTime = 0f; }
    string saveLabel = "AUTOSAVING";
    float age;   // seconds this scene has played
    bool checkpointAfterFight;   // an objective's fight was just won: a restart point where he next stands on the ground

    // ---------------------------------------------------------------- what the zones tell it (StoryTriggers.Fired)

    public void OnZone(ThingData t)
    {
        if (!begun) Begin();   // a restart inside a zone (a won fight's checkpoint) fires it first frame: the kept objective must be back before it's compared
        int step = Chapter == null || ending || string.IsNullOrEmpty(t.Tag) ? -1 : Chapter.Objectives.FindIndex(o => o.Zone == t.Tag);
        if (step > objectiveStep)
        {
            SetObjective(step);
            if (Saving && !(t.Checkpoint && t.Order > StoryState.Save.Checkpoint)) QuietSave();   // a checkpoint autosaves it just below
        }
        else if (Saving && !string.IsNullOrWhiteSpace(t.Sets) && !(t.Checkpoint && t.Order > StoryState.Save.Checkpoint)) QuietSave();   // the flag StoryTriggers just set
        if (t.Checkpoint && t.Order is int order && Saving && order > StoryState.Save.Checkpoint && !ending)
        {
            // only ever forward; the save keeps the chapter and the furthest checkpoint
            StoryState.Save.Chapter = Chapter!.Number;
            StoryState.Save.Checkpoint = order;
            Autosave();
        }
        else if (t.Checkpoint && !ending && age > 1f)
        {   // a restart point all the same (StoryTriggers set it): say so, so a death feels mild (not the one you start in)
            ShowSave("CHECKPOINT");
            EventLog.Add("Story", "checkpoint", t.Tag);
        }
        if (!string.IsNullOrWhiteSpace(t.Bark) && spokenBarks.Add(t.Bark))
        {
            if (Story.Data.Barks.TryGetValue(t.Bark, out var lines)) Bark(lines);
            else StoryLog.Add($"No bark \"{t.Bark}\" in story.json");
        }
        if (!string.IsNullOrWhiteSpace(t.Hint) && !shownHints.Contains(t.Hint) && Story.Data.Hints.ContainsKey(t.Hint))
            QueueHint(t.Hint, LevelLoader.Behaviors(level).Where(b => b.Thing == t).Select(b => (Aabb?)b.Zone).FirstOrDefault());
        if (!string.IsNullOrWhiteSpace(t.Cutscene) && !InCutscene && !ending && spokenCutscenes.Add(t.Cutscene))
        {
            // a beat in the middle of a chapter (a vista, a reveal before a fight); the hero stays where he is unless a shot places him
            if (Story.Data.Cutscenes.ContainsKey(t.Cutscene)) Play(t.Cutscene, () => FadeTo(0f, 0.6f));   // back from black after a skip
            else StoryLog.Add($"No cutscene \"{t.Cutscene}\" in story.json");
        }
        if (t.EndChapter && Chapter != null && (Chapter.End.Length == 0 || Chapter.End == t.Tag)) FinishChapter();
    }

    /// <summary>The objective line moves to a step of the chapter's list (-1 = its opening line); kept for a restart and in the save.</summary>
    void SetObjective(int step, bool quiet = false)
    {
        if (Chapter == null) return;
        objectiveStep = Math.Min(step, Chapter.Objectives.Count - 1);
        StoryState.SetObjective(levelFile, objectiveStep);
        if (Saving) StoryState.Save.Objective = objectiveStep;
        string text = Objective;
        if (text.Length == 0) return;
        objectiveTime = 0f;
        if (!quiet) StoryLog.Add("Objective: " + text);
        EventLog.Add("Story", "objective", text);
    }

    /// <summary>An objective step that waits for a fight ("encounter": a guard group): once every guard of that group is
    /// down, the line moves on, its flag is set and its after-fight banter plays. Never back; a group with nobody in the
    /// level never clears.</summary>
    void CheckEncounters()
    {
        if (Chapter == null || ending || Scene == null) return;
        for (int i = objectiveStep + 1; i < Chapter.Objectives.Count; i++)
        {
            var o = Chapter.Objectives[i];
            if (string.IsNullOrWhiteSpace(o.Encounter)) continue;
            bool any = false, standing = false;
            foreach (var e in Scene.Entities.OfType<Enemy>())
                if (e.Group == o.Encounter) { any = true; standing |= !e.IsDefeated; }
            if (!any || standing) continue;
            SetObjective(i);
            if (!string.IsNullOrWhiteSpace(o.Sets)) StoryState.SetFlag(o.Sets);
            // shortcut: only fights that are an objective's "encounter" move the restart point; hook Enemy.Die's encounter_clear for any group
            checkpointAfterFight = true;   // a death now restarts here, not before the fight (tip "Checkpoints, restarts and runbacks")
            if (!string.IsNullOrWhiteSpace(o.Bark))
            {
                if (Story.Data.Barks.TryGetValue(o.Bark, out var lines)) Bark(lines);
                else StoryLog.Add($"No bark \"{o.Bark}\" in story.json");
            }
            if (Saving) QuietSave();
            return;
        }
    }

    /// <summary>Banter: its lines one after another as subtitles (a newer one, or a cutscene, cuts it off).</summary>
    void Bark(List<LineData>? lines)
    {
        bark = lines;
        barkLine = 0;
        barkTimer = 0f;
        barkWaited = false;
        if (lines != null) EventLog.Add("Story", "bark", lines.Count + " lines");
    }

    // ---------------------------------------------------------------- cutscenes

    public void Play(string id, Action? after = null)
    {
        if (!Story.Data.Cutscenes.TryGetValue(id, out var list) || list.Count == 0) { after?.Invoke(); return; }
        shots = list;
        cutsceneId = id;
        afterCutscene = after;
        if (afterCard == null) { card = null; cardTime = -1f; }   // a cutscene cuts the chapter card off
        Bark(null);
        Hud.Clear();
        Input.Blocked = a => !passThrough.Contains(a);
        StartShot(0);
        StoryLog.Add($"Cutscene {id} ({list.Count} shots)");
        EventLog.Add("Story", "cutscene", id);
    }

    void StartShot(int i)
    {
        shot = i;
        shotTime = 0f;
        boomedShot = -1;
        nextLine = 0;
        var s = shots![i];
        if (i == 0 || s.FadeIn != null) { black = 1f; FadeTo(0f, s.FadeIn ?? 0.8f); }
        player.CutscenePose = null;
        if (s.Hero != null && s.Pose != null) PoseHero(s.Hero, s.Pose, s.PoseLoop);
        else if (s.Hero != null) PlaceHero(s.Hero);
        UpdateCamera();
    }

    /// <summary>The hero drawn in a pose at a marker (its spot under his hips, its look the clip's facing):
    /// drawing only, his body stays where it is, so play and replays never change.</summary>
    void PoseHero(string marker, string clip, bool loop)
    {
        if (!markers.TryGetValue(marker, out var m)) { StoryLog.Add($"No marker \"{marker}\" in this level"); return; }
        var look = LevelLoader.ToVector3(m.Look);
        player.CutscenePose = (clip, LevelLoader.ToVector3(m.Position), MathF.Atan2(look.X, look.Z), 0f, 0f, loop);
    }

    // ---------------------------------------------------------------- the boom (a shot's "boom", "poseTo", "posePlay")

    const float ThrowTime = 0.45f, ThrowHop = 0.16f, ThrowRoll = 38f, FlickerTime = 1.3f, DustTime = 3.5f;
    int boomedShot = -1;   // the shot whose boom has gone off
    float boomAge = -1f;   // s since the last boom (-1: none yet); it carries on across shots
    Vector3 boomAt;        // over the room it shook: the dust falls round here
    float boomCeiling, boomFloor;
    int dustLeft;
    /// <summary>For scenarios: how many booms have gone off, and whether the blast's throw has landed.</summary>
    public int Booms { get; private set; }
    public bool Thrown { get; private set; }
    /// <summary>Set by GameScene: where the dust falls.</summary>
    public ShotEffects? Effects { get; set; }
    /// <summary>Set by GameScene: sets off a scripted event by name (a shot's "event").</summary>
    public Action<string>? StartEvent { get; set; }

    void GoBoom(ShotData s) =>
        Crash(s.Hero != null && markers.TryGetValue(s.Hero, out var m) ? LevelLoader.ToVector3(m.Position) : player.Position, s.Event);

    /// <summary>Something hits the building, over the room at `at`: the bang, a shake, the flash, the lights flicker, the
    /// ceiling's dust; ev: the level's scripted event it sets off too (its flag set so it stays done).</summary>
    void Crash(Vector3 at, string? ev)
    {
        Booms++;
        if (ev is { Length: > 0 }) { StartEvent?.Invoke(ev); StoryState.SetFlag(ev); }
        boomAge = 0f;
        boomAt = at;
        boomFloor = world.Raycast(at + Vector3.UnitY * 0.3f, -Vector3.UnitY, 4f, out float down, out _, c => c.Solid) ? at.Y + 0.3f - down : at.Y - 0.4f;
        boomCeiling = world.Raycast(at, Vector3.UnitY, 6f, out float up, out _, c => c.Solid) ? at.Y + up : boomFloor + 2.8f;
        dustLeft = 140;
        Juice.Shake(0.95f);
        // the blast's glow through the room: orange, from up behind the sofa's wall where it hit
        LightEngine.AddFlash(at + new Vector3(0f, boomCeiling - at.Y - 0.3f, -1.2f), new Vector3(1f, 0.6f, 0.3f), 6f, 10f, 0.9f);
        Effects?.CeilingDust(boomAt, 1.8f, 1.3f, boomCeiling, boomFloor, 50);
        EventLog.Add("Story", "boom", FormattableString.Invariant($"at {at.X:0.0} {at.Y:0.0} {at.Z:0.0}"));   // GameAudio: the bang
    }

    /// <summary>The boom's after-effects (any shot): the screen's lights flickering, dust still sifting down a while.</summary>
    void StepBoom(float dt)
    {
        if (boomAge < 0f) return;
        boomAge += dt;
        if (boomAge < DustTime && dustLeft > 0 && Effects != null)
        {
            int n = Math.Min(dustLeft, (int)MathF.Ceiling(3f * (1f - boomAge / DustTime)));
            Effects.CeilingDust(boomAt, 1.8f, 1.3f, boomCeiling, boomFloor, n);
            dustLeft -= n;
        }
    }

    /// <summary>0..1 how dark the lights' flicker makes the screen just now (a few uneven blinks, then steady).</summary>
    float Flicker => boomAge is >= 0.05f and < FlickerTime
        ? (MathF.Sin(boomAge * 41f) * MathF.Sin(boomAge * 17f + 1f) > 0.25f ? 0.55f * (1f - boomAge / FlickerTime) : 0f) : 0f;

    /// <summary>A shot's pose this frame: held, playing from "posePlay", or thrown by the boom from the hero's marker
    /// to "poseTo" (a hop, rolled toward the floor, over ThrowTime).</summary>
    void StepPose(ShotData s)
    {
        if (player.CutscenePose is not { } cp || s.Hero == null || !markers.TryGetValue(s.Hero, out var m)) return;
        float t = s.PoseLoop ? shotTime : s.PosePlay is float pp ? MathF.Max(0f, shotTime - pp) : 0f;
        Vector3 at = LevelLoader.ToVector3(m.Position);
        float roll = 0f;
        if (s.Boom is float b && s.PoseTo != null && shotTime >= b && markers.TryGetValue(s.PoseTo, out var to))
        {
            float u = Math.Clamp((shotTime - b) / ThrowTime, 0f, 1f);
            Vector3 end = LevelLoader.ToVector3(to.Position);
            float side = 1f - (1f - u) * (1f - u);   // thrown out fast, slowing
            at = Vector3.Lerp(at, end, side) with { Y = MathUtil.Lerp(at.Y, end.Y, u * u) + ThrowHop * 4f * u * (1f - u) };
            roll = ThrowRoll * MathF.Sin(MathF.PI * u);
            if (u >= 1f && !Thrown) { Thrown = true; Juice.Shake(0.35f); EventLog.Add("Story", "thrown", s.PoseTo); }
        }
        player.CutscenePose = (cp.Clip, at, cp.Yaw, t, roll, cp.Loop);
    }

    void EndCutscene()
    {
        EventLog.Add("Story", "cutscene ended", cutsceneId);
        shots = null;
        CutsceneCamera = null;
        player.CutscenePose = null;
        Hud.Clear();
        if (!ending) Input.Blocked = null;
        var after = afterCutscene;
        afterCutscene = null;
        after?.Invoke();
    }

    /// <summary>The hero stands at a marker (on the ground under it), facing its look.</summary>
    void PlaceHero(string marker)
    {
        if (!markers.TryGetValue(marker, out var m)) { StoryLog.Add($"No marker \"{marker}\" in this level"); return; }
        var at = LevelLoader.ToVector3(m.Position);
        // Roblox markers for people sit at the hip (the root part); the feet go on whatever is under it
        if (world.Raycast(at + new Vector3(0f, 0.3f, 0f), -Vector3.UnitY, 3.5f, out float d, out _, c => c.Solid)) at.Y += 0.3f - d;
        // Roblox anchored the hero there, touching furniture or not. Here a body overlapping a desk's edge is pushed up
        // onto it, so back away from what he faces until he stands clear (at most 0.6 m).
        var look = LevelLoader.ToVector3(m.Look);
        var back = new Vector3(-look.X, 0f, -look.Z);
        if (back.LengthSquared() > 1e-4f)
        {
            back = Vector3.Normalize(back);
            for (int i = 1; i <= 6 && !world.IsBoxFree(at + new Vector3(0f, 0.05f, 0f), GameSettings.PlayerRadius, GameSettings.PlayerHeight - 0.05f); i++)
                at += back * 0.1f;
        }
        player.TeleportTo(at);
        player.FaceDirection(look);
    }

    static float Ease(string? name, float t) => name?.ToLowerInvariant() switch
    {
        "linear" => t,
        "out" => 1f - MathF.Pow(1f - t, 3f),
        _ => t * t * (3f - 2f * t),
    };

    void UpdateCamera()
    {
        var s = shots![shot];
        if (!markers.TryGetValue(s.From, out var a)) { CutsceneCamera = null; return; }
        var b = s.To != null && markers.TryGetValue(s.To, out var mb) ? mb : a;
        float u = Ease(s.Ease, s.Time > 0f ? Math.Clamp(shotTime / s.Time, 0f, 1f) : 1f);
        var pos = Vector3.Lerp(LevelLoader.ToVector3(a.Position), LevelLoader.ToVector3(b.Position), u);
        var look = Vector3.Lerp(Dir(a.Look), Dir(b.Look), u);
        look = look.LengthSquared() > 1e-6f ? Vector3.Normalize(look) : Dir(a.Look);
        var right = Vector3.Cross(look, Vector3.UnitY);
        if (right.LengthSquared() > 1e-6f) pos += Juice.ShakeOffset(Vector3.Normalize(right), Vector3.UnitY);   // a boom shakes the shot too
        CutsceneCamera = new Camera3D(pos, pos + look, Vector3.UnitY, s.Fov ?? 50f, CameraProjection.Perspective);
    }

    static Vector3 Dir(float[] v) { var d = LevelLoader.ToVector3(v); return d.LengthSquared() > 1e-6f ? Vector3.Normalize(d) : Vector3.UnitZ; }

    // ---------------------------------------------------------------- per frame

    public override void FixedUpdate(float dt)
    {
        if (!begun) Begin();
        black = blackTarget > black ? MathF.Min(blackTarget, black + dt * blackRate) : MathF.Max(blackTarget, black - dt * blackRate);
        bars = Math.Clamp(bars + (InCutscene ? dt / 0.6f : -dt / 0.4f), 0f, 1f);
        if (hintTime >= 0f && (hintTime += dt) > hintEnd) { hint = null; hintTime = -1f; }
        UpdateHint(dt);
        if (pendingHint is { } waiting && HintFree) { pendingHint = null; TeachHint(waiting.Id, waiting.Zone); }
        CheckEncounters();
        if (checkpointAfterFight && player.State == PlayerState.Grounded && !player.IsDead && !ending)
        {   // on his feet, not mid-vault or hanging off something: the restart point (the save's checkpoint stays the last arch)
            checkpointAfterFight = false;
            StoryState.SetCheckpoint(levelFile, player.Position, MathF.Atan2(player.Facing.X, player.Facing.Z));
            ShowSave("CHECKPOINT");
            StoryLog.Add("Checkpoint: the fight is won");
            EventLog.Add("Story", "checkpoint", "encounter");
        }
        CheckEventHints();
        if (autosaveTime >= 0f && (autosaveTime += dt) > 2.65f) autosaveTime = -1f;
        age += dt;
        if (objectiveTime >= 0f && !InCutscene && card == null) objectiveTime += dt;   // its bright time starts once it can be seen
        if (cardTime >= 0f)
        {
            cardTime += dt;
            if (cardTime > cardHold + 2.2f) { cardTime = -1f; card = null; var then = afterCard; afterCard = null; then?.Invoke(); }
        }
        StepBoom(dt);
        if (InCutscene) UpdateCutscene(dt);
        else if (bark != null) UpdateBark(dt);
    }

    /// <summary>Press twice to skip: the first press arms it for 2 s. (Read once a frame: a frame can hold 0 or 2 physics steps.)</summary>
    public override void Update(float dt)
    {
        if (!InCutscene) { skipArmed = -1f; return; }
        if (skipArmed >= 0f && (skipArmed += dt) > 2f) skipArmed = -1f;
        if (!Input.IsPressed(GameActions.Confirm)) return;
        if (skipArmed < 0f) { skipArmed = 0f; return; }
        EventLog.Add("Story", "cutscene skipped", cutsceneId);
        black = 1f;
        FadeTo(1f, 1f);
        skipArmed = -1f;
        EndCutscene();
    }

    void UpdateCutscene(float dt)
    {
        var s = shots![shot];
        shotTime += dt;
        if (s.Boom is float bt && shotTime >= bt && boomedShot != shot) { boomedShot = shot; GoBoom(s); }
        if (s.PosePlay is float pp && shotTime >= pp && shotTime - dt < pp) EventLog.Add("Story", "gets up", s.Hero ?? "");   // GameAudio
        StepPose(s);
        while (nextLine < s.Lines.Count && shotTime >= s.Lines[nextLine].At)
        {
            var l = s.Lines[nextLine++];
            Hud.Say(Story.Say(l), l.Hold ?? 2.5f);
            EventLog.Add("Story", "line", l.Id ?? l.Text);
        }
        if (s.FadeOut is float fo && shotTime > s.Time - fo && blackTarget < 1f) FadeTo(1f, fo);
        if (shotTime >= s.Time)
        {
            if (shot + 1 < shots.Count) StartShot(shot + 1);
            else { EndCutscene(); return; }
        }
        UpdateCamera();
    }

    void UpdateBark(float dt)
    {
        barkTimer -= dt;
        if (barkTimer > 0f) return;
        if (barkLine >= bark!.Count) { bark = null; return; }
        var l = bark[barkLine];
        if (l.At > 0f && !barkWaited) { barkWaited = true; barkTimer = l.At; return; }   // a bark line's "at": a pause before it
        barkWaited = false;
        barkLine++;
        barkTimer = l.Hold ?? 3f;
        Hud.Say(Story.Say(l), barkTimer);
    }

    /// <summary>Hints taught at the moment they matter rather than by a zone: Reload when the magazine runs dry with
    /// spare rounds, Cover the first time he's hit with cover beside him. Each still shows once (shownHints).</summary>
    void CheckEventHints()
    {
        if (Busy || Scene == null) return;
        shooting ??= Scene.Entities.OfType<PlayerShooting>().FirstOrDefault();
        if (shooting is { Magazine: 0, Reserve: > 0 } && !shownHints.Contains("Reload")) QueueHint("Reload", null);
        bool hurt = player.Health < lastHealth;
        lastHealth = player.Health;
        if (hurt && !player.IsDead && player.CoverAvailable && !shownHints.Contains("Cover")) QueueHint("Cover", null);
    }
    PlayerShooting? shooting;
    float lastHealth = float.MaxValue;

    /// <summary>Teach it now, or hold it (one slot, first come) until the hint box, cutscene and card are clear.</summary>
    void QueueHint(string id, Aabb? zone)
    {
        if (HintFree) TeachHint(id, zone);
        else pendingHint ??= (id, zone);   // a second one waiting is dropped untaught: its zone teaches it next time
    }

    void TeachHint(string id, Aabb? zone)
    {
        if (!shownHints.Add(id) || !Story.Data.Hints.TryGetValue(id, out var h)) return;
        hintGoal = h;
        hintId = id;
        hintDone = hintRestuck = false;
        hintStuck = 0f;
        hintZone = zone;
        ShowHint(h.Text);
        EventLog.Add("Story", "hint", id);
        if (Saving) { StoryState.Save.Hints[id] = true; QuietSave(); }   // taught once, even after quitting (only once seen)
    }

    void ShowHint(string text)
    {
        hint = hintGoal;
        hintText = text;
        hintTime = 0f;
        hintEnd = hintGoal?.Until != null ? HintMax : HintShow;
    }

    /// <summary>A context hint: gone once its action is done; once more if he stays in its zone without doing it.</summary>
    void UpdateHint(float dt)
    {
        if (hintGoal == null || hintDone) return;
        // read it first: a key already held as he walks in (Move, Aim) mustn't wipe it on its first frame
        if ((hintTime < 0f || hintTime > 1f) && HintDoneNow(hintGoal.Until))
        {
            hintDone = true;
            if (hintTime >= 0f) hintEnd = MathF.Min(hintEnd, hintTime + 0.5f);   // fade out now
            EventLog.Add("Story", "hint done", hintId);
            if (hintGoal.Then is { } next && !shownHints.Contains(next)) pendingHint ??= (next, null);   // shown as this one fades
            return;
        }
        if (hintGoal.StuckAfter is not float after || hintRestuck || hintZone is not Aabb z) return;
        if (!z.Intersects(Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight))) return;
        if ((hintStuck += dt) < after) return;
        hintRestuck = true;
        ShowHint(hintGoal.StuckText ?? hintGoal.Text);
        EventLog.Add("Story", "hint", hintId + " (stuck)");
    }

    bool HintDoneNow(string? until) => until != null && until.Split('|').Any(u =>
        u.Trim() == "InCover" ? player.InCover :
        Enum.TryParse<PlayerState>(u.Trim(), out var s) ? player.State == s : Input.IsDown(u.Trim()) || Input.IsPressed(u.Trim()));

    void FadeTo(float target, float seconds)
    {
        blackTarget = target;
        blackRate = 1f / MathF.Max(0.01f, seconds);
    }

    // ---------------------------------------------------------------- drawing

    public override void DrawUi()
    {
        int w = GetScreenWidth(), h = GetScreenHeight();
        if (bars > 0f)
        {
            float e = bars * bars * (3f - 2f * bars);
            int bar = (int)(h * 0.11f * e);
            DrawRectangle(0, 0, w, bar, Color.Black);
            DrawRectangle(0, h - bar, w, bar, Color.Black);
        }
        float dark = MathF.Max(black, Flicker);
        if (dark > 0f) DrawRectangle(0, 0, w, h, HudStyle.Fade(Color.Black, dark));
        if (InCutscene && skipArmed >= 0f)
            HudStyle.Text("PRESS AGAIN TO SKIP", w - HudStyle.Px(320), HudStyle.Px(40), 16, HudStyle.Fade(HudStyle.Ink, MathF.Min(1f, (2f - skipArmed) / 0.3f)), bold: true, tracking: 3f);
        if (card is { } c && cardTime >= 0f)
        {
            float a = cardTime < 0.8f ? cardTime / 0.8f : MathF.Max(0f, 1f - (cardTime - cardHold) / 1.2f);
            float titleA = MathF.Min(a, Math.Clamp((cardTime - 0.35f) / 1f, 0f, 1f));
            float line = HudStyle.Px(260) * Math.Clamp(cardTime / 1.2f, 0f, 1f);
            float cy = h * 0.42f;
            HudStyle.Centered(c.Top, cy, 20, HudStyle.Fade(HudStyle.Gold, a), bold: true, tracking: 2f);
            DrawRectangle((int)(w / 2f - line / 2f), (int)(cy + HudStyle.Px(22)), (int)line, Math.Max(1, HudStyle.Px(2)), HudStyle.Fade(HudStyle.Gold, a));
            HudStyle.Centered(c.Title, cy + HudStyle.Px(58), 44, HudStyle.Fade(HudStyle.Ink, titleA), serif: true);
            if (c.Bottom.Length > 0) HudStyle.Centered(c.Bottom, cy + HudStyle.Px(120), 16, HudStyle.Fade(HudStyle.Dim, titleA), bold: true, tracking: 5f);
        }
        if (hint != null && hintTime >= 0f)
        {
            float a = MathF.Min(hintTime / 0.3f, MathF.Max(0f, (hintEnd - hintTime) / 0.5f));
            float size = 18, keyW = HudStyle.Measure(hint.Keys, size, bold: true) + HudStyle.Px(24);
            float textW = HudStyle.Measure(hintText, size), boxW = keyW + textW + HudStyle.Px(48);
            var r = new Rectangle(w / 2f - boxW / 2f, HudStyle.Px(78), boxW, HudStyle.Px(52));
            HudStyle.Panel(r, a * 0.85f);
            float x = r.X + HudStyle.Px(16) + HudStyle.KeyCap(hint.Keys, r.X + HudStyle.Px(16), r.Y + r.Height / 2f, size, a);
            HudStyle.Text(hintText, x + HudStyle.Px(14), r.Y + r.Height / 2f - HudStyle.Px(size) * 0.6f, size, HudStyle.Fade(HudStyle.Ink, a));
        }
        if (objectiveTime >= 0f && !InCutscene && card == null && !ending && Objective.Length > 0)
        {
            // fades in on change, stays bright a while, then sits faint so a returning player can still read it
            float a = MathF.Min(objectiveTime / 0.6f, 1f) * (objectiveTime < ObjectiveBright ? 1f : MathF.Max(0.45f, 1f - (objectiveTime - ObjectiveBright) / 1.5f));
            float x = HudStyle.Px(40), y = HudStyle.Px(36), size = 22;
            var rows = HudStyle.Wrap(Objective, HudStyle.Px(520), size);
            float boxW = rows.Max(r => HudStyle.Measure(r, size)) + HudStyle.Px(32);
            HudStyle.Panel(new Rectangle(x - HudStyle.Px(16), y - HudStyle.Px(12), boxW, HudStyle.Px(52) + rows.Count * HudStyle.Px(29)), a * 0.55f);   // readable over a bright sky
            HudStyle.Text("OBJECTIVE", x, y, 15, HudStyle.Fade(HudStyle.Gold, a), bold: true, tracking: 3f);
            DrawRectangle((int)x, (int)(y + HudStyle.Px(23)), HudStyle.Px(36), Math.Max(1, HudStyle.Px(2)), HudStyle.Fade(HudStyle.Gold, a));
            float ty = y + HudStyle.Px(34);
            foreach (var row in rows) { HudStyle.Text(row, x, ty, size, HudStyle.Fade(HudStyle.Ink, a)); ty += HudStyle.Px(29); }
        }
        if (autosaveTime >= 0f)
        {
            float a = MathF.Min(autosaveTime / 0.2f, MathF.Max(0f, (2.65f - autosaveTime) / 0.45f));
            float x = HudStyle.Px(48), y = h - HudStyle.Px(60);
            bool failed = saveLabel == "SAVE FAILED";
            DrawRing(new Vector2(x, y + HudStyle.Px(9)), HudStyle.Px(6), HudStyle.Px(9), autosaveTime * 360f, autosaveTime * 360f + 260f, 24, HudStyle.Fade(failed ? HudStyle.Danger : HudStyle.Gold, a));
            HudStyle.Text(saveLabel, x + HudStyle.Px(20), y, 15, HudStyle.Fade(failed ? HudStyle.Danger : HudStyle.Ink, a), bold: true, tracking: 3f);
        }
    }

    static string Spaced(string s) => string.Join(" ", s.ToCharArray()).Replace("   ", "  ");

    // ---------------------------------------------------------------- F3 dev menu (Story tab) and scenarios

    public string DebugTitle => "Story";
    public string DebugStatus => Chapter == null ? "This level isn't a chapter in story.json."
        : $"Chapter {Chapter.Number} \"{Chapter.Title}\". {(InCutscene ? $"Cutscene {cutsceneId}, shot {shot + 1} of {shots!.Count}." : "Playing.")} "
          + $"Save: chapter {StoryState.Save.Chapter}, checkpoint {StoryState.Save.Checkpoint}, unlocked {StoryState.Save.Unlocked}, done {string.Join(",", StoryState.Save.Done.Keys)}.";

    public IEnumerable<(string Label, Action Run)> DebugActions
    {
        get
        {
            if (Chapter == null) yield break;
            foreach (var id in new[] { Chapter.Intro, Chapter.Outro })
                if (id != null) yield return ($"Play {id}", () => Play(id));
            yield return ("Finish the chapter", FinishChapter);
            yield return ("Quit and Continue (reload the save)", () =>
            {
                StoryState.Reload();
                EngineApp.Instance?.ChangeScene(Continue);
            });
        }
    }

    /// <summary>Scenarios ("get story.X"): what's on, for expect lines.</summary>
    public string Cutscene => InCutscene ? cutsceneId : "none";
    public int Shot => InCutscene ? shot + 1 : 0;
    public string Pose => player.CutscenePose?.Clip ?? "none";
    public string Hint => hint != null ? hintText : "";
    public string HintId => hint != null ? hintId : "";
    public bool HintDone => hintDone;
    public bool HintStuck => hintRestuck;
    public bool Autosaving => autosaveTime >= 0f;
    public string SaveLabel => autosaveTime >= 0f ? saveLabel.Replace(' ', '_') : "none";   // scenarios: game.TestStory.SaveLabel == CHECKPOINT
    public string Card => card?.Title.Replace(' ', '_') ?? "";
    public int SaveChapter => StoryState.Save.Chapter;
    public int SaveCheckpoint => StoryState.Save.Checkpoint;
    public int SaveUnlocked => StoryState.Save.Unlocked;
    public string ObjectiveText => Objective.Replace(' ', '_');
    public int ObjectiveStep => objectiveStep;
    public int SaveObjective => StoryState.Save.Objective;
    public int WadeStage => wade?.Stage ?? -1;
}
