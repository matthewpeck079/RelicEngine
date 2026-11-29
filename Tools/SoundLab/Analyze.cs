using System.IO.Compression;
using System.Numerics;

namespace SoundLab;

/// <summary>What a sound is, in numbers (levels, timing, brightness) and as a picture (waveform over spectrogram).</summary>
static class Analyze
{
    public static Dictionary<string, object> Stats(Audio a)
    {
        double sum = 0, dc = 0; float peak = 0; int peakAt = 0, clipped = 0, nan = 0;
        foreach (var c in a.Ch)
            for (int i = 0; i < c.Length; i++)
            {
                float s = c[i];
                if (!float.IsFinite(s)) { nan++; continue; }
                sum += s * s; dc += s;
                if (Math.Abs(s) > peak) { peak = Math.Abs(s); peakAt = i; }
                if (Math.Abs(s) >= 0.999f) clipped++;
            }
        long n = Math.Max(1, (long)a.Length * a.Ch.Length);
        double rms = Math.Sqrt(sum / n);
        // envelope in 5 ms windows: when it starts, when it's down 60 dB from the peak
        int win = Math.Max(1, a.Rate / 200);
        var env = new List<double>();
        for (int i = 0; i < a.Length; i += win)
        {
            double m = 0;
            foreach (var c in a.Ch) for (int k = i; k < Math.Min(i + win, c.Length); k++) m = Math.Max(m, Math.Abs(c[k]));
            env.Add(m);
        }
        int onset = env.FindIndex(v => v > peak * 0.1);
        int end = env.FindLastIndex(v => v > peak * 0.001);
        var (centroid, low, mid, high) = Spectrum(a);
        string Db(double v) => v <= 1e-9 ? "-inf" : (20 * Math.Log10(v)).ToString("0.0");
        var warn = new List<string>();
        if (nan > 0) warn.Add($"{nan} NaN/inf samples");
        if (clipped > 0) warn.Add($"{clipped} samples at full scale (clipping)");
        if (rms < 0.002) warn.Add("nearly silent");
        if (Math.Abs(dc / n) > 0.01) warn.Add($"DC offset {dc / n:0.000}");
        if (onset * win / (double)a.Rate > 0.05) warn.Add($"{onset * win * 1000 / a.Rate} ms of silence before it starts (a game sound should start at once)");
        return new()
        {
            ["seconds"] = Math.Round(a.Seconds, 3), ["rate"] = a.Rate, ["channels"] = a.Ch.Length,
            ["peak_db"] = Db(peak), ["peak_at_s"] = Math.Round(peakAt / (double)a.Rate, 3), ["rms_db"] = Db(rms),
            ["crest_db"] = rms > 0 ? Math.Round(20 * Math.Log10(peak / rms), 1) : 0,
            ["starts_at_s"] = Math.Round(Math.Max(0, onset) * win / (double)a.Rate, 3),
            ["audible_until_s"] = Math.Round((end + 1) * win / (double)a.Rate, 3),
            ["brightness_hz"] = Math.Round(centroid), ["energy_low_mid_high"] = $"{low:0}% / {mid:0}% / {high:0}% (<250 Hz / 250-4k / >4k)",
            ["warnings"] = warn,
        };
    }

    static (double Centroid, double Low, double Mid, double High) Spectrum(Audio a)
    {
        const int N = 2048;
        double wsum = 0, fsum = 0, lo = 0, mi = 0, hi = 0;
        var buf = new Complex[N];
        for (int start = 0; start + N <= Math.Max(N, a.Length); start += N / 2)
        {
            for (int i = 0; i < N; i++)
            {
                double s = 0; foreach (var c in a.Ch) s += start + i < c.Length ? c[start + i] : 0;
                buf[i] = s * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1)));
            }
            Fft(buf);
            for (int k = 1; k < N / 2; k++)
            {
                double m = buf[k].Magnitude, f = k * a.Rate / (double)N, p = m * m;
                wsum += m; fsum += m * f;
                if (f < 250) lo += p; else if (f < 4000) mi += p; else hi += p;
            }
            if (start + N >= a.Length) break;
        }
        double tot = Math.Max(1e-12, lo + mi + hi);
        return (wsum > 0 ? fsum / wsum : 0, lo / tot * 100, mi / tot * 100, hi / tot * 100);
    }

    static void Fft(Complex[] x)
    {
        int n = x.Length;
        for (int i = 1, j = 0; i < n; i++) { int bit = n >> 1; for (; (j & bit) != 0; bit >>= 1) j ^= bit; j ^= bit; if (i < j) (x[i], x[j]) = (x[j], x[i]); }
        for (int len = 2; len <= n; len <<= 1)
        {
            var w = Complex.FromPolarCoordinates(1, -2 * Math.PI / len);
            for (int i = 0; i < n; i += len) { var wn = Complex.One; for (int k = 0; k < len / 2; k++) { var u = x[i + k]; var v = x[i + k + len / 2] * wn; x[i + k] = u + v; x[i + k + len / 2] = u - v; wn *= w; } }
        }
    }

    /// <summary>A 1000x400 picture: waveform (top 120 px) over a log-frequency spectrogram, 1 s ticks.</summary>
    public static void Picture(Audio a, string path)
    {
        const int W = 1000, H = 400, WH = 120;
        var px = new byte[W * H * 3];
        void Set(int x, int y, int r, int g, int b) { if (x < 0 || y < 0 || x >= W || y >= H) return; int i = (y * W + x) * 3; px[i] = (byte)r; px[i + 1] = (byte)g; px[i + 2] = (byte)b; }
        for (int i = 0; i < px.Length; i += 3) { px[i] = 18; px[i + 1] = 20; px[i + 2] = 24; }
        int len = Math.Max(1, a.Length);
        for (int x = 0; x < W; x++)
        {
            int s0 = (int)((long)x * len / W), s1 = Math.Max(s0 + 1, (int)((long)(x + 1) * len / W));
            float mn = 0, mx = 0;
            foreach (var c in a.Ch) for (int i = s0; i < Math.Min(s1, c.Length); i++) { mn = Math.Min(mn, c[i]); mx = Math.Max(mx, c[i]); }
            int y0 = (int)(WH / 2 - mx * (WH / 2 - 2)), y1 = (int)(WH / 2 - mn * (WH / 2 - 2));
            for (int y = y0; y <= y1; y++) Set(x, y, 120, 200, 255);
            Set(x, WH / 2, 60, 70, 80);
        }
        const int N = 1024;
        var buf = new Complex[N];
        int sh = H - WH;
        for (int x = 0; x < W; x++)
        {
            int start = (int)((long)x * len / W) - N / 2;
            for (int i = 0; i < N; i++)
            {
                double s = 0; foreach (var c in a.Ch) { int k = start + i; s += k >= 0 && k < c.Length ? c[k] : 0; }
                buf[i] = s * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1)));
            }
            Fft(buf);
            for (int y = 0; y < sh; y++)
            {
                double f = 30 * Math.Pow(20000 / 30.0, (sh - 1 - y) / (double)(sh - 1));   // 30 Hz .. 20 kHz, log
                int k = Math.Clamp((int)(f * N / a.Rate), 1, N / 2 - 1);
                double db = 20 * Math.Log10(buf[k].Magnitude + 1e-9);
                double v = Math.Clamp((db + 60) / 80, 0, 1);
                Set(x, WH + y, (int)(255 * Math.Min(1, v * 1.6)), (int)(255 * Math.Clamp(v * 1.6 - 0.5, 0, 1)), (int)(255 * Math.Clamp(1.2 - Math.Abs(v - 0.35) * 3, 0, 1) * v));
            }
        }
        foreach (double hz in new[] { 100.0, 1000, 10000 })
        {
            int y = WH + (int)((sh - 1) - Math.Log(hz / 30) / Math.Log(20000 / 30.0) * (sh - 1));
            for (int x = 0; x < W; x += 4) Set(x, y, 90, 90, 90);
        }
        for (double t = 1; t < a.Seconds; t += 1) { int x = (int)(t / a.Seconds * W); for (int y = 0; y < H; y += 3) Set(x, y, 90, 90, 90); }
        Png(path, W, H, px);
    }

    static void Png(string path, int w, int h, byte[] rgb)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var raw = new byte[h * (w * 3 + 1)];
        for (int y = 0; y < h; y++) Buffer.BlockCopy(rgb, y * w * 3, raw, y * (w * 3 + 1) + 1, w * 3);
        using var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Optimal, true)) zs.Write(raw);
        using var f = new BinaryWriter(File.Create(path));
        f.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        void Chunk(string type, byte[] data)
        {
            var t = System.Text.Encoding.ASCII.GetBytes(type);
            f.Write(BitConverter.GetBytes(data.Length).Reverse().ToArray()); f.Write(t); f.Write(data);
            f.Write(BitConverter.GetBytes(Crc(t.Concat(data).ToArray())).Reverse().ToArray());
        }
        var ihdr = new byte[13];
        BitConverter.GetBytes(w).Reverse().ToArray().CopyTo(ihdr, 0); BitConverter.GetBytes(h).Reverse().ToArray().CopyTo(ihdr, 4);
        ihdr[8] = 8; ihdr[9] = 2;
        Chunk("IHDR", ihdr); Chunk("IDAT", z.ToArray()); Chunk("IEND", Array.Empty<byte>());
    }

    static uint Crc(byte[] d)
    {
        uint c = 0xFFFFFFFF;
        foreach (byte b in d) { c ^= b; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1; }
        return c ^ 0xFFFFFFFF;
    }
}
