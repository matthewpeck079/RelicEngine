using System.Diagnostics;
using System.Globalization;

namespace RelicEngine.Core;

/// <summary>
/// How long each part of a frame takes: the engine's phases, every kind of entity, and each part of drawing a level.
/// Off unless asked for ("--profile level.json", which plays the level with the flow-field bot and writes the numbers).
/// While off, Measure returns a do-nothing scope, so leaving it in the code costs next to nothing.
///
///   using (Profiler.Measure("draw: foliage")) { ... }
///
/// Times are CPU time. Drawing calls hand work to the GPU and return; the GPU's own time shows up in "present"
/// (the swap waits for the GPU to finish), so a high "present" means the pictures, not the code, are the cost.
/// Following the frame-budget tip in docs/pragmatic-game-developer-tips.md: 16.7 ms a frame for 60 fps, 33.3 for 30.
/// </summary>
public static class Profiler
{
    public static bool On;

    sealed class Stat { public double Frame, Total, Max, Kb; }
    static readonly Dictionary<string, Stat> stats = new();
    static readonly List<(int Frame, double Ms, string Worst, double GcMs)> spikes = new();
    static int frames;

    // The garbage collector: what each frame allocated and how long the GC stopped the game (a C# engine's hitches).
    static bool gcPrimed;
    static long lastAllocated;
    static TimeSpan lastPause;
    static readonly int[] lastCollections = new int[3], collections = new int[3];
    static double allocTotalKb, allocMaxKb, pauseTotalMs, pauseMaxMs;
    static readonly double TickMs = 1000.0 / Stopwatch.Frequency;

    public readonly struct Scope : IDisposable
    {
        readonly string? name;
        readonly long start, bytes;
        internal Scope(string name) { this.name = name; bytes = GC.GetAllocatedBytesForCurrentThread(); start = Stopwatch.GetTimestamp(); }
        public void Dispose() { if (name != null) Add(name, (Stopwatch.GetTimestamp() - start) * TickMs, GC.GetAllocatedBytesForCurrentThread() - bytes); }
    }

    public static Scope Measure(string name) => On ? new Scope(name) : default;
    static readonly Action<string, double> addGpu = (name, ms) => Add(name, ms, 0);

    static void Add(string name, double ms, long bytes)
    {
        if (!stats.TryGetValue(name, out var s)) stats[name] = s = new Stat();
        s.Frame += ms;
        s.Kb += bytes / 1024.0;
    }

    /// <summary>By the engine at the end of every frame.</summary>
    internal static void EndFrame()
    {
        if (!On) return;
        double gcMs = SampleGc();
        GpuTimer.EndFrame(addGpu);
        frames++;
        foreach (var s in stats.Values) { s.Total += s.Frame; s.Max = Math.Max(s.Max, s.Frame); }
        if (stats.TryGetValue("frame", out var f))
        {
            string worst = stats.Where(kv => kv.Key != "frame" && !kv.Key.StartsWith("frame:") && !kv.Key.StartsWith("gpu:")).OrderByDescending(kv => kv.Value.Frame).Select(kv => $"{kv.Key} {kv.Value.Frame:0.0}").FirstOrDefault() ?? "";
            spikes.Add((Clock.Frame, f.Frame, worst, gcMs));
            if (spikes.Count > 400) { spikes.Sort((a, b) => b.Ms.CompareTo(a.Ms)); spikes.RemoveRange(20, spikes.Count - 20); }
        }
        foreach (var s in stats.Values) s.Frame = 0;
    }

    public static double AverageFrameMs => frames > 0 && stats.TryGetValue("frame", out var f) ? f.Total / frames : 0;

    /// <summary>This frame's GC pause (ms), and its allocations and collections added to the totals.</summary>
    static double SampleGc()
    {
        long allocated = GC.GetTotalAllocatedBytes();
        TimeSpan pause = GC.GetTotalPauseDuration();
        double kb = 0, ms = 0;
        if (gcPrimed)
        {
            kb = (allocated - lastAllocated) / 1024.0;
            ms = (pause - lastPause).TotalMilliseconds;
            for (int g = 0; g < 3; g++) collections[g] += GC.CollectionCount(g) - lastCollections[g];
        }
        lastAllocated = allocated;
        lastPause = pause;
        for (int g = 0; g < 3; g++) lastCollections[g] = GC.CollectionCount(g);
        gcPrimed = true;
        allocTotalKb += kb; allocMaxKb = Math.Max(allocMaxKb, kb);
        pauseTotalMs += ms; pauseMaxMs = Math.Max(pauseMaxMs, ms);
        return ms;
    }

    public static void Reset()
    {
        stats.Clear(); spikes.Clear(); frames = 0;
        gcPrimed = false; allocTotalKb = allocMaxKb = pauseTotalMs = pauseMaxMs = 0;
        Array.Clear(collections);
    }

    public static IEnumerable<string> Report()
    {
        var inv = CultureInfo.InvariantCulture;
        double avg = AverageFrameMs;
        yield return string.Format(inv, "Frames: {0}. Average frame {1:0.00} ms ({2:0} fps), worst {3:0.00} ms. Budget: 16.7 ms for 60 fps, 33.3 for 30.",
                                   frames, avg, avg > 0 ? 1000 / avg : 0, stats.TryGetValue("frame", out var fr) ? fr.Max : 0);
        yield return string.Format(inv, "Garbage collector: allocates {0:0.0} KB a frame on average (worst {1:0} KB); stopped the game {2:0.0} ms in all " +
                                        "(worst frame {3:0.0} ms); collections gen0 {4}, gen1 {5}, gen2 {6}.",
                                   allocTotalKb / Math.Max(1, frames), allocMaxKb, pauseTotalMs, pauseMaxMs, collections[0], collections[1], collections[2]);
        yield return "";
        yield return string.Format(inv, "{0,-40} {1,9} {2,9} {3,7} {4,9}", "part (ms a frame, CPU)", "average", "worst", "share", "KB/frame");
        foreach (var (name, s) in stats.Where(kv => kv.Key != "frame").OrderByDescending(kv => kv.Value.Total))
        {
            double a = s.Total / Math.Max(1, frames);
            if (a < 0.005 && s.Max < 0.5) continue;
            yield return string.Format(inv, "{0,-40} {1,9:0.000} {2,9:0.00} {3,6:0}% {4,9:0.0}", name, a, s.Max, avg > 0 ? 100 * a / avg : 0, s.Kb / Math.Max(1, frames));
        }
        yield return "";
        yield return "Worst frames (frame, ms, what took longest in it, and the GC's pause in it):";
        foreach (var (f, ms, worst, gc) in spikes.OrderByDescending(s => s.Ms).Take(8))
            yield return string.Format(inv, "  {0,6} {1,7:0.00} ms   {2}{3}", f, ms, worst, gc >= 0.05 ? $"   (GC {gc:0.0} ms)" : "");
    }
}
