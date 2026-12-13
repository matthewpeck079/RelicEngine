using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Animated ocean. A dense plane near the action gets real wave motion from a vertex
/// shader; a huge flat plane underneath fills the rest of the view out to the horizon.
/// The fragment shader adds sun glints, whitecaps on crests, sky reflection and distance haze.
/// Water is visual only: it has no collider (fall in and you respawn).
/// </summary>
public sealed class Water : Entity
{
    /// <summary>One sine wave of the ocean surface.</summary>
    readonly record struct Wave(float Amplitude, float Length, float Speed, float DirX, float DirZ);

    /// <summary>
    /// The big swells. This one table drives both the GPU (the shader code below is generated
    /// from it) and HeightAt() on the CPU, so boats and swimmers bob on the real waves.
    /// </summary>
    static readonly Wave[] Swells =
    {
        new(0.30f, 18f, 2.2f,  1.0f,  0.35f),
        new(0.15f,  9f, 1.6f, -0.45f, 1.0f),
        new(0.07f, 4.5f, 1.2f, 0.7f, -0.8f),
    };

    static string F(float v) => v.ToString("0.0#####", System.Globalization.CultureInfo.InvariantCulture);

    // Shared wave function: sum of directional sine waves. Returns height, writes the slope.
    static readonly string WaveCode = @"
uniform float time;
uniform float waveScale;

void addWave(vec2 xz, float amp, float len, float speed, vec2 dir, inout float h, inout vec2 grad)
{
    float k = 6.2831853 / len;
    float f = k * (dot(dir, xz) - speed * time);
    h += amp * sin(f);
    grad += amp * k * cos(f) * dir;
}

float bigWaves(vec2 xz, inout vec2 grad)
{
    float h = 0.0;
" + string.Concat(Swells.Select(w =>
        $"    addWave(xz, {F(w.Amplitude)} * waveScale, {F(w.Length)}, {F(w.Speed)}, normalize(vec2({F(w.DirX)}, {F(w.DirZ)})), h, grad);\n")) + @"    return h;
}
";

    static readonly string VertexShader = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec3 vertexNormal;

uniform mat4 mvp;
uniform mat4 matModel;
" + WaveCode + @"
out vec3 worldPos;
out float crest;

void main()
{
    vec3 world = (matModel * vec4(vertexPosition, 1.0)).xyz;
    vec2 grad = vec2(0.0);
    float h = bigWaves(world.xz, grad);
    worldPos = world + vec3(0.0, h, 0.0);
    crest = h;
    gl_Position = mvp * vec4(vertexPosition + vec3(0.0, h, 0.0), 1.0);
}
";

    static readonly string FragmentShader = @"#version 330
in vec3 worldPos;
in float crest;

uniform vec3 cameraPos;
uniform vec3 deepColor;
uniform vec3 shallowColor;
uniform vec3 horizonColor;
uniform vec3 sunDir;
uniform float fogStart;
uniform float fogEnd;
" + WaveCode + @"
out vec4 finalColor;

float foamHash(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * 0.1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
float foamNoise(vec2 p)
{
    vec2 i = floor(p), f = fract(p), u = f * f * (3.0 - 2.0 * f);
    return mix(mix(foamHash(i), foamHash(i + vec2(1, 0)), u.x), mix(foamHash(i + vec2(0, 1)), foamHash(i + vec2(1, 1)), u.x), u.y);
}

void main()
{
    // Per-pixel normal: the big waves plus small ripples the mesh is too coarse for.
    vec2 grad = vec2(0.0);
    float h = bigWaves(worldPos.xz, grad);
    addWave(worldPos.xz, 0.025 * waveScale, 2.3, 1.0, normalize(vec2(-0.9, -0.3)), h, grad);
    addWave(worldPos.xz, 0.012 * waveScale, 1.2, 0.8, normalize(vec2( 0.2,  1.0)), h, grad);
    vec3 n = normalize(vec3(-grad.x, 1.0, -grad.y));

    vec3 toCam = cameraPos - worldPos;
    float dist = length(toCam);
    vec3 viewDir = toCam / max(dist, 0.001);
    vec3 l = normalize(sunDir);

    // Schlick fresnel; the reflection is half sky, half the water's own surroundings, so a river under
    // trees doesn't turn milky (the old pow-4 fresnel mixed most of a low view to the pale sky).
    float fresnel = 0.02 + 0.98 * pow(1.0 - max(dot(n, viewDir), 0.0), 5.0);
    vec3 col = mix(deepColor, shallowColor, clamp(crest * 1.6 + 0.45, 0.0, 1.0));
    col *= 0.7 + 0.3 * max(dot(n, l), 0.0);
    vec3 reflection = mix(shallowColor, horizonColor, 0.5);
    col = mix(col, reflection, clamp(fresnel * 0.8, 0.0, 0.8));
    col *= 0.55;   // unlit, but the post pass brightens everything for lit surfaces: match their range

    vec3 halfV = normalize(l + viewDir);
    col += vec3(1.0, 0.97, 0.9) * pow(max(dot(n, halfV), 0.0), 600.0) * 0.9;   // small sharp glints, not soft white ovals

    float foam = smoothstep(0.30, 0.45, crest / max(waveScale, 0.001)) * smoothstep(0.2, 0.6, waveScale);   // whitecaps on real seas only, not a calm river
    // Broken up into streaks drifting with the wind: smooth crest ovals read as polka dots all over the sea.
    float breakup = foamNoise(worldPos.xz * vec2(0.55, 1.4) + vec2(time * 0.35, 0.0)) * 0.65 + foamNoise(worldPos.xz * 2.3 - time * 0.2) * 0.35;
    foam *= smoothstep(0.5, 0.78, breakup);
    col = mix(col, vec3(0.92, 0.95, 0.97), foam * 0.6);

    float fog = clamp((dist - fogStart) / (fogEnd - fogStart), 0.0, 1.0);
    col = mix(col, horizonColor, fog);

    finalColor = vec4(col, 1.0);
}
";

    float level;
    readonly float waveScale;      // GameSettings.WaveHeightScale x the level's own waveScale
    readonly Shader shader;
    readonly Material material;
    readonly Mesh nearMesh;
    readonly Mesh farMesh;
    readonly int timeLoc, cameraLoc, waveScaleLoc;
    float time;
    bool unloaded;

    public float Level => level;

    /// <summary>Raise or lower the sea (a sinking boat: the water climbs over its deck).</summary>
    public void SetLevel(float y) => level = y;

    /// <summary>The water's colours and fog (at load, and when the level's look changes).</summary>
    public void SetLook(Color deep, Color shallow, Color horizon, float? fogStart, float? fogEnd)
    {
        SetShaderValue(shader, GetShaderLocation(shader, "deepColor"), ToVector3(deep), ShaderUniformDataType.Vec3);
        SetShaderValue(shader, GetShaderLocation(shader, "shallowColor"), ToVector3(shallow), ShaderUniformDataType.Vec3);
        SetShaderValue(shader, GetShaderLocation(shader, "horizonColor"), ToVector3(horizon), ShaderUniformDataType.Vec3);
        // The level's own fog when it has one, so far water fades exactly like the land on it (islands don't float).
        SetShaderValue(shader, GetShaderLocation(shader, "fogStart"), fogStart ?? GameSettings.FogStart, ShaderUniformDataType.Float);
        SetShaderValue(shader, GetShaderLocation(shader, "fogEnd"), fogEnd ?? GameSettings.FogEnd, ShaderUniformDataType.Float);
    }

    public Water(float level, Color deep, Color shallow, Color horizon, float levelWaveScale = 1f, float? fogStart = null, float? fogEnd = null)
    {
        this.level = level;
        waveScale = GameSettings.WaveHeightScale * levelWaveScale;

        shader = ShaderCheck.Load("Water", VertexShader, FragmentShader);
        timeLoc = GetShaderLocation(shader, "time");
        cameraLoc = GetShaderLocation(shader, "cameraPos");
        waveScaleLoc = GetShaderLocation(shader, "waveScale");
        SetShaderValue(shader, GetShaderLocation(shader, "sunDir"), GameSettings.SunDirection, ShaderUniformDataType.Vec3);
        SetLook(deep, shallow, horizon, fogStart, fogEnd);

        nearMesh = GenMeshPlane(
            GameSettings.WaterNearSize, GameSettings.WaterNearSize,
            GameSettings.WaterNearResolution, GameSettings.WaterNearResolution);
        farMesh = GenMeshPlane(GameSettings.WaterFarSize, GameSettings.WaterFarSize, 4, 4);

        material = LoadMaterialDefault();
        material.Shader = shader;
    }

    /// <summary>Height of the water surface at a point right now (same math as the shader).</summary>
    public float HeightAt(float x, float z)
    {
        float h = 0f;
        foreach (var w in Swells)
        {
            float len = MathF.Sqrt(w.DirX * w.DirX + w.DirZ * w.DirZ);
            float k = MathF.Tau / w.Length;
            float f = k * ((w.DirX * x + w.DirZ * z) / len - w.Speed * time);
            h += w.Amplitude * waveScale * MathF.Sin(f);
        }
        return level + h;
    }

    static Vector3 ToVector3(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);

    public override void Update(float dt) => time += dt;

    public override void Draw3D(float alpha)
    {
        if (Scene == null || unloaded) return;

        SetShaderValue(shader, timeLoc, time, ShaderUniformDataType.Float);
        SetShaderValue(shader, cameraLoc, Scene.Camera.Position, ShaderUniformDataType.Vec3);

        // Far plane: flat, sits below the wave troughs so it only shows past the near plane.
        SetShaderValue(shader, waveScaleLoc, 0f, ShaderUniformDataType.Float);
        DrawMesh(farMesh, material, Raymath.MatrixTranslate(0f, level - MathF.Max(waveScale, 0.05f) * 0.6f, 0f));

        SetShaderValue(shader, waveScaleLoc, waveScale, ShaderUniformDataType.Float);
        DrawMesh(nearMesh, material, Raymath.MatrixTranslate(0f, level, 0f));
    }

    /// <summary>Free GPU memory (meshes, and the material which owns the shader).</summary>
    public void Unload()
    {
        if (unloaded) return;
        unloaded = true;
        UnloadMesh(nearMesh);
        UnloadMesh(farMesh);
        UnloadMaterial(material);
    }
}
