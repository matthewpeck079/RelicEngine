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
}

public sealed class ShotData
{
    public string From { get; set; } = "";
    public string? To { get; set; }
    public float Time { get; set; }
    public string? Ease { get; set; }                  // "inout" (default), "out", "linear"
    public float? Fov { get; set; }
    public string? Hero { get; set; }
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

public sealed class HintData { public string Keys { get; set; } = ""; public string Text { get; set; } = ""; }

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
    public Dictionary<string, bool> Done { get; set; } = new();
    public Dictionary<string, bool> Found { get; set; } = new();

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

    public static Vector3? CheckpointFor(string levelFile) => checkpoints.TryGetValue(levelFile, out var p) ? p : null;
    public static void SetCheckpoint(string levelFile, Vector3 feet) => checkpoints[levelFile] = feet;
    public static void ClearCheckpoint(string levelFile) => checkpoints.Remove(levelFile);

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
        foreach (var (k, v) in s.Done ?? new()) if (v) d.Done[k] = true;
        foreach (var (k, v) in s.Found ?? new()) if (v) d.Found[k] = true;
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
    public bool Busy => InCutscene || ending;    // controls off

    // the screen: black (0 clear .. 1 black) easing toward a target, cinema bars, the chapter card, hint, autosave
    float black, blackTarget, blackRate = 1f, bars;
    (string Top, string Title, string Bottom)? card;
    float cardTime = -1f, cardHold;
    HintData? hint;
    float hintTime = -1f;
    float autosaveTime = -1f;
    bool ending;

    // banter
    List<LineData>? bark;
    int barkLine;
    float barkTimer;
    static readonly HashSet<string> spokenBarks = new(), shownHints = new();   // once a session, like the Roblox game

    bool begun;
    WadeNpc? wade;

    /// <summary>Actions that still work while a cutscene has the controls (skipping, pausing, dev keys).</summary>
    static readonly HashSet<string> passThrough = new()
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
        if (intro) s.Checkpoint = 0;
        return new GameScene(ch.Level);
    }

    /// <summary>The launcher's Continue.</summary>
    public static Scene Continue() => StartChapter(StoryState.Save.Chapter, intro: false, StoryState.Save.Checkpoint);

    void Begin()
    {
        begun = true;
        if (WadeNpc.For(level, player, world, () => Busy) is { } w) Scene?.Add(wade = w);
        if (Chapter == null || StoryState.Pending is not StoryBegin b || b.Chapter != Chapter.Number) return;
        StoryState.Pending = null;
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
            StoryState.SetCheckpoint(levelFile, feet);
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
            if (next != null) { s.Chapter = n + 1; s.Checkpoint = 0; }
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
        autosaveTime = 0f;
        EventLog.Add("Story", "autosaved", ok ? $"chapter {StoryState.Save.Chapter} checkpoint {StoryState.Save.Checkpoint}" : "FAILED");
    }

    // ---------------------------------------------------------------- what the zones tell it (StoryTriggers.Fired)

    public void OnZone(ThingData t)
    {
        if (t.Checkpoint && t.Order is int order && Saving && order > StoryState.Save.Checkpoint && !ending)
        {
            // only ever forward; the save keeps the chapter and the furthest checkpoint
            StoryState.Save.Chapter = Chapter.Number;
            StoryState.Save.Checkpoint = order;
            Autosave();
        }
        if (!string.IsNullOrWhiteSpace(t.Bark) && spokenBarks.Add(t.Bark))
        {
            if (Story.Data.Barks.TryGetValue(t.Bark, out var lines)) Bark(lines);
            else StoryLog.Add($"No bark \"{t.Bark}\" in story.json");
        }
        if (!string.IsNullOrWhiteSpace(t.Hint) && shownHints.Add(t.Hint) && Story.Data.Hints.TryGetValue(t.Hint, out var h))
        {
            hint = h;
            hintTime = 0f;
            EventLog.Add("Story", "hint", t.Hint);
        }
        if (t.EndChapter && Chapter != null && (Chapter.End.Length == 0 || Chapter.End == t.Tag)) FinishChapter();
    }

    /// <summary>Banter: its lines one after another as subtitles (a newer one, or a cutscene, cuts it off).</summary>
    void Bark(List<LineData>? lines)
    {
        bark = lines;
        barkLine = 0;
        barkTimer = 0f;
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
        nextLine = 0;
        var s = shots![i];
        if (i == 0 || s.FadeIn != null) { black = 1f; FadeTo(0f, s.FadeIn ?? 0.8f); }
        if (s.Hero != null) PlaceHero(s.Hero);
        UpdateCamera();
    }

    void EndCutscene()
    {
        EventLog.Add("Story", "cutscene ended", cutsceneId);
        shots = null;
        CutsceneCamera = null;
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
        CutsceneCamera = new Camera3D(pos, pos + look, Vector3.UnitY, s.Fov ?? 50f, CameraProjection.Perspective);
    }

    static Vector3 Dir(float[] v) { var d = LevelLoader.ToVector3(v); return d.LengthSquared() > 1e-6f ? Vector3.Normalize(d) : Vector3.UnitZ; }

    // ---------------------------------------------------------------- per frame

    public override void FixedUpdate(float dt)
    {
        if (!begun) Begin();
        black = blackTarget > black ? MathF.Min(blackTarget, black + dt * blackRate) : MathF.Max(blackTarget, black - dt * blackRate);
        bars = Math.Clamp(bars + (InCutscene ? dt / 0.6f : -dt / 0.4f), 0f, 1f);
        if (hintTime >= 0f && (hintTime += dt) > 6.8f) { hint = null; hintTime = -1f; }
        if (autosaveTime >= 0f && (autosaveTime += dt) > 2.65f) autosaveTime = -1f;
        if (cardTime >= 0f)
        {
            cardTime += dt;
            if (cardTime > cardHold + 2.2f) { cardTime = -1f; card = null; var then = afterCard; afterCard = null; then?.Invoke(); }
        }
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
        var l = bark[barkLine++];
        barkTimer = l.Hold ?? 3f;
        Hud.Say(Story.Say(l), barkTimer);
    }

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
        if (black > 0f) DrawRectangle(0, 0, w, h, HudStyle.Fade(Color.Black, black));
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
            float a = MathF.Min(hintTime / 0.3f, MathF.Max(0f, (6.8f - hintTime) / 0.5f));
            float size = 18, keyW = HudStyle.Measure(hint.Keys, size, bold: true) + HudStyle.Px(24);
            float textW = HudStyle.Measure(hint.Text, size), boxW = keyW + textW + HudStyle.Px(48);
            var r = new Rectangle(w / 2f - boxW / 2f, HudStyle.Px(78), boxW, HudStyle.Px(52));
            HudStyle.Panel(r, a * 0.85f);
            float x = r.X + HudStyle.Px(16) + HudStyle.KeyCap(hint.Keys, r.X + HudStyle.Px(16), r.Y + r.Height / 2f, size, a);
            HudStyle.Text(hint.Text, x + HudStyle.Px(14), r.Y + r.Height / 2f - HudStyle.Px(size) * 0.6f, size, HudStyle.Fade(HudStyle.Ink, a));
        }
        if (autosaveTime >= 0f)
        {
            float a = MathF.Min(autosaveTime / 0.2f, MathF.Max(0f, (2.65f - autosaveTime) / 0.45f));
            float x = HudStyle.Px(48), y = h - HudStyle.Px(60);
            DrawRing(new Vector2(x, y + HudStyle.Px(9)), HudStyle.Px(6), HudStyle.Px(9), autosaveTime * 360f, autosaveTime * 360f + 260f, 24, HudStyle.Fade(HudStyle.Gold, a));
            HudStyle.Text("AUTOSAVING", x + HudStyle.Px(20), y, 15, HudStyle.Fade(HudStyle.Ink, a), bold: true, tracking: 3f);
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
    public string Hint => hint != null ? hint.Text : "";
    public bool Autosaving => autosaveTime >= 0f;
    public string Card => card?.Title.Replace(' ', '_') ?? "";
    public int SaveChapter => StoryState.Save.Chapter;
    public int SaveCheckpoint => StoryState.Save.Checkpoint;
    public int SaveUnlocked => StoryState.Save.Unlocked;
    public int WadeStage => wade?.Stage ?? -1;
}
