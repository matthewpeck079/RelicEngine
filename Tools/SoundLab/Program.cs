using System.Diagnostics;
using System.Globalization;
using System.Text.Json;

namespace SoundLab;

/// <summary>
/// The sound lab, a command-line tool (the MCP server drives it; it never opens an audio device):
///   scan [--refresh]                       find every VST3 and what's in it (cached)
///   list [text] [--instruments|--effects]  the plugins found
///   probe &lt;file.vst3&gt;                      one module's classes (scan runs each in its own process)
///   params &lt;plugin&gt; [--class n] [--filter t]   every parameter: name, id, value as the plugin shows it
///   render &lt;spec.json&gt;                     run sound through a chain of VST3s (and/or play notes into an instrument)
///   synth &lt;recipe.json&gt; &lt;out.wav&gt;          make a sound from nothing (Synth.cs); "variants": N writes out_0..N-1
///   analyze &lt;file.wav&gt; [--png out.png]     levels, timing, brightness, warnings; a waveform + spectrogram picture
///   convert &lt;in.wav&gt; &lt;out.wav&gt; [--bits 16] [--mono] [--rate 44100] [--fx fx.json]
/// Every command prints a JSON report, and also writes it to --report &lt;file&gt; when given (for invisible runs).
/// </summary>
static class Program
{
    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true };
    static readonly JsonDocumentOptions Loose = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
    static string? reportPath;

    [STAThread]
    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
        int ri = Array.IndexOf(args, "--report");
        if (ri >= 0 && ri + 1 < args.Length) { reportPath = args[ri + 1]; args = args.Where((_, i) => i != ri && i != ri + 1).ToArray(); }
        string? Opt(string n) => Array.IndexOf(args, n) is int i && i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        string[] valued = { "--class", "--filter", "--png", "--bits", "--fx", "--rate" };
        var pos = args.Where((a, i) => !a.StartsWith("--") && (i == 0 || !valued.Contains(args[i - 1]))).ToArray();
        try
        {
            object result = (pos.ElementAtOrDefault(0) ?? "") switch
            {
                "scan" => Scan(args.Contains("--refresh")),
                "list" => List(pos.ElementAtOrDefault(1), args.Contains("--instruments"), args.Contains("--effects")),
                "probe" => Plugin.Classes(Plugin.Find(Need(pos, 1, "probe <file.vst3>"))),
                "params" => Params(Need(pos, 1, "params <plugin>"), Opt("--class"), Opt("--filter"), args.Contains("--all")),
                "render" => Render(Need(pos, 1, "render <spec.json>")),
                "synth" => SynthCmd(Need(pos, 1, "synth <recipe.json> <out.wav>"), Need(pos, 2, "synth <recipe.json> <out.wav>")),
                "analyze" => AnalyzeCmd(Need(pos, 1, "analyze <file.wav>"), Opt("--png")),
                "convert" => Convert(Need(pos, 1, "convert <in> <out>"), Need(pos, 2, "convert <in> <out>"), int.Parse(Opt("--bits") ?? "16"), args.Contains("--mono"), Opt("--fx"), Opt("--rate") is string r ? int.Parse(r) : null),
                _ => throw new ArgumentException("commands: scan, list, probe, params, render, synth, analyze, convert (see Tools/SoundLab/Program.cs)"),
            };
            Report(new Dictionary<string, object> { ["ok"] = true, ["result"] = result });
            return Quit(0);
        }
        catch (Exception e)
        {
            Report(new Dictionary<string, object> { ["ok"] = false, ["error"] = e.Message, ["where"] = e.GetType().Name });
            return Quit(1);
        }
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern uint SetErrorMode(uint mode);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);

    /// <summary>
    /// Ends at once, skipping the plugin DLLs' own shutdown: some (Waves' WaveShell) crash while unloading at exit,
    /// which shows the user a Windows error box even though the work and its report are already done.
    /// </summary>
    static int Quit(int code)
    {
        Console.Out.Flush();
        SetErrorMode(0x0003);   // no crash or critical-error dialogs if anything still goes wrong on the way out
        TerminateProcess(GetCurrentProcess(), (uint)code);
        return code;
    }

    static string Need(string[] pos, int i, string usage) => pos.ElementAtOrDefault(i) ?? throw new ArgumentException("usage: " + usage);

    static int Report(object o)
    {
        string json = JsonSerializer.Serialize(o, Pretty);
        Console.WriteLine(json);
        if (reportPath != null) { File.WriteAllText(reportPath + ".tmp", json); File.Move(reportPath + ".tmp", reportPath, true); }
        return 0;
    }

    // ------------------------------------------------------------ finding plugins

    static string CachePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RelicSoundLab", "plugins.json");

    sealed record Entry(string File, long Stamp, List<ClassInfo> Classes, string? Error);

    static List<Entry> Scan(bool refresh)
    {
        var old = !refresh && File.Exists(CachePath) ? JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(CachePath)) ?? new() : new();
        var byFile = old.ToDictionary(e => e.File, StringComparer.OrdinalIgnoreCase);
        var files = Plugin.All().ToList();
        var reaper = ReaperNames();
        var result = new List<Entry>();
        // Never loads a plugin (loading alone runs some plugins' licence checks): what's in each one comes from
        // its own moduleinfo.json, else REAPER's plugin list (read only), else just its file name.
        foreach (var f in files)
        {
            long stamp = Directory.Exists(f) ? Directory.GetLastWriteTimeUtc(f).Ticks : File.GetLastWriteTimeUtc(f).Ticks;
            if (byFile.TryGetValue(f, out var e) && e.Stamp == stamp && e.Error == null) { result.Add(e); continue; }
            var info = Path.Combine(f, "Contents", "Resources", "moduleinfo.json");
            List<ClassInfo>? classes = null;
            if (File.Exists(info)) try { classes = FromModuleInfo(info); } catch { }
            string key = ReaperKey(Path.GetFileName(f));
            classes ??= reaper.TryGetValue(key, out var rc) ? rc : new() { new ClassInfo("", Path.GetFileNameWithoutExtension(f), "Audio Module Class", "", "", "") };
            result.Add(new Entry(f, stamp, classes, null));
        }
        var list = result.OrderBy(e => Path.GetFileNameWithoutExtension(e.File), StringComparer.OrdinalIgnoreCase).ToList();
        Directory.CreateDirectory(Path.GetDirectoryName(CachePath)!);
        File.WriteAllText(CachePath, JsonSerializer.Serialize(list));
        return list;
    }

    static List<ClassInfo> FromModuleInfo(string path)
    {
        var doc = JsonDocument.Parse(File.ReadAllText(path), Loose).RootElement;
        string vendor = doc.TryGetProperty("Factory Info", out var fi) && fi.TryGetProperty("Vendor", out var v) ? v.GetString() ?? "" : "";
        return doc.GetProperty("Classes").EnumerateArray().Select(c => new ClassInfo(
            c.GetProperty("CID").GetString() ?? "", c.GetProperty("Name").GetString() ?? "", c.GetProperty("Category").GetString() ?? "",
            c.TryGetProperty("Sub Categories", out var sc) ? string.Join("|", sc.EnumerateArray().Select(x => x.GetString())) : "",
            c.TryGetProperty("Vendor", out var cv) ? cv.GetString() ?? vendor : vendor,
            c.TryGetProperty("Version", out var ver) ? ver.GetString() ?? "" : "")).ToList();
    }

    /// <summary>REAPER writes file names with spaces and dashes as underscores.</summary>
    static string ReaperKey(string file) => file.Replace(' ', '_').Replace('-', '_');

    /// <summary>REAPER's own plugin list (reaper-vstplugins64.ini), read only: file -> class names, vendor, instrument flag.</summary>
    static Dictionary<string, List<ClassInfo>> ReaperNames()
    {
        var map = new Dictionary<string, List<ClassInfo>>(StringComparer.OrdinalIgnoreCase);
        string ini = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "REAPER", "reaper-vstplugins64.ini");
        if (!File.Exists(ini)) return map;
        foreach (var line in File.ReadLines(ini))
        {
            int eq = line.IndexOf('='), comma = line.LastIndexOf(',');
            if (eq < 0 || comma < eq || !line[..eq].Contains(".vst3", StringComparison.OrdinalIgnoreCase)) continue;
            string file = ReaperKey(line[..eq].Split('<')[0]);
            string rest = line[(comma + 1)..];
            bool instrument = rest.EndsWith("!!!VSTi");
            if (instrument) rest = rest[..^7];
            string vendor = rest.EndsWith(')') && rest.LastIndexOf('(') is int lp and > 0 ? rest[(lp + 1)..^1] : "";
            string name = vendor.Length > 0 ? rest[..rest.LastIndexOf('(')].Trim() : rest.Trim();
            if (name.Length == 0) continue;
            if (!map.TryGetValue(file, out var l)) map[file] = l = new();
            l.Add(new ClassInfo("", name, "Audio Module Class", instrument ? "Instrument" : "Fx", vendor, ""));
        }
        return map;
    }

    static object List(string? filter, bool instruments, bool effects)
    {
        var entries = File.Exists(CachePath) ? JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(CachePath))! : Scan(false);
        var rows = entries.SelectMany(e => e.Classes.Where(c => c.Category == "Audio Module Class")
                .Select(c => new { plugin = Path.GetFileNameWithoutExtension(e.File), @class = c.Name, vendor = c.Vendor, kind = c.Instrument ? "instrument" : "effect",
                                   categories = c.SubCategories, licensed = Licence.Allowed(e.File, c.Name, e.Classes.Count(x => x.Category == "Audio Module Class")) }))
            .Where(r => filter == null || $"{r.plugin} {r.@class} {r.vendor} {r.categories}".Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Where(r => !instruments || r.kind == "instrument").Where(r => !effects || r.kind == "effect").ToList();
        return new { count = rows.Count, licensed_count = rows.Count(r => r.licensed), licence_list = Licence.FilePath, plugins = rows };
    }

    // ------------------------------------------------------------ one plugin's parameters

    static object Params(string name, string? cls, string? filter, bool all)
    {
        using var p = Plugin.Load(name, cls, 44100, 512);
        var rows = p.Params.Where(x => all || !x.Hidden)
            .Where(x => filter == null || x.Title.Contains(filter, StringComparison.OrdinalIgnoreCase))
            .Select(x => new { name = x.Title, id = x.Id, value = Math.Round(p.Get(x.Id), 4), shows = p.Display(x.Id), units = x.Units, steps = x.Steps, @default = Math.Round(x.Default, 4),
                               flags = string.Join(",", new[] { x.ReadOnly ? "read-only" : null, x.Bypass ? "bypass" : null, x.Hidden ? "hidden" : null }.Where(s => s != null)) })
            .ToList();
        return new { plugin = p.Name, vendor = p.Vendor, file = p.File, kind = p.IsInstrument ? "instrument" : "effect", categories = p.SubCategories,
                     input_channels = p.InChannels, latency_samples = p.Latency, parameter_count = p.Params.Count, shown = rows.Count, parameters = rows, notes = p.Notes };
    }

    // ------------------------------------------------------------ render through a chain

    static object Render(string specPath)
    {
        var spec = JsonDocument.Parse(File.ReadAllText(specPath), Loose).RootElement;
        string dir = Path.GetDirectoryName(Path.GetFullPath(specPath))!;
        string Abs(string p) => Path.IsPathRooted(p) ? p : Path.Combine(dir, p);
        Audio? input = null;
        if (spec.TryGetProperty("input", out var inp))
            input = inp.ValueKind == JsonValueKind.String ? Audio.Read(Abs(inp.GetString()!))
                  : inp.TryGetProperty("synth", out var rec) ? Synth.Make(rec, 0, dir) : throw new ArgumentException("input: a .wav path or {\"synth\": recipe}");
        int rate = Synth.Int(spec, "rate", input?.Rate ?? 44100);
        int block = Synth.Int(spec, "block", 512);
        var notes = new List<(int, int, int, float)>();
        double notesEnd = 0;
        if (spec.TryGetProperty("notes", out var ns))
            foreach (var n in ns.EnumerateArray())
            {
                double st = Synth.Num(n, "start", 0), len = Synth.Num(n, "length", 0.5), vel = Synth.Num(n, "velocity", 0.8);
                if (vel > 1) vel /= 127.0;
                int pitch = n.GetProperty("pitch") is var pe && pe.ValueKind == JsonValueKind.String ? Pitch(pe.GetString()!) : n.GetProperty("pitch").GetInt32();
                notes.Add(((int)(st * rate), (int)((st + len) * rate), pitch, (float)vel));
                notesEnd = Math.Max(notesEnd, st + len);
            }
        double length = Synth.Num(spec, "length", Math.Max(input?.Seconds ?? 0, notesEnd));
        double tail = Synth.Num(spec, "tail", 2.0);
        int total = (int)((length + tail) * rate);
        if (total <= 0) throw new ArgumentException("nothing to render: give an input, notes, or a length");
        var steps = new List<object>();
        Audio? current = input;
        int index = 0;
        foreach (var link in spec.GetProperty("chain").EnumerateArray())
        {
            string name = link.GetProperty("plugin").GetString()!;
            if (Synth.Bool(link, "bypass", false)) { steps.Add(new { plugin = name, bypassed = true }); index++; continue; }
            var sw = Stopwatch.StartNew();
            using var p = Plugin.Load(name, link.TryGetProperty("class", out var c) ? c.GetString() : null, rate, block, Synth.Bool(spec, "offline", true));
            if (link.TryGetProperty("preset", out var pr)) p.LoadPreset(Abs(pr.GetString()!));
            var auto = new Dictionary<uint, List<(int, double)>>();
            var set = new Dictionary<string, string>();
            if (link.TryGetProperty("params", out var ps))
                foreach (var kv in ps.EnumerateObject())
                {
                    var info = p.FindParam(kv.Name);
                    double v = p.Normalized(info, kv.Value.ValueKind == JsonValueKind.String ? kv.Value.GetString()! : kv.Value.GetRawText(), kv.Value.ValueKind == JsonValueKind.Number);
                    p.SetNow(info.Id, v);
                    auto[info.Id] = new() { (0, v) };
                    set[info.Title] = p.Display(info.Id, v);
                }
            if (link.TryGetProperty("automation", out var au))
                foreach (var kv in au.EnumerateObject())
                {
                    var info = p.FindParam(kv.Name);
                    var pts = kv.Value.EnumerateArray().Select(pt => ((int)(pt[0].GetDouble() * rate),
                        p.Normalized(info, pt[1].ValueKind == JsonValueKind.String ? pt[1].GetString()! : pt[1].GetRawText(), pt[1].ValueKind == JsonValueKind.Number))).OrderBy(x => x.Item1).ToList();
                    if (pts.Count > 0) p.SetNow(info.Id, pts[0].Item2);
                    auto[info.Id] = pts;
                    set[info.Title] = $"automated: {string.Join(" -> ", pts.Select(x => $"{p.Display(info.Id, x.Item2)} @{x.Item1 / (double)rate:0.##}s"))}";
                }
            bool feedNotes = index == 0 || p.IsInstrument;
            if (notes.Count > 0 && !feedNotes) p.Notes.Add("notes go to the first plugin or an instrument; this one only gets audio");
            if (current == null && !p.IsInstrument) p.Notes.Add("no input audio: an effect with nothing going in makes only its own noise");
            current = p.Process(current, feedNotes ? notes : new(), auto, total);
            if (link.TryGetProperty("save_preset", out var sp)) { p.SavePreset(Abs(sp.GetString()!), new Guid(System.Convert.FromHexString(p.CidHex)).ToString("N").ToUpperInvariant()); }
            steps.Add(new { plugin = p.Name, vendor = p.Vendor, kind = p.IsInstrument ? "instrument" : "effect", set, latency_samples = p.Latency, ms = sw.ElapsedMilliseconds, notes = p.Notes });
            index++;
        }
        if (current == null) throw new ArgumentException("the chain made no audio");
        if (Synth.Bool(spec, "mono", false)) current = current.WithChannels(1);
        if (spec.TryGetProperty("fx", out var fx)) foreach (var f in fx.EnumerateArray()) Effects.Apply(current, f, new Random(1));
        if (spec.TryGetProperty("normalize", out var nm) && nm.ValueKind == JsonValueKind.Number) current.Normalize((float)nm.GetDouble());
        string outPath = Abs(spec.GetProperty("out").GetString()!);
        current.Write(outPath, Synth.Int(spec, "bits", 16));
        string? png = spec.TryGetProperty("png", out var pg) ? Abs(pg.GetString()!) : null;
        if (png != null) Analyze.Picture(current, png);
        return new { @out = outPath, png, chain = steps, stats = Analyze.Stats(current) };
    }

    /// <summary>"C4" = 60 (middle C), "A#3", "Eb5".</summary>
    static int Pitch(string s)
    {
        s = s.Trim();
        int note = "C D EF G A B".IndexOf(char.ToUpperInvariant(s[0]));
        if (note < 0) throw new ArgumentException($"bad note '{s}'");
        int i = 1;
        if (i < s.Length && s[i] == '#') { note++; i++; } else if (i < s.Length && s[i] == 'b') { note--; i++; }
        return (int.Parse(s[i..]) + 1) * 12 + note;
    }

    // ------------------------------------------------------------ synth, analyze, convert

    static object SynthCmd(string recipePath, string outPath)
    {
        var r = JsonDocument.Parse(File.ReadAllText(recipePath), Loose).RootElement;
        int variants = Math.Max(1, Synth.Int(r, "variants", 1));
        string dir = Path.GetDirectoryName(Path.GetFullPath(recipePath))!;
        var made = new List<object>();
        for (int v = 0; v < variants; v++)
        {
            var a = Synth.Make(r, v, dir);
            string path = variants == 1 ? outPath : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outPath))!, $"{Path.GetFileNameWithoutExtension(outPath)}_{v}.wav");
            a.Write(path, Synth.Int(r, "bits", 16));
            string? png = null;
            if (Synth.Bool(r, "png", true)) { png = Path.ChangeExtension(path, ".png"); Analyze.Picture(a, png); }
            made.Add(new { file = path, png, stats = Analyze.Stats(a) });
        }
        return made;
    }

    static object AnalyzeCmd(string wav, string? png)
    {
        var a = Audio.Read(wav);
        if (png != null) Analyze.Picture(a, png);
        return new { file = wav, png, stats = Analyze.Stats(a) };
    }

    static object Convert(string inPath, string outPath, int bits, bool mono, string? fxPath, int? rate)
    {
        var a = Audio.Read(inPath);
        if (mono) a = a.WithChannels(1);
        if (rate is int to) a = a.WithRate(to);
        if (fxPath != null) foreach (var f in JsonDocument.Parse(File.ReadAllText(fxPath), Loose).RootElement.EnumerateArray()) Effects.Apply(a, f, new Random(1));
        a.Write(outPath, bits);
        return new { file = outPath, stats = Analyze.Stats(a) };
    }
}
