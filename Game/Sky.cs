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

float hash(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
float vnoise(vec2 p)
{
    vec2 i = floor(p), f = fract(p), u = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
}
float fbm(vec2 p) { float v = 0.0, a = 0.5; for (int k = 0; k < 4; k++) { v += a * vnoise(p); p = p * 2.03 + 17.1; a *= 0.5; } return v; }

void main()
{
    vec2 ndc = gl_FragCoord.xy / res * 2.0 - 1.0;
    vec3 d = normalize(fwd + ndc.x * tanHalf * (res.x / res.y) * right + ndc.y * tanHalf * up);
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
    finalColor = vec4(col, 1.0);
}";

    readonly Shader shader;
    readonly int resLoc, fwdLoc, rightLoc, upLoc, tanLoc, timeLoc;

    public Sky(Color horizon, Color zenith, Vector3 sunDir, Color sunColor, float clouds)
    {
        shader = LoadShaderFromMemory(null, Fs);
        resLoc = GetShaderLocation(shader, "res");
        fwdLoc = GetShaderLocation(shader, "fwd");
        rightLoc = GetShaderLocation(shader, "right");
        upLoc = GetShaderLocation(shader, "up");
        tanLoc = GetShaderLocation(shader, "tanHalf");
        timeLoc = GetShaderLocation(shader, "time");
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
        BeginShaderMode(shader);
        DrawRectangle(0, 0, w, h, Color.White);
        EndShaderMode();
    }

    public void Unload() => UnloadShader(shader);
}
