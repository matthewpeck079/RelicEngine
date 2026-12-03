using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// The fight HUD, ported from the Roblox game's: almost nothing on screen.
///   * No health bar. Getting hurt drains the colour out of the picture (the post-process grade) and closes a dark red
///     in from the screen edges; a round landing on you blinks the screen pale. Out of fire, the colour bleeds back.
///   * Bottom right, only while the gun is up or just used: the gun's name for a moment, grenades as pips, a drawn
///     pistol, the rounds in the magazine large (pulsing as they change, red at 4 or fewer) and the reserve beside them.
/// One per GameScene; GameScene feeds it the player's health each frame.
/// </summary>
public sealed class CombatHud
{
    /// <summary>Grenades carried (0-4), or -1 for a game without grenades (no pips at all). Set by whatever throws them.</summary>
    public static int Grenades = -1;

    static readonly Color Edge = new((byte)96, (byte)18, (byte)14, (byte)255);
    static readonly Color Flash = new((byte)255, (byte)232, (byte)224, (byte)255);
    static readonly Color LowAmmo = new((byte)232, (byte)108, (byte)92, (byte)255);

    float? lastHealth;
    int lastMagazine = int.MinValue;
    string lastWeapon = "";
    float nameAge = 99f, pulse;
    readonly LightingData graded = new();

    /// <summary>0 = unhurt, 1 = a quarter of health left or less; eased toward the health (for the self-test and scenarios).</summary>
    public float Hurt { get; private set; }
    /// <summary>The pale blink after a hit (0-1).</summary>
    public float HitFlash { get; private set; }

    public void Update(float dt, float health, float maxHealth)
    {
        if (lastHealth is float before && health < before) HitFlash = MathF.Min(1f, HitFlash + (before - health) / 18f);
        lastHealth = health;
        float target = Math.Clamp((1f - health / MathF.Max(1f, maxHealth)) / 0.75f, 0f, 1f);
        Hurt += (target - Hurt) * MathF.Min(1f, dt * 3.5f);
        HitFlash = MathF.Max(0f, HitFlash - dt * 2.4f);
        nameAge += dt;
        pulse = MathF.Max(0f, pulse - dt * 6f);
    }

    /// <summary>The level's grade with the hurt on top: the colour drains, contrast rises, the picture dims a little.</summary>
    public LightingData Grade(LightingData look)
    {
        if (Hurt < 0.001f) return look;
        graded.CopyAtmosphereFrom(look);
        graded.Saturation = look.Saturation * (1f - 0.92f * Hurt);
        graded.Contrast = look.Contrast + 0.12f * Hurt;
        graded.Exposure = look.Exposure * (1f - 0.05f * Hurt);
        return graded;
    }

    /// <summary>Dark red closing in from the edges, pulsing when badly hurt, and the hit blink.</summary>
    public void DrawDamage(int w, int h)
    {
        float beat = Hurt > 0.55f ? 1f + 0.12f * MathF.Sin((float)Clock.Now * 5.5f) : 1f;
        // Roblox kept a 0.14 trace of it at full health as its vignette; Relic's film look is the vignette here, so the red
        // only comes with hurt (to the same 0.66 at worst).
        if (Hurt < 0.001f && HitFlash < 0.001f) return;
        float a = Math.Clamp(0.66f * Hurt * beat, 0f, 1f);
        var solid = HudStyle.Fade(Edge, a);
        var clear = HudStyle.Fade(Edge, 0f);
        DrawRectangleGradientV(0, 0, w, (int)(h * 0.26f), solid, clear);
        DrawRectangleGradientV(0, h - (int)(h * 0.30f), w, (int)(h * 0.30f), clear, solid);
        DrawRectangleGradientH(0, 0, (int)(w * 0.20f), h, solid, clear);
        DrawRectangleGradientH(w - (int)(w * 0.20f), 0, (int)(w * 0.20f), h, clear, solid);
        if (HitFlash > 0.001f) DrawRectangle(0, 0, w, h, HudStyle.Fade(Flash, HitFlash * 0.3f));
    }

    /// <summary>The ammo plate, bottom right (alpha: how shown it is, GameScene's linger fade).</summary>
    public void DrawAmmo(int w, int h, PlayerShooting shooting, float alpha)
    {
        string weapon = shooting.CurrentWeapon.Name;
        if (weapon != lastWeapon) { lastWeapon = weapon; nameAge = 0f; }
        if (shooting.Magazine != lastMagazine) { if (lastMagazine != int.MinValue) pulse = 1f; lastMagazine = shooting.Magazine; }
        if (alpha <= 0.01f) return;

        // The Roblox plate: 272 x 132, 38 in from the right and 30 up from the bottom (1080p units).
        float right = w - HudStyle.Px(38), bottom = h - HudStyle.Px(30), top = bottom - HudStyle.Px(132);
        float S(float v) => HudStyle.Px(v);

        // The gun's name for a couple of seconds after it changes, then it fades.
        float nameA = alpha * Math.Clamp(1f - (nameAge - 2.2f) * 1.6f, 0f, 1f);
        string name = weapon.ToUpperInvariant();
        HudStyle.Text(name, right - HudStyle.Measure(name, 17), top + S(10) - S(17) * 0.6f, 17, HudStyle.Fade(HudStyle.Dim, nameA));

        // Grenades: four pips, filled for each one carried, and the count beside them.
        if (Grenades >= 0)
        {
            for (int i = 0; i < 4; i++)
            {
                var pip = new Rectangle(right - S(i * 22) - S(10), top + S(24), S(10), S(16));
                bool on = i < Grenades;
                if (on) DrawRectangleRounded(pip, 0.6f, 4, HudStyle.Fade(HudStyle.Ink, 0.95f * alpha));
                DrawRectangleRoundedLinesEx(pip, 0.6f, 4, 1f, HudStyle.Fade(HudStyle.Ink, (on ? 0.9f : 0.45f) * alpha));
            }
            if (Grenades > 0)
            {
                string g = Grenades.ToString();
                HudStyle.Text(g, right - S(92) - HudStyle.Measure(g, 14, bold: true), top + S(33) - S(14) * 0.6f, 14, HudStyle.Fade(HudStyle.Dim, 0.75f * alpha), bold: true);
            }
        }

        // The sidearm drawn from plain bars (slide, frame, grip, muzzle, trigger guard), bottom left of the plate.
        float ix = right - S(272), iy = bottom - S(46);
        var ink = HudStyle.Fade(HudStyle.Ink, 0.85f * alpha);
        void Bar(float x, float y, float bw, float bh, float rot, Color c)
            => DrawRectanglePro(new Rectangle(ix + S(x + bw / 2), iy + S(y + bh / 2), S(bw), S(bh)), new Vector2(S(bw) / 2, S(bh) / 2), rot, c);
        Bar(2, 14, 66, 9, 0, ink);
        Bar(8, 23, 54, 7, 0, ink);
        Bar(10, 28, 15, 22, 14, ink);
        Bar(62, 12, 9, 3, 0, ink);
        Bar(24, 31, 18, 2, 0, HudStyle.Fade(HudStyle.Ink, 0.45f * alpha));

        // The rounds, large (a little larger for a moment as they change), and the reserve under them.
        float size = 56f + 6f * pulse;
        string mag = shooting.Magazine.ToString();
        var magColor = shooting.Magazine <= 4 ? LowAmmo : HudStyle.Ink;
        HudStyle.Text(mag, right - S(2) - HudStyle.Measure(mag, size, bold: true), bottom - S(51) - S(size) * 0.62f, size, HudStyle.Fade(magColor, alpha), bold: true);
        string reserve = "/  " + shooting.Reserve;
        HudStyle.Text(reserve, right - HudStyle.Measure(reserve, 19), bottom - S(11) - S(19) * 0.62f, 19, HudStyle.Fade(HudStyle.Dim, alpha));

        if (shooting.Magazine == 0 && !shooting.IsReloading)
        {
            // Relic's own nudge: what to do about an empty gun, over the plate.
            string hint = shooting.Reserve > 0 ? "Reload" : "Out of ammo";
            float x = right - HudStyle.Measure(hint, 18, bold: true) - (shooting.Reserve > 0 ? S(40) : 0);
            if (shooting.Reserve > 0) HudStyle.KeyCap("R", right - S(30), top - S(18), 15, alpha);
            HudStyle.Text(hint, x, top - S(30), 18, HudStyle.Fade(HudStyle.Danger, alpha), bold: true);
        }
    }
}
