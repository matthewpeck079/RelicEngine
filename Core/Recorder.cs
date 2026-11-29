using System.Numerics;
using System.Text;
using System.Text.Json;

namespace RelicEngine.Core;

/// <summary>
/// Records a play session so it can be played back exactly: the random seed it started with, and every frame's
/// length and input (Input.Frame). The game is deterministic given those, so playing them back reproduces the
/// session frame for frame: the same build on the same machine gives the same result.
///
/// The game starts a recording when play starts (GameScene) and stops it when it goes back to the editor. F9 saves
/// what's been recorded so far to Recordings/; a crash saves it too. "--replay file" plays one back.
///
/// File: "RELICREC", header length (int), header (JSON), then one record per frame. Version 2 adds, after the
/// frames (DataBytes long), the state checks: per frame and step (after the update, after physics), HashParts
/// fingerprints of the game (Scene.StateHash). Playing it back compares them, so a replay that goes differently
/// says where it started (Divergence) instead of only ending up somewhere else. Version 1 files still play, unchecked.
/// </summary>
public static class Recorder
{
    public enum Mode { Off, Recording, Playing }
    public static Mode State { get; private set; }

    /// <summary>Whether play gets recorded at all (tools that drive the game with scripts turn it off).</summary>
    public static bool Enabled = true;

    /// <summary>True when a recording ran out of frames during playback.</summary>
    public static bool Finished { get; private set; }

    /// <summary>Jump to a moment: play the recording up to this frame (or its end when null), then hand the game
    /// over to whoever drives it next (a scenario), on fixed time. Set HandOver to use it.</summary>
    public static bool HandOver;
    public static int? HandOverAt;

    /// <summary>True once a hand-over has happened.</summary>
    public static bool HandedOver { get; private set; }

    internal static void TakeOver() { Stop(); HandedOver = true; }

    public sealed class Header
    {
        public int Version { get; set; } = 1;
        public long DataBytes { get; set; }                 // version 2: the frames' bytes (the state checks follow)
        public int HashCount { get; set; }                  // version 2: how many check numbers follow
        public string[] HashSteps { get; set; } = Array.Empty<string>();
        public string[] HashNames { get; set; } = Array.Empty<string>();
        public string Build { get; set; } = "";
        public string Created { get; set; } = "";
        public int Seed { get; set; }
        public int Width { get; set; }
        public int Height { get; set; }
        public int Frames { get; set; }
        public string Reason { get; set; } = "";
        /// <summary>What the game needs to start the same way (level, its contents, settings). Filled in by the game.</summary>
        public Dictionary<string, string> Start { get; set; } = new();
    }

    public static Header? Current { get; private set; }
    public static int FrameIndex { get; private set; }

    static MemoryStream? data;
    static BinaryWriter? writer;
    static BinaryReader? reader;
    static readonly Dictionary<string, int> names = new();
    static readonly List<string> nameList = new();

    // ---------------------------------------------------------------- state checks (version 2)
    public const int HashParts = 4;
    public static readonly string[] Steps = { "update", "physics" };   // after the scene's update, after its physics steps
    static readonly List<uint> hashes = new();       // recording: frame x step x part
    static uint[]? expected;                         // playing: what the recording saw
    static string[] hashNames = Array.Empty<string>();

    /// <summary>Where a replay first went differently from its recording: the frame, the step, which parts. Null: it hasn't.</summary>
    public static (int Frame, double Time, string Step, string[] Differ, string[] Same)? Divergence { get; private set; }
    /// <summary>Frames a replay has checked against its recording, all matching (up to the divergence, if any).</summary>
    public static int CheckedFrames { get; private set; }
    /// <summary>EventLog.Total when this recording (or playback) began: the state checks count events from here, so a
    /// recording made mid-session (a learning bot's second episode, play started from the editor) checks out too.</summary>
    public static long EventBase { get; private set; }
    /// <summary>Whether the recording being played has state checks (version 2).</summary>
    public static bool Checkable => expected != null;

    /// <summary>
    /// The game's state at a step of this frame (EngineApp calls it after the update and after physics): kept while
    /// recording, compared while playing back. Frame = the one whose input was read last.
    /// </summary>
    internal static void Checkpoint(int step, Scene scene)
    {
        if (State == Mode.Off || FrameIndex == 0) return;
        Span<uint> part = stackalloc uint[HashParts];
        part.Clear();
        scene.StateHash(part);
        if (hashNames.Length == 0 && scene.StateHashNames.Length > 0) hashNames = scene.StateHashNames;
        int frame = FrameIndex - 1, at = (frame * Steps.Length + step) * HashParts;
        if (State == Mode.Recording)
        {
            while (hashes.Count < at) hashes.Add(0);   // a frame without checks (no scene that makes them)
            if (hashes.Count == at) foreach (uint h in part) hashes.Add(h);
            return;
        }
        if (expected == null || Divergence != null || at + HashParts > expected.Length) return;
        var differ = new List<string>(); var same = new List<string>();
        for (int i = 0; i < HashParts; i++)
        {
            string name = i < hashNames.Length ? hashNames[i] : $"part {i}";
            if (expected[at + i] != part[i]) differ.Add(name); else if (i < hashNames.Length) same.Add(name);
        }
        if (differ.Count > 0) Divergence = (frame, Clock.Now, Steps[step], differ.ToArray(), same.ToArray());
        else if (step == Steps.Length - 1) CheckedFrames = frame + 1;
    }

    public static string BuildId => typeof(Recorder).Assembly.ManifestModule.ModuleVersionId.ToString("N")[..12];
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Recordings");

    /// <summary>Begin recording. Re-seeds the game's dice so the recording knows them.</summary>
    public static void Start(Dictionary<string, string> start, int width, int height)
    {
        if (State != Mode.Off) return;
        int seed = Clock.Deterministic ? 12345 : Environment.TickCount & 0x7fffffff;
        Clock.Reseed(seed);
        Current = new Header { Build = BuildId, Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), Seed = seed, Width = width, Height = height, Start = start };
        data = new MemoryStream();
        writer = new BinaryWriter(data, Encoding.UTF8, leaveOpen: true);
        names.Clear(); nameList.Clear();
        hashes.Clear(); hashNames = Array.Empty<string>();
        EventBase = EventLog.Total;
        FrameIndex = 0;
        State = Mode.Recording;
    }

    public static void Stop()
    {
        if (State == Mode.Recording) { writer?.Dispose(); data?.Dispose(); writer = null; data = null; }
        if (State == Mode.Playing) { reader?.Dispose(); reader = null; }
        State = Mode.Off;
    }

    /// <summary>One frame's length and input (called by Input.BeginFrame).</summary>
    internal static void Write(float dt, Input.Frame f)
    {
        var w = writer!;
        w.Write(dt);
        w.Write((byte)(f.Focused ? 1 : 0));
        w.Write(f.MousePosition.X); w.Write(f.MousePosition.Y);
        w.Write(f.MouseDelta.X); w.Write(f.MouseDelta.Y);
        w.Write(f.Wheel);
        w.Write((byte)f.MouseDown); w.Write((byte)f.MousePressed);
        WriteKeys(w, f.KeysDown); WriteKeys(w, f.KeysPressed);
        WriteNames(w, f.FakeDown); WriteNames(w, f.FakePressed);
        FrameIndex++;
    }

    static void WriteKeys(BinaryWriter w, HashSet<int> keys)
    {
        w.Write((byte)keys.Count);
        foreach (int k in keys) w.Write((ushort)k);
    }

    // Action names (from scripts and bots) are written as numbers, each name once, the first time it appears.
    static void WriteNames(BinaryWriter w, HashSet<string> set)
    {
        w.Write((byte)set.Count);
        foreach (var s in set)
        {
            if (names.TryGetValue(s, out int i)) { w.Write((short)i); continue; }
            names[s] = nameList.Count; nameList.Add(s);
            w.Write((short)-1); w.Write(s);
        }
    }

    /// <summary>Save everything recorded so far. Returns the file's path.</summary>
    public static string? Save(string reason, string? folder = null, string? fileName = null)
    {
        if (State != Mode.Recording || Current == null || data == null) return null;
        writer!.Flush();
        folder ??= Folder;
        Directory.CreateDirectory(folder);
        Current.Frames = FrameIndex;
        Current.Reason = reason;
        Current.Version = 2;
        Current.DataBytes = data.Length;
        Current.HashCount = hashes.Count;
        Current.HashSteps = Steps;
        Current.HashNames = hashNames;
        string path = Path.Combine(folder, fileName ?? $"replay_{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.relicrec");
        byte[] header = JsonSerializer.SerializeToUtf8Bytes(Current, new JsonSerializerOptions { WriteIndented = true });
        using var file = File.Create(path);
        file.Write(Encoding.ASCII.GetBytes("RELICREC"));
        file.Write(BitConverter.GetBytes(header.Length));
        file.Write(header);
        data.Position = 0;
        data.CopyTo(file);
        data.Position = data.Length;
        var bin = new BinaryWriter(file);
        foreach (uint h in hashes) bin.Write(h);
        bin.Flush();
        return path;
    }

    /// <summary>Open a recording to play back. Re-seeds the dice the way the recording started.</summary>
    public static Header Play(string path)
    {
        Stop();
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length < 12 || Encoding.ASCII.GetString(bytes, 0, 8) != "RELICREC") throw new InvalidDataException("not a Relic recording");
        int len = BitConverter.ToInt32(bytes, 8);
        Current = JsonSerializer.Deserialize<Header>(bytes.AsSpan(12, len)) ?? throw new InvalidDataException("bad header");
        int start = 12 + len;
        long frameBytes = Current.Version >= 2 ? Current.DataBytes : bytes.Length - start;
        if (frameBytes < 0 || start + frameBytes > bytes.Length) throw new InvalidDataException("recording is cut short");
        reader = new BinaryReader(new MemoryStream(bytes, start, (int)frameBytes), Encoding.UTF8);
        expected = null;
        if (Current.Version >= 2 && Current.HashCount > 0 && start + frameBytes + Current.HashCount * 4L <= bytes.Length)
        {
            expected = new uint[Current.HashCount];
            Buffer.BlockCopy(bytes, (int)(start + frameBytes), expected, 0, Current.HashCount * 4);
        }
        hashNames = Current.HashNames ?? Array.Empty<string>();
        Divergence = null; CheckedFrames = 0;
        EventBase = EventLog.Total;
        names.Clear(); nameList.Clear();
        FrameIndex = 0;
        Finished = false;
        Clock.Reseed(Current.Seed);
        State = Mode.Playing;
        return Current;
    }

    /// <summary>The next frame's length (called by Clock.Tick); false when the recording has run out.</summary>
    internal static bool ReadDelta(out float dt)
    {
        dt = 0f;
        if (reader == null || reader.BaseStream.Position >= reader.BaseStream.Length) { Finished = true; return false; }
        dt = reader.ReadSingle();
        return true;
    }

    /// <summary>The rest of the frame (called by Input.BeginFrame).</summary>
    internal static void ReadInput(Input.Frame f)
    {
        if (Finished || reader == null) return;
        var r = reader;
        f.Focused = r.ReadByte() != 0;
        f.MousePosition = new Vector2(r.ReadSingle(), r.ReadSingle());
        f.MouseDelta = new Vector2(r.ReadSingle(), r.ReadSingle());
        f.Wheel = r.ReadSingle();
        f.MouseDown = r.ReadByte(); f.MousePressed = r.ReadByte();
        ReadKeys(r, f.KeysDown); ReadKeys(r, f.KeysPressed);
        ReadNames(r, f.FakeDown); ReadNames(r, f.FakePressed);
        FrameIndex++;
    }

    static void ReadKeys(BinaryReader r, HashSet<int> keys)
    {
        int n = r.ReadByte();
        for (int i = 0; i < n; i++) keys.Add(r.ReadUInt16());
    }

    static void ReadNames(BinaryReader r, HashSet<string> set)
    {
        int n = r.ReadByte();
        for (int i = 0; i < n; i++)
        {
            short id = r.ReadInt16();
            if (id >= 0) { set.Add(nameList[id]); continue; }
            string s = r.ReadString();
            nameList.Add(s);
            set.Add(s);
        }
    }
}
