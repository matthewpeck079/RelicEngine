using System.Text.Json;

namespace SoundLab;

/// <summary>A value over time: a number, or breakpoints [[seconds, value], ...] joined by straight lines.</summary>
readonly struct Curve
{
    readonly double[] t, v;
    public Curve(double constant) { t = new[] { 0.0 }; v = new[] { constant }; }
    Curve(double[] t, double[] v) { this.t = t; this.v = v; }

    public static Curve From(JsonElement? e, double fallback)
    {
        if (e is not { } j || j.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return new Curve(fallback);
        if (j.ValueKind == JsonValueKind.Number) return new Curve(j.GetDouble());
        if (j.ValueKind == JsonValueKind.Array)
        {
            var pts = j.EnumerateArray().Select(p => (p[0].GetDouble(), p[1].GetDouble())).OrderBy(p => p.Item1).ToArray();
            if (pts.Length == 0) return new Curve(fallback);
            return new Curve(pts.Select(p => p.Item1).ToArray(), pts.Select(p => p.Item2).ToArray());
        }
        throw new ArgumentException($"expected a number or [[seconds, value], ...], got {j}");
    }

    public double At(double time)
    {
        if (time <= t[0]) return v[0];
        for (int i = 1; i < t.Length; i++)
            if (time < t[i]) return v[i - 1] + (v[i] - v[i - 1]) * (time - t[i - 1]) / (t[i] - t[i - 1]);
        return v[^1];
    }
}

/// <summary>
/// Makes a sound from nothing, from a JSON recipe: layers of oscillators, noise, FM, plucked strings or existing
/// samples, each with its own pitch curve, envelope, filter sweep, pan and start time; then an effects chain.
/// Everything is seeded, so the same recipe gives the same sound. See Recipe in Program.cs for the format.
/// </summary>
static class Synth
{
    public static Audio Make(JsonElement r, int variant, string baseDir)
    {
        int rate = Int(r, "rate", 44100);
        int seed = Int(r, "seed", 1) + variant * 7919;
        var rng = new Random(seed);
        double vary(string key) => r.TryGetProperty("vary", out var vr) && vr.TryGetProperty(key, out var x) ? (rng.NextDouble() * 2 - 1) * x.GetDouble() : 0;
        double pitchMul = Math.Pow(2, vary("pitch") / 12.0);   // vary.pitch in semitones
        double lenMul = 1 + vary("length");
        double length = Num(r, "length", 1.0) * lenMul;
        int channels = Int(r, "channels", 1);
        var a = new Audio(rate, channels, (int)Math.Ceiling(length * rate));

        if (r.TryGetProperty("layers", out var layers))
            foreach (var layer in layers.EnumerateArray()) Layer(a, layer, rng, pitchMul, lenMul, baseDir, vary);

        if (r.TryGetProperty("fx", out var fx)) foreach (var f in fx.EnumerateArray()) Effects.Apply(a, f, rng);
        return a;
    }

    static void Layer(Audio a, JsonElement L, Random rng, double pitchMul, double lenMul, string baseDir, Func<string, double> vary)
    {
        int rate = a.Rate;
        string osc = Str(L, "osc", "sine");
        double start = Num(L, "start", 0), dur = Num(L, "length", a.Seconds - start) * lenMul;
        var freq = Curve.From(Prop(L, "freq"), 220);
        var amp = Curve.From(Prop(L, "amp"), 0.8);
        var pan = Curve.From(Prop(L, "pan"), 0);
        double detune = Math.Pow(2, Num(L, "detune", 0) / 1200.0);
        double pw = Num(L, "pw", 0.5);
        var env = Envelope(L, dur);
        int s0 = (int)(start * rate), n = (int)(dur * rate);
        double phase = rng.NextDouble() * (Bool(L, "random_phase", false) ? 1 : 0), modPhase = 0;
        double fmRatio = 0, fmIndex = 0;
        if (L.TryGetProperty("fm", out var fm)) { fmRatio = Num(fm, "ratio", 2); fmIndex = Num(fm, "index", 2); }
        double pink0 = 0, pink1 = 0, pink2 = 0, brown = 0;
        int unison = Math.Max(1, Int(L, "unison", 1));
        double spread = Num(L, "spread", 12);   // cents between unison voices
        var uPhase = Enumerable.Range(0, unison).Select(_ => rng.NextDouble()).ToArray();

        Audio? sample = null; double sPos = 0;
        if (osc == "sample")
        {
            string file = Str(L, "file", "");
            sample = Audio.Read(Path.IsPathRooted(file) ? file : Path.Combine(baseDir, file));
            if (sample.Rate != rate) Console.Error.WriteLine($"note: {file} is {sample.Rate} Hz, read as {rate} Hz (pitch shifts)");
        }
        // plucked string (Karplus-Strong): a burst of noise in a delay line that loses its highs each time round
        double[]? ks = null; int ksPos = 0; double ksDamp = Num(L, "damp", 0.5);
        if (osc == "pluck") { int len = Math.Max(2, (int)(rate / Math.Max(20, freq.At(0) * pitchMul))); ks = new double[len]; for (int i = 0; i < len; i++) ks[i] = rng.NextDouble() * 2 - 1; }

        var filt = L.TryGetProperty("filter", out var fe) ? new Svf(fe) : null;
        var tremolo = L.TryGetProperty("tremolo", out var te) ? (rate: Num(te, "rate", 6), depth: Num(te, "depth", 0.3)) : (rate: 0.0, depth: 0.0);
        var vibrato = L.TryGetProperty("vibrato", out var ve) ? (rate: Num(ve, "rate", 5), cents: Num(ve, "cents", 20)) : (rate: 0.0, cents: 0.0);

        for (int i = 0; i < n && s0 + i < a.Length; i++)
        {
            if (s0 + i < 0) continue;
            double t = i / (double)rate;
            double f = freq.At(t) * pitchMul * detune;
            if (vibrato.rate > 0) f *= Math.Pow(2, vibrato.cents * Math.Sin(2 * Math.PI * vibrato.rate * t) / 1200);
            double x = 0;
            switch (osc)
            {
                case "noise": x = rng.NextDouble() * 2 - 1; break;
                case "pink":
                {
                    double w = rng.NextDouble() * 2 - 1;
                    pink0 = 0.99765 * pink0 + w * 0.0990460; pink1 = 0.96300 * pink1 + w * 0.2965164; pink2 = 0.57000 * pink2 + w * 1.0526913;
                    x = (pink0 + pink1 + pink2 + w * 0.1848) * 0.25; break;
                }
                case "brown": brown = Math.Clamp(brown + (rng.NextDouble() * 2 - 1) * 0.04, -1, 1); x = brown; break;
                case "pluck":
                {
                    int next = (ksPos + 1) % ks!.Length;
                    x = ks[ksPos];
                    ks[ksPos] = (ks[ksPos] * (1 - ksDamp) + ks[next] * ksDamp) * 0.996;
                    ksPos = next; break;
                }
                case "sample":
                {
                    int k = (int)sPos; double fr = sPos - k;
                    var ch = sample!.Ch[0];
                    x = k + 1 < ch.Length ? ch[k] * (1 - fr) + ch[k + 1] * fr : 0;
                    sPos += Num(L, "speed", 1.0) * pitchMul; break;
                }
                case "fm":
                {
                    modPhase += f * fmRatio / rate;
                    x = Math.Sin(2 * Math.PI * (phase + fmIndex * Math.Sin(2 * Math.PI * modPhase) / (2 * Math.PI)));
                    phase += f / rate; break;
                }
                default:
                {
                    for (int u = 0; u < unison; u++)
                    {
                        double uf = unison == 1 ? f : f * Math.Pow(2, (u - (unison - 1) / 2.0) * spread / 1200);
                        x += Wave(osc, uPhase[u], pw, uf / rate);
                        uPhase[u] = (uPhase[u] + uf / rate) % 1.0;
                    }
                    x /= Math.Sqrt(unison); break;
                }
            }
            if (filt != null) x = filt.Run(x, t, rate);
            double g = amp.At(t) * env(t);
            if (tremolo.rate > 0) g *= 1 - tremolo.depth * (0.5 + 0.5 * Math.Sin(2 * Math.PI * tremolo.rate * t));
            x *= g;
            if (a.Ch.Length == 1) a.Ch[0][s0 + i] += (float)x;
            else
            {
                double p = Math.Clamp(pan.At(t), -1, 1), ang = (p + 1) * Math.PI / 4;
                a.Ch[0][s0 + i] += (float)(x * Math.Cos(ang));
                a.Ch[1][s0 + i] += (float)(x * Math.Sin(ang));
            }
        }
    }

    /// <summary>Band-limited-ish classic waves (PolyBLEP on the edges, so high notes don't alias badly).</summary>
    static double Wave(string osc, double ph, double pw, double dt)
    {
        double Blep(double t) { if (t < dt) { t /= dt; return t + t - t * t - 1; } if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; } return 0; }
        switch (osc)
        {
            case "sine": return Math.Sin(2 * Math.PI * ph);
            case "saw": return 2 * ph - 1 - Blep(ph);
            case "square":
            case "pulse":
            {
                double w = osc == "square" ? 0.5 : pw;
                double v = ph < w ? 1 : -1;
                return v + Blep(ph) - Blep((ph + 1 - w) % 1.0);
            }
            case "triangle": return 1 - 4 * Math.Abs(ph - 0.5);
            default: throw new ArgumentException($"unknown osc '{osc}' (sine saw square pulse triangle noise pink brown fm pluck sample)");
        }
    }

    /// <summary>"env": {a, d, s, r} (attack, decay, sustain level, release, seconds) or breakpoints [[t, v], ...].</summary>
    static Func<double, double> Envelope(JsonElement L, double dur)
    {
        if (!L.TryGetProperty("env", out var e)) return _ => 1;
        if (e.ValueKind == JsonValueKind.Array) { var c = Curve.From(e, 1); return t => c.At(t); }
        double A = Num(e, "a", 0.005), D = Num(e, "d", 0.1), S = Num(e, "s", 0.0), R = Num(e, "r", 0.05);
        double curve = Num(e, "curve", 3);   // >1: fast-then-slow decays, like real things
        return t =>
        {
            double v = t < A ? t / A : t < A + D ? 1 - (1 - S) * (1 - Math.Pow(1 - (t - A) / D, curve)) : S;
            double rel = dur - R;
            if (R > 0 && t > rel) v *= Math.Max(0, 1 - (t - rel) / R);
            return Math.Max(0, v);
        };
    }

    public static double Num(JsonElement e, string k, double d) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : d;
    public static int Int(JsonElement e, string k, int d) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? (int)v.GetDouble() : d;
    public static string Str(JsonElement e, string k, string d) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : d;
    public static bool Bool(JsonElement e, string k, bool d) => e.TryGetProperty(k, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : d;
    public static JsonElement? Prop(JsonElement e, string k) => e.TryGetProperty(k, out var v) ? v : null;
}

/// <summary>State-variable filter (TPT form, stable under fast sweeps): lowpass, highpass, bandpass, notch.</summary>
sealed class Svf
{
    readonly string type; readonly Curve freq, q; double ic1, ic2;
    public Svf(JsonElement e) { type = Synth.Str(e, "type", "lowpass"); freq = Curve.From(Synth.Prop(e, "freq"), 2000); q = Curve.From(Synth.Prop(e, "q"), 0.707); }
    public double Run(double x, double t, int rate)
    {
        double g = Math.Tan(Math.PI * Math.Clamp(freq.At(t), 10, rate * 0.49) / rate), k = 1 / Math.Max(0.05, q.At(t));
        double a1 = 1 / (1 + g * (g + k)), a2 = g * a1, a3 = g * a2;
        double v3 = x - ic2, v1 = a1 * ic1 + a2 * v3, v2 = ic2 + a2 * ic1 + a3 * v3;
        ic1 = 2 * v1 - ic1; ic2 = 2 * v2 - ic2;
        return type switch { "lowpass" => v2, "bandpass" => v1, "highpass" => x - k * v1 - v2, "notch" => x - k * v1, _ => throw new ArgumentException($"unknown filter '{type}' (lowpass highpass bandpass notch)") };
    }
}

/// <summary>Built-in effects, applied in order: {"type": ...} with its settings.</summary>
static class Effects
{
    public static void Apply(Audio a, JsonElement f, Random rng)
    {
        string type = Synth.Str(f, "type", "");
        int rate = a.Rate;
        switch (type)
        {
            case "gain": { float g = (float)Math.Pow(10, Synth.Num(f, "db", 0) / 20); foreach (var c in a.Ch) for (int i = 0; i < c.Length; i++) c[i] *= g; break; }
            case "normalize": a.Normalize((float)Synth.Num(f, "peak", 0.9)); break;
            case "drive":
            {
                double amt = Synth.Num(f, "amount", 2), mix = Synth.Num(f, "mix", 1);
                foreach (var c in a.Ch) for (int i = 0; i < c.Length; i++) c[i] = (float)(c[i] * (1 - mix) + Math.Tanh(c[i] * amt) / Math.Tanh(amt) * mix);
                break;
            }
            case "bitcrush":
            {
                double steps = Math.Pow(2, Synth.Num(f, "bits", 8) - 1); int hold = Math.Max(1, (int)(rate / Synth.Num(f, "rate", rate)));
                foreach (var c in a.Ch) { float last = 0; for (int i = 0; i < c.Length; i++) { if (i % hold == 0) last = (float)(Math.Round(c[i] * steps) / steps); c[i] = last; } }
                break;
            }
            case "lowpass": case "highpass": case "bandpass": case "notch":
            {
                var json = JsonDocument.Parse($"{{\"type\":\"{type}\",\"freq\":{Synth.Prop(f, "freq")?.GetRawText() ?? "2000"},\"q\":{Synth.Prop(f, "q")?.GetRawText() ?? "0.707"}}}").RootElement;
                foreach (var c in a.Ch) { var s = new Svf(json); for (int i = 0; i < c.Length; i++) c[i] = (float)s.Run(c[i], i / (double)rate, rate); }
                break;
            }
            case "delay":
            {
                int d = (int)(Synth.Num(f, "time", 0.25) * rate); double fb = Synth.Num(f, "feedback", 0.35), mix = Synth.Num(f, "mix", 0.3);
                foreach (var c in a.Ch) { var buf = new float[Math.Max(1, d)]; int p = 0; for (int i = 0; i < c.Length; i++) { float y = buf[p]; buf[p] = (float)(c[i] + y * fb); p = (p + 1) % buf.Length; c[i] = (float)(c[i] + y * mix); } }
                break;
            }
            case "reverb": Reverb(a, Synth.Num(f, "size", 0.6), Synth.Num(f, "damp", 0.4), Synth.Num(f, "mix", 0.25)); break;
            case "reverse": foreach (var c in a.Ch) Array.Reverse(c); break;
            case "fade":
            {
                int fi = (int)(Synth.Num(f, "in", 0.002) * rate), fo = (int)(Synth.Num(f, "out", 0.01) * rate);
                foreach (var c in a.Ch)
                {
                    for (int i = 0; i < Math.Min(fi, c.Length); i++) c[i] *= i / (float)fi;
                    for (int i = 0; i < Math.Min(fo, c.Length); i++) c[c.Length - 1 - i] *= i / (float)fo;
                }
                break;
            }
            case "trim":
            {
                // cut silence off the end (and the start with "start": true) below this level
                float th = (float)Math.Pow(10, Synth.Num(f, "db", -60) / 20);
                int end = a.Length; while (end > 1 && a.Ch.All(c => Math.Abs(c[end - 1]) < th)) end--;
                int begin = 0; if (Synth.Bool(f, "start", false)) while (begin < end - 1 && a.Ch.All(c => Math.Abs(c[begin]) < th)) begin++;
                for (int c = 0; c < a.Ch.Length; c++) a.Ch[c] = a.Ch[c][begin..end];
                break;
            }
            case "pitch":
            {
                // resample: a speed change, so pitch and length change together (tape-style)
                double ratio = Math.Pow(2, Synth.Num(f, "semitones", 0) / 12);
                for (int c = 0; c < a.Ch.Length; c++)
                {
                    var src = a.Ch[c]; var dst = new float[(int)(src.Length / ratio)];
                    for (int i = 0; i < dst.Length; i++) { double p = i * ratio; int k = (int)p; double fr = p - k; dst[i] = k + 1 < src.Length ? (float)(src[k] * (1 - fr) + src[k + 1] * fr) : 0; }
                    a.Ch[c] = dst;
                }
                break;
            }
            default: throw new ArgumentException($"unknown fx '{type}' (gain normalize drive bitcrush lowpass highpass bandpass notch delay reverb reverse fade trim pitch)");
        }
    }

    /// <summary>A small Freeverb-style room: 8 damped combs into 4 allpasses per channel.</summary>
    static void Reverb(Audio a, double size, double damp, double mix)
    {
        int[] combs = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 }, alls = { 556, 441, 341, 225 };
        double fb = 0.7 + size * 0.28, scale = a.Rate / 44100.0;
        int tail = (int)(a.Rate * (0.5 + size * 3));
        for (int c = 0; c < a.Ch.Length; c++)
        {
            var src = a.Ch[c]; var dst = new float[src.Length + tail];
            var cb = combs.Select(l => new float[(int)((l + c * 23) * scale)]).ToArray(); var cf = new double[8]; var cp = new int[8];
            var ab = alls.Select(l => new float[(int)((l + c * 23) * scale)]).ToArray(); var ap = new int[4];
            for (int i = 0; i < dst.Length; i++)
            {
                double x = i < src.Length ? src[i] * 0.015 : 0, y = 0;
                for (int k = 0; k < 8; k++)
                {
                    float o = cb[k][cp[k]];
                    cf[k] = o * (1 - damp) + cf[k] * damp;
                    cb[k][cp[k]] = (float)(x + cf[k] * fb);
                    cp[k] = (cp[k] + 1) % cb[k].Length; y += o;
                }
                for (int k = 0; k < 4; k++) { float o = ab[k][ap[k]]; ab[k][ap[k]] = (float)(y + o * 0.5); y = o - y; ap[k] = (ap[k] + 1) % ab[k].Length; }
                dst[i] = (float)((i < src.Length ? src[i] : 0) * (1 - mix) + y * mix * 3);
            }
            a.Ch[c] = dst;
        }
    }
}
