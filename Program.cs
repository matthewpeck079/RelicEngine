using System.Globalization;
using RelicEngine.Core;
using RelicEngine.Editor;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

// One program, three tools: RelicEngine.exe is the game, RelicEditor.exe (the same file, renamed by
// build-exe.bat) is the level editor, RelicLive.exe (renamed too) is the live window: the game under dotnet watch,
// reloading code, levels and models while you play (Game/LiveReload.cs; "--live" from the project). "--editor" also opens the editor. The game opens on its launcher
// (Game/LauncherScene.cs): Play, Level editor, Quit. "--launcher" opens it too (with --set, say).
//
// Tools (all run without a window and quit, except --replay --show):
//   --shots <folder> [--play level.json]    pictures of the editor, or of a level
//   --selftest <folder>                     builds a level from nothing in the editor, plays it, writes a report
//   --scenario <script.txt> [--out folder]  plays a script, saves the pictures, strips and traces it asks for
//   --map <level.json> [--out folder]       plan of a level, the level check, and where the player can get to
//   --models <folder> [--only name]         every model, lit, from four sides
//   --poses <folder>                        every character pose
//   --diff <before> <after> [--out folder]  what changed between two folders of pictures
//   --replay <file.relicrec> [--out folder] [--show]   play back a recording (F9 in the game saves one)
//   --replay <file> --scenario <script> [--until frame]  jump to a moment in a recording, then run a script from it
//   --play-session <level.json> [--out folder] [--test-mode]   played a turn at a time over stdin/stdout (Editor/PlaySession.cs)
//   --gym <level.json> [--seed n] [--out folder]   an environment for learning bots, a step at a time (Editor/GymSession.cs)
//   --fuzz <level.json> [--seconds 120] [--seed 1] [--out folder]   a bot plays the level, checking rules every frame
//   --fuzz <level.json> --flowbot ...       the bot follows a flow field to every goal instead (Editor/FlowBot.cs)
//     [--goals "x y z;x y z"]               ...and to these places too, first (optional climbs: the tops of towers)
//   --profile <level.json> [--seconds 20]   that bot plays it with every look on; how long each part of a frame takes
//   --codemap [file]                        write CODEMAP.md: every file, its types, what it uses and what uses it
//   --wiring <Name> [Name...]               every place a thing is wired in, by layer (copy it for a new thing)
//   --sounds <folder>                       every sound the game makes (Game/GameAudio.cs) as .wav files, checked
//   --clips [Animations/Demo]               the animation clips in a Content folder: length, what plays them, the pose they start in
// On any run:
//   --set Name=Value                        change a GameSettings number (Game/Tunables.cs)
//   --debugdraw                             rays, boxes and states drawn over the picture (Core/DebugDraw.cs)
// A WinExe has no console of its own. Piped runs (scripts, the MCP server, bots) already get the pipes;
// a tool typed in a terminal gets no stdout, so borrow the terminal's. Must run before any Console use.
if (args.Length > 0 && GetStdHandle(-11) is 0 or -1) AttachConsole(-1);
[System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool AttachConsole(int processId);
[System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern nint GetStdHandle(int which);

string exeName = Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "");
string? Arg(string name) => Array.IndexOf(args, name) is int i && i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
if (args.Contains("--codemap")) return CodeMap.WriteMap(Arg("--codemap") is string f && !f.StartsWith("--") ? f : null);
if (Array.IndexOf(args, "--wiring") is int wi && wi >= 0) return CodeMap.Wiring(args.Skip(wi + 1).TakeWhile(a => !a.StartsWith("--")).ToArray());
if (Array.IndexOf(args, "--diff") is int di && di >= 0)
{
    if (di + 2 >= args.Length) { Console.Error.WriteLine("--diff needs two folders"); return 2; }
    return PictureDiff.Run(args[di + 1], args[di + 2], Arg("--out"));
}
if (Arg("--sounds") is string soundDir) return GameAudio.Dump(soundDir);   // every sound as a .wav, checked
if (args.Contains("--clips")) return AnimationClips.Report(Arg("--clips") is string cf && !cf.StartsWith("--") ? cf : null);
if (args.Contains("--debugdraw")) DebugDraw.On = true;   // rays, boxes and states drawn over the picture (Core/DebugDraw.cs)
// The player's saved options (Game/Prefs.cs): a real game run only (never a tool, test, bot or replay); before --set so it wins.
if (!args.Any(a => a is "--shots" or "--scenario" or "--replay" or "--fuzz" or "--profile" or "--map" or "--models" or "--poses" or "--selftest" or "--play-session" or "--gym"))
    { Prefs.UseFile = true; Prefs.Load(); }
// "--set Name=Value" (any number of them): try a GameSettings number without rebuilding (Game/Tunables.cs).
for (int i = 0; i < args.Length - 1; i++)
    if (args[i] == "--set" && Tunables.SetPair(args[i + 1]) is string badSet) { Console.Error.WriteLine("--set: " + badSet); return 2; }

string? shots = Arg("--shots");
string? play = Arg("--play");
string? selftest = Arg("--selftest");
string? poses = Arg("--poses");
string? map = Arg("--map");
string? models = Arg("--models");
string? scenario = Arg("--scenario");
string? fuzz = Arg("--fuzz");
// "--profile <level.json> [--seconds 20]": the flow-field bot plays it with every look on, timing each part (Core/Profiler.cs).
string? profileLevel = Arg("--profile");
if (profileLevel != null) { fuzz ??= profileLevel; shots ??= Arg("--out") ?? Path.Combine("Art", "shots", "profile_" + Path.GetFileNameWithoutExtension(profileLevel)); }
string? replay = Arg("--replay");
Recorder.Header? recording = null;

if (map != null) shots ??= Arg("--out") ?? Path.Combine("Art", "shots", "map_" + Path.GetFileNameWithoutExtension(map));
if (models != null) shots ??= models;
if (poses != null) shots ??= poses;
if (selftest != null) shots ??= selftest;
if (scenario != null)
{
    if (!File.Exists(scenario)) { Console.Error.WriteLine($"No scenario file {scenario}"); return 1; }
    play ??= ScenarioRunner.FirstLevel(scenario) ?? GameConfig.Current.StartLevel;
    shots ??= Arg("--out") ?? Path.Combine("Art", "shots", Path.GetFileNameWithoutExtension(scenario));
}
// "--play-session <level.json>": an outside player (the MCP server: Claude) plays it a turn at a time; recorded.
string? session = Arg("--play-session");
// "--gym <level.json>": learning bots (Tools/relic-rl) drive it a step at a time, every episode recorded.
string? gym = Arg("--gym");
if (gym != null) { play = gym; shots ??= Arg("--out") ?? Path.Combine("Art", "shots", "gym_" + Path.GetFileNameWithoutExtension(gym)); }
if (session != null)
{
    play = session;
    shots ??= Arg("--out") ?? Path.Combine("Art", "shots", "play_" + Path.GetFileNameWithoutExtension(session));
}
int fuzzSeed = int.TryParse(Arg("--seed"), out int fs) ? fs : 1;
bool realtime = fuzz != null && args.Contains("--realtime");
if (fuzz != null)
{
    play = fuzz;
    shots ??= Arg("--out") ?? Path.Combine("Art", "shots", $"fuzz_{Path.GetFileNameWithoutExtension(fuzz)}_{fuzzSeed}");
}
if (replay != null)
{
    try { recording = Recorder.Play(replay); }
    catch (Exception e) { Console.Error.WriteLine($"Can't play {replay}: {e.Message}"); return 1; }
    // "--replay file --scenario script [--until frame]": jump to a moment, then run a script from there.
    if (scenario != null)
    {
        Recorder.HandOver = true;
        Recorder.HandOverAt = int.TryParse(Arg("--until"), out int until) ? until : null;
    }
    if (!args.Contains("--show")) shots ??= Arg("--out") ?? Path.Combine("Art", "shots", "replay_" + Path.GetFileNameWithoutExtension(replay));
}
// Scripted tools drive the game themselves: no recording. Normal play, editor play and the fuzz bot record.
Recorder.Enabled = selftest == null && scenario == null && map == null && models == null && poses == null && (shots == null || fuzz != null || session != null || gym != null);

// The live window (Game/LiveReload.cs): RelicLive.exe starts the game from the project under dotnet watch (code edits
// hot-reload into it) and quits; the game it starts ("--live") watches Content and reloads round the player.
bool liveExe = exeName.Contains("Live", StringComparison.OrdinalIgnoreCase);
if (liveExe && args.Length == 0 && LiveReload.LaunchUnderWatch()) return 0;
if (args.Contains("--live") || liveExe) LiveReload.Start();

bool editor = selftest != null || map != null
              || play == null && poses == null && models == null && recording == null
                 && (args.Contains("--editor") || exeName.Contains("Editor", StringComparison.OrdinalIgnoreCase));
// A plain start of the game (no tool, level or editor) opens the launcher (Game/LauncherScene.cs); so does a
// scenario whose first line is "launcher". Recording starts in GameScene, so replays never include it.
bool launcher = args.Length == 0 && !editor && !liveExe || args.Contains("--launcher") && shots == null && play == null
                || scenario != null && ScenarioRunner.StartsInLauncher(scenario);

// The fuzz bot plays in a small window: drawing is most of a frame's cost, and nobody looks at it.
// (The camera follows the player while drawing, so drawing can't be skipped.)
var config = new EngineConfig(
    Width: recording is { Width: > 0 } r ? r.Width : gym != null ? 320 : fuzz != null && profileLevel == null ? 480 : editor ? 1600 : GameSettings.WindowWidth,
    Height: recording is { Height: > 0 } r2 ? r2.Height : gym != null ? 180 : fuzz != null && profileLevel == null ? 270 : editor ? 900 : GameSettings.WindowHeight,
    Title: editor ? "Relic Level Editor" : GameConfig.Current.Title,
    TargetFps: GameSettings.TargetFps,
    FixedTimestep: GameSettings.FixedTimestep,
    VSync: GameSettings.VSync,
    Msaa: GameSettings.Msaa,
    Hidden: shots != null && !realtime);

// Background runs are fixed-time: 1/60 s frames and seeded chance, so they play out the same every time.
// (A replay takes its frame lengths and seed from the recording instead. "--fuzz ... --realtime" plays in a
// window on the real clock, uneven frames and all, to prove recordings of real play replay exactly.)
if (shots != null && recording == null && !realtime) Clock.StartReplay(fuzz != null || session != null || gym != null ? fuzzSeed : 1);

GameActions.RegisterDefaultBindings();

var app = new EngineApp(config);
if (selftest != null) SelfTest.Attach(app, selftest);
else if (session != null) PlaySession.Attach(app, shots!, args.Contains("--test-mode"));
else if (gym != null) GymSession.Attach(app, gym, shots!);
else if (scenario != null) ScenarioRunner.Attach(app, scenario, shots!);
else if (models != null) ModelViewerScene.Attach(app, models);
else if (recording != null) ReplayRunner.Attach(app, recording, replay!, shots);
else if (fuzz != null)
    FuzzRunner.Attach(app, fuzz, float.TryParse(Arg("--seconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out float secs) ? secs : profileLevel != null ? 20f : 120f,
                      fuzzSeed, shots!, flowBot: args.Contains("--flowbot") || profileLevel != null, profile: profileLevel != null,
                      goals: (Arg("--goals") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries)
                          .Select(g => g.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray())
                          .Where(v => v.Length == 3).ToList());
else if (map != null)
{
    try { MapTool.Prepare(map); }
    catch (Exception e) { Console.Error.WriteLine($"Can't open {map}: {e.Message}"); return 1; }
    MapTool.Attach(app, map, shots!);
}
else if (shots != null) ShotRunner.Attach(app, shots, play);

try
{
    // The scene is created after the window opens, so it can load GPU resources.
    app.Run(() =>
    {
        if (shots != null && !realtime) app.Target = LoadRenderTexture(config.Width, config.Height);
        if (poses != null) return new PoseSheetScene();
        if (models != null) return new ModelViewerScene(Arg("--only"));
        if (recording != null) return GameScene.FromRecording(recording);
        if (launcher) return new LauncherScene();
        if (editor) return new EditorScene();
        // A plain game start (the live window) always opens chapter 1, as NEW GAME does; a named level still opens that level.
        if (play == null && shots == null && Story.Chapter(1) != null) return StoryDirector.StartChapter(1, intro: true);
        return new GameScene(play ?? GameConfig.Current.StartLevel);
    });
}
catch (Exception e) when (Recorder.State == Recorder.Mode.Recording)
{
    // A crash in play: keep the recording, so it can be played up to the crash.
    string? saved = Recorder.Save("crash: " + e.Message, fileName: $"crash_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.relicrec");
    Console.Error.WriteLine($"The game crashed. A replay of it was saved to {saved}");
    throw;
}
return Environment.ExitCode;
