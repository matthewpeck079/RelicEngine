using System.Text;

namespace SoundLab;

/// <summary>Audio as float channels, read from and written to .wav (16/24/32-bit PCM and 32-bit float).</summary>
public sealed class Audio
{
    public int Rate;
    public float[][] Ch;   // [channel][sample]
    public int Length => Ch.Length == 0 ? 0 : Ch[0].Length;
    public double Seconds => Length / (double)Rate;

    public Audio(int rate, int channels, int length)
    {
        Rate = rate;
        Ch = new float[channels][];
        for (int c = 0; c < channels; c++) Ch[c] = new float[length];
    }

    public static Audio Read(string path)
    {
        using var r = new BinaryReader(File.OpenRead(path));
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "RIFF") throw new InvalidDataException($"{path}: not a RIFF .wav");
        r.ReadInt32();
        if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "WAVE") throw new InvalidDataException($"{path}: not a WAVE file");
        int format = 0, channels = 0, rate = 0, bits = 0;
        while (r.BaseStream.Position + 8 <= r.BaseStream.Length)
        {
            string id = Encoding.ASCII.GetString(r.ReadBytes(4));
            int size = r.ReadInt32();
            long next = r.BaseStream.Position + size + (size & 1);
            if (id == "fmt ")
            {
                format = r.ReadInt16(); channels = r.ReadInt16(); rate = r.ReadInt32(); r.ReadInt32(); r.ReadInt16(); bits = r.ReadInt16();
                if (format == -2 && size >= 40) { r.ReadInt16(); r.ReadInt16(); r.ReadInt32(); format = r.ReadInt16(); }   // WAVE_FORMAT_EXTENSIBLE
            }
            else if (id == "data")
            {
                if (channels == 0) throw new InvalidDataException($"{path}: data before fmt");
                int bytes = bits / 8, frames = size / (bytes * channels);
                var a = new Audio(rate, channels, frames);
                byte[] raw = r.ReadBytes(frames * bytes * channels);
                int p = 0;
                for (int i = 0; i < frames; i++)
                    for (int c = 0; c < channels; c++, p += bytes)
                        a.Ch[c][i] = (format, bits) switch
                        {
                            (1, 16) => BitConverter.ToInt16(raw, p) / 32768f,
                            (1, 24) => ((raw[p] | raw[p + 1] << 8 | (sbyte)raw[p + 2] << 16)) / 8388608f,
                            (1, 32) => BitConverter.ToInt32(raw, p) / 2147483648f,
                            (1, 8) => (raw[p] - 128) / 128f,
                            (3, 32) => BitConverter.ToSingle(raw, p),
                            _ => throw new InvalidDataException($"{path}: unsupported wav format {format}/{bits}-bit"),
                        };
                return a;
            }
            r.BaseStream.Position = next;
        }
        throw new InvalidDataException($"{path}: no data chunk");
    }

    public void Write(string path, int bits = 16)
    {
        if (bits is not (16 or 24 or 32)) throw new ArgumentException("bits must be 16, 24 or 32 (32 = float)");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        int n = Ch.Length, bytes = bits / 8;
        using var w = new BinaryWriter(File.Create(path));
        int data = Length * n * bytes;
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
        w.Write(16); w.Write((short)(bits == 32 ? 3 : 1)); w.Write((short)n); w.Write(Rate); w.Write(Rate * n * bytes);
        w.Write((short)(n * bytes)); w.Write((short)bits);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data);
        for (int i = 0; i < Length; i++)
            for (int c = 0; c < n; c++)
            {
                float s = Ch[c][i];
                if (!float.IsFinite(s)) s = 0;
                if (bits == 32) { w.Write(s); continue; }
                s = Math.Clamp(s, -1f, 1f);
                if (bits == 16) w.Write((short)MathF.Round(s * 32767f));
                else { int v = (int)MathF.Round(s * 8388607f); w.Write((byte)v); w.Write((byte)(v >> 8)); w.Write((byte)(v >> 16)); }
            }
    }

    /// <summary>The same sound with this many channels (mono is copied to both sides; stereo to mono is averaged).</summary>
    public Audio WithChannels(int n)
    {
        if (n == Ch.Length) return this;
        var a = new Audio(Rate, n, Length);
        for (int i = 0; i < Length; i++)
        {
            float mono = 0; foreach (var c in Ch) mono += c[i]; mono /= Ch.Length;
            for (int c = 0; c < n; c++) a.Ch[c][i] = Ch.Length == 1 || n == 1 ? mono : Ch[Math.Min(c, Ch.Length - 1)][i];
        }
        return a;
    }

    /// <summary>The same sound at another sample rate: windowed-sinc (Hann, 32 zero crossings each side), low-passed
    /// below the lower rate's Nyquist so going down doesn't alias. The game wants 44100 Hz (Tests/SoundFileTests.cs).</summary>
    public Audio WithRate(int rate)
    {
        if (rate <= 0) throw new ArgumentException("rate must be positive");
        if (rate == Rate) return this;
        double ratio = (double)rate / Rate, cutoff = Math.Min(1.0, ratio), half = 32 / cutoff;
        var a = new Audio(rate, Ch.Length, (int)Math.Round(Length * ratio));
        for (int c = 0; c < Ch.Length; c++)
        {
            float[] src = Ch[c], dst = a.Ch[c];
            for (int i = 0; i < dst.Length; i++)
            {
                double t = i / ratio, sum = 0;
                int lo = Math.Max(0, (int)Math.Ceiling(t - half)), hi = Math.Min(src.Length - 1, (int)Math.Floor(t + half));
                for (int k = lo; k <= hi; k++)
                {
                    double d = k - t, x = d * cutoff;
                    double sinc = Math.Abs(x) < 1e-12 ? 1 : Math.Sin(Math.PI * x) / (Math.PI * x);
                    sum += src[k] * sinc * (0.5 + 0.5 * Math.Cos(Math.PI * d / half));
                }
                dst[i] = (float)(sum * cutoff);
            }
        }
        return a;
    }

    public float Peak() { float p = 0; foreach (var c in Ch) foreach (var s in c) p = MathF.Max(p, MathF.Abs(s)); return p; }

    public void Normalize(float peak)
    {
        float p = Peak();
        if (p <= 1e-9f) return;
        float g = peak / p;
        foreach (var c in Ch) for (int i = 0; i < c.Length; i++) c[i] *= g;
    }
}
