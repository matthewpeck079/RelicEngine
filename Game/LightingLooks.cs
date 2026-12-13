namespace RelicEngine.Game;

/// <summary>
/// Per-area lighting, the system the Roblox game used per chapter (Story.Lighting, applied by StoryClient): named
/// looks a level picks with "look": "Desert". At load it replaces the level's sky, sun, fog, grade and water colours;
/// GameScene.SetLook swaps one mid-level (a new area or story beat). The level's own mist, moss, shadows and AO stay.
/// Ported presets: the place's own lighting at load (world/_scene.txt) and the Prologue's. The Roblox presets made
/// only for its recreated chapters were left out on purpose; add Relic's own looks here.
///
/// How the Roblox numbers were turned into Relic ones (see the notes beside each look):
///   sun direction  from ClockTime at latitude 0: up the east (+x) at 6, overhead at 12, down the west at 18, tipped 0.25
///                  south so it's never edge-on to the level's boxes (the moon, opposite, at night)
///   sun strength   Brightness / 2.6 * 0.8 (the place's 2.6 is Relic's default 0.8)
///   shade          OutdoorAmbient
///   fog / horizon  Atmosphere.Color; sky top halfway to Atmosphere.Decay; fog end 60 m / Density, start at 15% of that
///   grade          ColorCorrection Saturation/Contrast + 1; its TintColor multiplies sun, shade, fog and sky (Relic's
///                  grade has no tint); ExposureCompensation as 2^EV on Relic's exposure 1.1
///   bloom          Bloom.Intensity * 0.7; sun shafts SunRays.Intensity * 2 (Roblox's 0.28 is Relic's default 0.55)
/// Roblox's own sun colour comes from its sky model; these are the warm late-day colours the presets were tuned under.
/// </summary>
public static class LightingLooks
{
    public sealed record Look(string Horizon, string Top, string Sun, float Strength, string Shade, float[] SunDirection,
                              float FogStart, float FogEnd, float Exposure, float Saturation, float Contrast, float Bloom,
                              float SunShafts, string WaterDeep, string WaterShallow);

    public static readonly Dictionary<string, Look> All = new(StringComparer.OrdinalIgnoreCase)
    {
        // The place at load (_scene.txt): ClockTime 16.6, Brightness 2.6, Atmosphere 0.34 blue-grey haze, no bloom or rays.
        ["Place"] = new("#C4D0E0", "#9AA5B7", "#FFF2D8", 0.8f, "#84868E", new[] { -0.93f, 0.36f, 0.25f },
                        26f, 176f, 1.1f, 1f, 1f, 0f, 0f, "#0C545C", "#2E8A8E"),
        // The Prologue: morning, the sun low in the east (about 27 degrees up) through dust, so it falls in through Rook's
        // balcony and windows as he wakes and lights the street; warm, colour drained a little. (Was the Roblox game's
        // evening, ClockTime 17.3: sun (-0.98, 0.18, 0.25) in the west, behind the flats, so no sun ever reached them.)
        ["Desert"] = new("#D2A57A", "#8FA2B8", "#FFC27E", 0.95f, "#9C8065", new[] { 0.8f, 0.45f, 0.3f },
                         21f, 143f, 1.1f, 0.92f, 1.22f, 0.32f, 0.32f, "#0C545C", "#2E8A8E"),
    };

    /// <summary>Put the level's look (if it names one) over its sky, lighting and water. False if the name is unknown.</summary>
    public static bool Apply(LevelData level)
    {
        if (string.IsNullOrWhiteSpace(level.Look)) return true;
        if (!All.TryGetValue(level.Look, out var k)) return false;
        level.SkyColor = k.Horizon;
        level.SkyTopColor = k.Top;
        level.WaterDeepColor = k.WaterDeep;
        level.WaterShallowColor = k.WaterShallow;        var old = level.Lighting ?? new LightingData();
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
