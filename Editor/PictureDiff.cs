using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// "--diff <before folder> <after folder> [--out folder]": what changed between two sets of pictures (and reports, traces).
/// Background runs are replays, so the same build gives the same pixels: anything that changed, changed for a reason.
/// For each picture that differs it saves name_diff.png: before | after | the changed pixels in red on a faded copy,
/// with a box round them. Prints a line per file and exits with 1 if anything changed, was added or went missing.
/// </summary>
public static class PictureDiff
{
    const int Threshold = 6;   // per channel, out of 255: smaller differences are noise from the graphics driver

    public static int Run(string before, string after, string? outDir)
    {
        if (!Directory.Exists(before) || !Directory.Exists(after))
        {
            Console.Error.WriteLine($"Both folders must exist: {before}, {after}");
            return 2;
        }
        outDir ??= Path.Combine(after, "diff");
        Directory.CreateDirectory(outDir);
        SetTraceLogLevel(TraceLogLevel.Warning);

        var names = Directory.GetFiles(before).Concat(Directory.GetFiles(after))
            .Select(Path.GetFileName).Where(n => n != null && !n.EndsWith("_diff.png")).Select(n => n!)
            .Distinct().OrderBy(n => n).ToList();
        var lines = new List<string>();
        int changed = 0;
        foreach (var name in names)
        {
            string a = Path.Combine(before, name), b = Path.Combine(after, name);
            if (!File.Exists(a)) { lines.Add($"NEW      {name}"); changed++; continue; }
            if (!File.Exists(b)) { lines.Add($"MISSING  {name}"); changed++; continue; }
            if (File.ReadAllBytes(a).AsSpan().SequenceEqual(File.ReadAllBytes(b))) { lines.Add($"same     {name}"); continue; }
            if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add($"CHANGED  {name}   {TextChange(a, b)}");
                changed++;
                continue;
            }
            string? result = ComparePictures(a, b, Path.Combine(outDir, Path.GetFileNameWithoutExtension(name) + "_diff.png"));
            if (result == null) lines.Add($"same     {name}   (only tiny differences)");
            else { lines.Add($"CHANGED  {name}   {result}"); changed++; }
        }
        lines.Add("");
        lines.Add(changed == 0 ? $"No changes in {names.Count} files." : $"{changed} of {names.Count} files changed. Pictures of the changes: {outDir}");
        File.WriteAllLines(Path.Combine(outDir, "diff_report.txt"), lines);
        foreach (var l in lines) Console.WriteLine(l);
        return changed == 0 ? 0 : 1;
    }

    /// <summary>For text files: the first line that differs.</summary>
    static string TextChange(string a, string b)
    {
        var la = File.ReadAllLines(a); var lb = File.ReadAllLines(b);
        for (int i = 0; i < Math.Max(la.Length, lb.Length); i++)
        {
            string x = i < la.Length ? la[i] : "(nothing)", y = i < lb.Length ? lb[i] : "(nothing)";
            if (x != y) return $"first at line {i + 1} of {lb.Length}: \"{Cut(x)}\" -> \"{Cut(y)}\"";
        }
        return "(line endings only)";
        static string Cut(string s) => s.Length > 70 ? s[..70] + "..." : s;
    }

    /// <summary>Null if the pictures match; otherwise how much changed, and the picture of it is saved.</summary>
    static unsafe string? ComparePictures(string a, string b, string diffPath)
    {
        Image ia = LoadImage(a), ib = LoadImage(b);
        try
        {
            if (ia.Width != ib.Width || ia.Height != ib.Height) return $"size {ia.Width}x{ia.Height} -> {ib.Width}x{ib.Height}";
            ImageFormat(ref ia, PixelFormat.UncompressedR8G8B8A8);
            ImageFormat(ref ib, PixelFormat.UncompressedR8G8B8A8);
            int w = ia.Width, h = ia.Height, n = 0;
            int x0 = w, y0 = h, x1 = -1, y1 = -1;
            var pa = (byte*)ia.Data; var pb = (byte*)ib.Data;
            var heat = GenImageColor(w, h, Color.Black);
            var ph = (byte*)heat.Data;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    int d = Math.Max(Math.Abs(pa[i] - pb[i]), Math.Max(Math.Abs(pa[i + 1] - pb[i + 1]), Math.Abs(pa[i + 2] - pb[i + 2])));
                    byte grey = (byte)((pb[i] + pb[i + 1] + pb[i + 2]) / 9 + 30);
                    if (d > Threshold)
                    {
                        n++;
                        x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                        ph[i] = 255; ph[i + 1] = (byte)Math.Max(0, 120 - d); ph[i + 2] = 40;
                    }
                    else { ph[i] = ph[i + 1] = ph[i + 2] = grey; }
                    ph[i + 3] = 255;
                }
            if (n == 0) { UnloadImage(heat); return null; }
            ImageDrawRectangleLines(ref heat, new Rectangle(x0 - 3, y0 - 3, x1 - x0 + 7, y1 - y0 + 7), 2, Color.Yellow);

            var sheet = GenImageColor(w * 3 + 8, h, new Color((byte)20, (byte)20, (byte)24, (byte)255));
            var whole = new Rectangle(0, 0, w, h);
            ImageDraw(ref sheet, ia, whole, new Rectangle(0, 0, w, h), Color.White);
            ImageDraw(ref sheet, ib, whole, new Rectangle(w + 4, 0, w, h), Color.White);
            ImageDraw(ref sheet, heat, whole, new Rectangle(w * 2 + 8, 0, w, h), Color.White);
            UnloadImage(heat);
            ImageFormat(ref sheet, PixelFormat.UncompressedR8G8B8);
            ExportImage(sheet, diffPath);
            UnloadImage(sheet);
            return $"{100.0 * n / (w * h):0.00}% of pixels, in the box x {x0}-{x1}, y {y0}-{y1}";
        }
        finally { UnloadImage(ia); UnloadImage(ib); }
    }
}
