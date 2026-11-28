using System.Numerics;
using Raylib_cs;

namespace RelicEngine.Core;

public static class MathUtil
{
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;

    public static float SmoothStep(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>Frame-rate independent smoothing factor for Lerp.</summary>
    public static float Damp(float sharpness, float dt) => 1f - MathF.Exp(-sharpness * dt);

    /// <summary>Clamp that never throws when min > max (returns the midpoint instead).</summary>
    public static float ClampSafe(float v, float min, float max)
        => min > max ? (min + max) * 0.5f : Math.Clamp(v, min, max);

    public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDelta)
    {
        Vector3 diff = target - current;
        float dist = diff.Length();
        if (dist <= maxDelta || dist < 1e-6f) return target;
        return current + diff / dist * maxDelta;
    }

    public static float MoveTowardsF(float current, float target, float maxDelta)
        => MathF.Abs(target - current) <= maxDelta ? target : current + MathF.Sign(target - current) * maxDelta;

    public static float LerpAngle(float a, float b, float t)
    {
        float diff = b - a;
        while (diff > MathF.PI) diff -= MathF.Tau;
        while (diff < -MathF.PI) diff += MathF.Tau;
        return a + diff * t;
    }

    public static float Component(Vector3 v, int axis) => axis switch
    {
        0 => v.X,
        1 => v.Y,
        _ => v.Z,
    };

    public static Color Shade(Color c, float factor)
    {
        static byte S(byte v, float f) => (byte)Math.Clamp((int)(v * f), 0, 255);
        return new Color(S(c.R, factor), S(c.G, factor), S(c.B, factor), c.A);
    }

    public static Color LerpColor(Color a, Color b, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        static byte L(byte x, byte y, float f) => (byte)(x + (y - x) * f);
        return new Color(L(a.R, b.R, t), L(a.G, b.G, t), L(a.B, b.B, t), L(a.A, b.A, t));
    }

    public static Color ParseHexColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        hex = hex.Trim().TrimStart('#');
        if (hex.Length != 6 && hex.Length != 8) return fallback;
        try
        {
            byte r = Convert.ToByte(hex.Substring(0, 2), 16);
            byte g = Convert.ToByte(hex.Substring(2, 2), 16);
            byte b = Convert.ToByte(hex.Substring(4, 2), 16);
            byte a = hex.Length == 8 ? Convert.ToByte(hex.Substring(6, 2), 16) : (byte)255;
            return new Color(r, g, b, a);
        }
        catch (FormatException)
        {
            return fallback;
        }
    }
}
