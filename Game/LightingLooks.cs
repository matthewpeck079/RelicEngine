namespace RelicEngine.Game;

/// <summary>
/// The Roblox game's per-chapter lighting (its Story.Lighting presets, and the place's own lighting at load from
/// world/_scene.txt) as Relic looks. A level names one with "look": "Jungle"; it replaces the level's sky, sun, fog,
/// grade and water colours (and, for the jungle, turns its ambience on) when the level loads (GameScene.SetLook swaps it mid-level). The level's own mist, moss,
/// shadows and AO stay.
///
/// How the Roblox numbers were turned into Relic ones (see the notes beside each look):
///   sun direction  from ClockTime at latitude 0: up the east (+x) at 6, overhead at 12, down the west at 18, tipped 0.25
///                  south so it's never edge-on to the level's boxes (the moon, opposite, at night)
///   sun strength   Brightness / 2.6 * 0.8 (the place's 2.6 is Relic's default 0.8)
///   shade          OutdoorAmbient
///   fog / horizon  Atmosphere.Color; sky top halfway to Atmosphere.Decay; fog end 60 m / Density, start at 15% of that
///   grade          ColorCorrection Saturation/Contrast + 1 (contrast + 0.04 more: the HUD's own grade always had it); its TintColor multiplies sun, shade, fog and sky (Relic's
///                  grade has no tint); ExposureCompensation as 2^EV on Relic's exposure 1.1
///   bloom          Bloom.Intensity * 0.7; sun shafts SunRays.Intensity * 2 (Roblox's 0.28 is Relic's default 0.55)
/// Roblox's own sun colour comes from its sky model; these are the warm late-day colours the presets were tuned under.
/// </summary>
public static class LightingLooks
{
    public sealed record Look(string Horizon, string Top, string Sun, float Strength, string Shade, float[] SunDirection,
                              float FogStart, float FogEnd, float Exposure, float Saturation, float Contrast, float Bloom,
                              float SunShafts, string WaterDeep, string WaterShallow, string? Ambience = null);

    public static readonly Dictionary<string, Look> All = new(StringComparer.OrdinalIgnoreCase)
    {
        // The place at load (_scene.txt): ClockTime 16.6, Brightness 2.6, Atmosphere 0.34 blue-grey haze, no bloom or rays.
        ["Place"] = new("#C4D0E0", "#9AA5B7", "#FFF2D8", 0.8f, "#84868E", new[] { -0.93f, 0.36f, 0.25f },
                        26f, 176f, 1.1f, 1f, 1.04f, 0f, 0f, "#0C545C", "#2E8A8E"),
        // Chapters 2-7: late-afternoon sun through the canopy, cool green shade, warm haze (ClockTime 16.2, tint 255/247/228).
        ["Jungle"] = new("#D6C9A8", "#9F9D7D", "#FFDFA5", 0.68f, "#707661", new[] { -0.89f, 0.45f, 0.25f },
                         21f, 143f, 1.1f, 1.22f, 1.18f, 0.39f, 0.56f, "#0C545C", "#2E8A8E", Ambience: "jungle"),
        // The prologue: low gold sun through smoke and dust, colour drained a little (ClockTime 17.3, tint 255/222/184).
        ["Desert"] = new("#CC9661", "#B17647", "#FFA958", 0.89f, "#A0734B", new[] { -0.98f, 0.18f, 0.25f },
                         21f, 143f, 1.1f, 0.92f, 1.26f, 0.32f, 0.32f, "#0C545C", "#2E8A8E"),
        // Chapter 1: the Pacific after midnight, moonlight and cold blue haze (ClockTime 0.4, EV -0.15, tint 214/226/248).
        ["OceanNight"] = new("#25354E", "#1A263A", "#85A0DA", 0.37f, "#283348", new[] { -0.1f, 0.99f, 0.25f },
                             20f, 133f, 0.99f, 0.94f, 1.16f, 0.25f, 0.12f, "#0A1E2A", "#1E3A4E"),
    };

    /// <summary>Put the level's look (if it names one) over its sky, lighting and water. False if the name is unknown.</summary>
    public static bool Apply(LevelData level)
    {
        if (string.IsNullOrWhiteSpace(level.Look)) return true;
        if (!All.TryGetValue(level.Look, out var k)) return false;
        level.SkyColor = k.Horizon;
        level.SkyTopColor = k.Top;
        level.WaterDeepColor = k.WaterDeep;
        level.WaterShallowColor = k.WaterShallow;
        level.Ambience ??= k.Ambience;   // the jungle's life in the air comes with its light (Roblox: JungleAtmosphere, jungle chapters only)
        var old = level.Lighting ?? new LightingData();
        level.Lighting = new LightingData
        {
            SunDirection = (float[])k.SunDirection.Clone(), SunColor = k.Sun, SunStrength = k.Strength, AmbientColor = k.Shade,
            FogStart = k.FogStart, FogEnd = k.FogEnd,
            GroundCalm = old.GroundCalm, Moss = old.Moss, Mist = old.Mist, MistHeight = old.MistHeight, MistFloor = old.MistFloor,
            MistColor = old.MistColor, Shadows = old.Shadows, BounceColor = old.BounceColor, Specular = old.Specular,
            AmbientOcclusion = old.AmbientOcclusion,
            Exposure = k.Exposure, Saturation = k.Saturation, Contrast = k.Contrast, Bloom = k.Bloom, SunShafts = k.SunShafts,
        };
        return true;
    }
}
