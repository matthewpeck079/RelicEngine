using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// The sky behind everything: colour by how high you look (not by screen position, so looking up and down is right),
/// a sun disc and glow where the level's sun is, and drifting clouds on a high layer, lit from the sun's side.
/// One full-screen shader pass in DrawBackground. Clouds move on Clock time, so pictures and replays match.
/// </summary>
public sealed class Sky
{
    const string Fs = @"#version 330
out vec4 finalColor;
uniform vec2 res;
uniform vec3 fwd, right, up;
uniform float tanHalf;
uniform vec3 horizon, zenith, sunDir, sunCol;
uniform float time, clouds;
uniform float skyline;  // the far city as flat silhouettes on the horizon, two layers paled by distance (0: none)
uniform float detail;   // 0: the plain sky below; 0-1: the fuller one (DevTools.Sky, GameSettings.SkyDetail)

float hash(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
float vnoise(vec2 p)
{
    vec2 i = floor(p), f = fract(p), u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
}
float fbm(vec2 p) { float v = 0.0, a = 0.5; for (int k = 0; k < 4; k++) { v += a * vnoise(p); p = p * 2.03 + 17.1; a *= 0.5; } return v; }

// The fuller sky. Dust haze: lighter and warmer toward the sun, duller away from it, a bright band low down. The sun is
// a hot white-gold core, darker and redder at its rim (limb darkening), in a tight halo that bloom spreads. Two cloud
// layers: high thin streaks, and puffier clouds shaded by whether they thicken toward the sun (lit edge, grey middle).
vec3 fullSky(vec3 d)
{
    float h = d.y;
    vec3 s = normalize(sunDir);
    float sd = dot(d, s), m = max(sd, 0.0);
    float toward = sd * 0.5 + 0.5;
    vec3 sunTint = mix(sunCol, vec3(1.0, 0.95, 0.86), 0.4);
    vec3 hor = horizon * mix(0.84, 1.1, toward);
    vec3 top = zenith * mix(0.8, 1.0, toward);
    vec3 col = mix(hor, top, pow(clamp(h, 0.0, 1.0), 0.45));
    if (h < 0.0) col = hor * (1.0 - 0.2 * clamp(-h * 3.0, 0.0, 1.0));
    col = mix(col, hor * 1.08 + sunTint * 0.05, exp(-abs(h) * 16.0) * 0.5);
    col += sunTint * (pow(m, 5.0) * 0.16 + pow(m, 60.0) * 0.3 + pow(m, 1200.0) * 1.1);

    float cover = 0.0;
    if (h > 0.003 && clouds > 0.0)
    {
        vec2 b = d.xz / (h + 0.06);
        float fadeIn = smoothstep(0.0, 0.2, h);
        // High streaks, drawn out along one way.
        vec2 q = mat2(0.87, 0.5, -0.5, 0.87) * b;
        float wisp = smoothstep(0.55, 0.85, fbm(vec2(q.x * 0.22, q.y * 1.5) + vec2(time * 0.004, 0.0))) * 0.3 * fadeIn * clouds;
        col = mix(col, mix(col, vec3(1.0, 0.97, 0.92), 0.6) + sunTint * pow(m, 4.0) * 0.25, wisp);
        // The puffier layer, lit from the sun's side.
        vec2 p = b * 0.55 + vec2(time * 0.006, time * 0.002);
        float c = fbm(p);
        cover = smoothstep(0.62 - 0.15 * clouds, 0.9, c) * fadeIn;
        float toSun = fbm(p + normalize(s.xz + 1e-4) * 0.12);
        float lit = clamp((c - toSun) * 5.0 + 0.55, 0.15, 1.0) * clamp(1.3 - cover * 0.6, 0.0, 1.0);
        vec3 shade = mix(horizon, zenith, 0.5) * 0.78;
        vec3 bright = vec3(1.0, 0.96, 0.9) * 1.1 + sunTint * 0.2;
        vec3 cloud = mix(shade, bright, lit) + sunTint * pow(m, 7.0) * (1.0 - cover) * 0.9;   // silver edges near the sun
        col = mix(col, cloud, cover * 0.9);
    }
    // The disc: 0.6 degrees across (a little over the real sun), soft-edged, hidden by thick cloud.
    float ang = sqrt(max(2.0 * (1.0 - sd), 0.0));
    const float r = 0.0105;
    float disc = (1.0 - smoothstep(r * 0.8, r, ang)) * (h > 0.0 ? 1.0 : 0.0);
    float limb = sqrt(max(1.0 - (ang / r) * (ang / r), 0.0));
    vec3 core = mix(sunCol * vec3(1.0, 0.8, 0.6), vec3(1.0, 0.97, 0.9), limb) * mix(3.0, 6.0, limb);
    col = mix(col, core, disc * (1.0 - cover * 0.9) * smoothstep(0.0, 0.03, h));
    return mix(col, hor, exp(-max(h, 0.0) * 14.0) * 0.35);              // haze right down at the horizon
}

// The far city: two rows of block silhouettes round the horizon (an impostor, no geometry): blocks of hashed widths and
// heights by the angle round, the far row paler, both sunk into the horizon haze. Nothing to draw when off.
float skyHash(float n) { return fract(sin(n * 127.1) * 43758.5453); }
vec3 addSkyline(vec3 col, vec3 d)
{
    if (skyline <= 0.0 || d.y > 0.09 || d.y < -0.02) return col;
    float a = atan(d.z, d.x) / 6.2831853 + 0.5;
    for (int row = 0; row < 2; row++)
    {
        float n = row == 0 ? 90.0 : 160.0;                       // blocks round the circle
        float cell = floor(a * n + float(row) * 0.37);
        float f = fract(a * n + float(row) * 0.37);
        float r = skyHash(cell + float(row) * 31.0);
        float top = (row == 0 ? 0.012 : 0.006) + r * r * (row == 0 ? 0.05 : 0.026);
        if (r < 0.18) top *= 0.35;                                // gaps: low sheds between blocks
        if (r > 0.9 && abs(f - 0.5) < 0.12) top += 0.012;         // a mast or a water tank on top
        if (d.y < top)
        {
            vec3 shade = horizon * (row == 0 ? 0.62 : 0.8);
            col = mix(col, shade, skyline * (row == 0 ? 0.85 : 0.6));
        }
    }
    return col;
}

void main()
{
    vec2 ndc = gl_FragCoord.xy / res * 2.0 - 1.0;
    vec3 d = normalize(fwd + ndc.x * tanHalf * (res.x / res.y) * right + ndc.y * tanHalf * up);
    if (detail >= 0.999) { finalColor = vec4(addSkyline(fullSky(d), d), 1.0); return; }
    float h = d.y;
    vec3 col = mix(horizon, zenith, pow(clamp(h, 0.0, 1.0), 0.55));
    if (h < 0.0) col = horizon * (1.0 - 0.15 * clamp(-h * 3.0, 0.0, 1.0));

    vec3 s = normalize(sunDir);
    float sd = max(dot(d, s), 0.0);
    col += sunCol * (pow(sd, 8.0) * 0.12 + pow(sd, 90.0) * 0.35);           // the glow round the sun

    if (h > 0.004 && clouds > 0.0)
    {
        vec2 p = d.xz / (h + 0.08) * 0.55 + vec2(time * 0.006, time * 0.002);
        float c = fbm(p);
        float cover = smoothstep(0.62 - 0.15 * clouds, 0.92, c) * smoothstep(0.0, 0.18, h);
        float lit = clamp(1.25 - cover * 0.75, 0.0, 1.0);                     // thin edges bright, thick middles shaded (one noise pass: the sky is full-screen)
        vec3 cloud = mix(vec3(0.74, 0.77, 0.82), vec3(1.0, 0.99, 0.96), lit);
        cloud += sunCol * pow(sd, 6.0) * 0.35 * (1.0 - cover);              // silver edges near the sun
        col = mix(col, cloud, cover * 0.85);
    }
    col += sunCol * smoothstep(0.9993, 0.9997, sd) * 1.5 * (h > 0.0 ? 1.0 : 0.0);   // the disc itself
    col = mix(col, horizon, exp(-max(h, 0.0) * 12.0) * 0.45);             // haze down at the horizon
    if (detail > 0.0) col = mix(col, fullSky(d), detail);
    finalColor = vec4(addSkyline(col, d), 1.0);
}";

    readonly Shader shader;
    readonly int resLoc, fwdLoc, rightLoc, upLoc, tanLoc, timeLoc, detailLoc, skylineLoc;

    public Sky(Color horizon, Color zenith, Vector3 sunDir, Color sunColor, float clouds)
    {
        shader = ShaderCheck.Load("Sky", null, Fs);
        resLoc = GetShaderLocation(shader, "res");
        fwdLoc = GetShaderLocation(shader, "fwd");
        rightLoc = GetShaderLocation(shader, "right");
        upLoc = GetShaderLocation(shader, "up");
        tanLoc = GetShaderLocation(shader, "tanHalf");
        timeLoc = GetShaderLocation(shader, "time");
        detailLoc = GetShaderLocation(shader, "detail");
        skylineLoc = GetShaderLocation(shader, "skyline");
        SetShaderValue(shader, GetShaderLocation(shader, "horizon"), Rgb(horizon), ShaderUniformDataType.Vec3);
        SetShaderValue(shader, GetShaderLocation(shader, "zenith"), Rgb(zenith), ShaderUniformDataType.Vec3);
        SetShaderValue(shader, GetShaderLocation(shader, "sunDir"), Vector3.Normalize(sunDir), ShaderUniformDataType.Vec3);
        SetShaderValue(shader, GetShaderLocation(shader, "sunCol"), Rgb(sunColor), ShaderUniformDataType.Vec3);
        SetShaderValue(shader, GetShaderLocation(shader, "clouds"), clouds, ShaderUniformDataType.Float);
    }

    static Vector3 Rgb(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);

    /// <summary>Fill the target (w x h pixels) with sky as seen from this camera.</summary>
    public void Draw(Camera3D cam, int w, int h)
    {
        Vector3 fwd = Vector3.Normalize(cam.Target - cam.Position);
        Vector3 right = Vector3.Normalize(Vector3.Cross(fwd, cam.Up));
        Vector3 up = Vector3.Cross(right, fwd);
        SetShaderValue(shader, resLoc, new Vector2(w, h), ShaderUniformDataType.Vec2);
        SetShaderValue(shader, fwdLoc, fwd, ShaderUniformDataType.Vec3);
        SetShaderValue(shader, rightLoc, right, ShaderUniformDataType.Vec3);
        SetShaderValue(shader, upLoc, up, ShaderUniformDataType.Vec3);
        SetShaderValue(shader, tanLoc, MathF.Tan(cam.FovY * MathF.PI / 360f), ShaderUniformDataType.Float);
        SetShaderValue(shader, timeLoc, (float)(Clock.Now % 100000.0), ShaderUniformDataType.Float);
        // Background runs keep the plain sky unless asked (PostInTests), so baselines don't all move.
        float detail = DevTools.Sky && GameSettings.PostProcessing && (!Input.Headless || GameSettings.PostInTests) ? Math.Clamp(GameSettings.SkyDetail, 0f, 1f) : 0f;
        SetShaderValue(shader, detailLoc, detail, ShaderUniformDataType.Float);
        // The far city on the horizon: looks only, and only where the pictures may change (as the fuller sky).
        float skyline = DevTools.Skyline && GameSettings.PostProcessing && (!Input.Headless || GameSettings.PostInTests) ? Math.Clamp(GameSettings.Skyline, 0f, 1f) : 0f;
        SetShaderValue(shader, skylineLoc, skyline, ShaderUniformDataType.Float);
        BeginShaderMode(shader);
        DrawRectangle(0, 0, w, h, Color.White);
        EndShaderMode();
    }

    public void Unload() => UnloadShader(shader);
}
