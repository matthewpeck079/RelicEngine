using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Sunlight, shade and distance fog for a level's solid geometry (everything drawn between
/// Begin and End). Works on any shape without needing normals: each pixel works out which way
/// its surface faces from how its position changes across the screen, so surfaces get a slightly
/// faceted, hand-built look. Turned on per level with a "lighting" block.
/// Also lays the photo textures from Surfaces over boxes (see SetSurface).
/// </summary>
public sealed class WorldLighting
{
    const string VertexShader = @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec4 vertexColor;
uniform mat4 mvp;
out vec3 fragPos;
out vec2 fragTexCoord;
out vec4 fragColor;
void main()
{
    fragPos = vertexPosition;          // batched shapes are already in world space
    fragTexCoord = vertexTexCoord;
    fragColor = vertexColor;
    gl_Position = mvp * vec4(vertexPosition, 1.0);
}
";

    static string FragmentShader => @"#version 330
in vec3 fragPos;
in vec2 fragTexCoord;
in vec4 fragColor;
uniform sampler2D texture0;
uniform vec4 colDiffuse;
uniform vec3 sunDir;
uniform vec3 sunColor;
uniform vec3 ambientColor;
uniform vec3 cameraPos;
uniform vec3 fogColor;
uniform float fogStart;
uniform float fogEnd;
out vec4 finalColor;
" + Surfaces.Glsl + LightEngine.Glsl + @"
void main()
{
    vec4 base = texture(texture0, fragTexCoord) * colDiffuse * fragColor;

    // Surface direction from screen-space derivatives (no mesh normals needed).
    vec3 c = cross(dFdx(fragPos), dFdy(fragPos));
    vec3 n = dot(c, c) > 1e-12 ? normalize(c) : vec3(0.0, 1.0, 0.0);
    vec3 toCam = cameraPos - fragPos;
    if (dot(n, toCam) < 0.0) n = -n;
    if (base.a <= 0.0) { finalColor = vec4(0.0); return; }   // (a puff of smoke's empty corners: blended, they add nothing)
    vec3 detail;
    applySurface(fragPos, n, detail);        // ground / rock / stone texture and its bumps, if it has one
    base.rgb *= detail;

    // Sun (with shadows), sky and ground bounce, placed lights, highlights: see LightEngine.
    float gloss = surface == 3 ? 0.35 : surface == 2 ? 0.25 : surface == 4 ? 0.08 : surface == 1 ? 0.06 : 0.04;
    vec3 col = lightUp(base.rgb, fragPos, n, 0.0, gloss);

    float fog = clamp((length(toCam) - fogStart) / max(fogEnd - fogStart, 0.001), 0.0, 1.0);
    col = mix(col, fogColor, fog);
    col = applyMist(col, fragPos, cameraPos);
    finalColor = vec4(col, base.a);
}
";

    readonly Shader shader;
    readonly int cameraLoc, timeLoc;
    readonly SurfaceUniforms surfaces;
    bool unloaded;

    /// <summary>Beyond this, everything is fully fogged (used to skip drawing far things).</summary>
    public float FogEnd { get; }

    public WorldLighting(LightingData data, Color fogColor)
    {
        shader = ShaderCheck.Load("WorldLighting", VertexShader, FragmentShader);
        cameraLoc = GetShaderLocation(shader, "cameraPos");
        timeLoc = GetShaderLocation(shader, "worldTime");
        surfaces = new SurfaceUniforms(shader);
        LightEngine.Register(shader);
        FogEnd = data.FogEnd;

        Vector3 sunDir = LevelLoader.ToVector3(data.SunDirection);
        if (sunDir.LengthSquared() < 1e-6f) sunDir = GameSettings.SunDirection;

        Set("sunDir", Vector3.Normalize(sunDir));
        Set("sunColor", Rgb(MathUtil.ParseHexColor(data.SunColor, Color.White)) * data.SunStrength);
        Set("ambientColor", Rgb(MathUtil.ParseHexColor(data.AmbientColor, Color.Gray)));
        Set("fogColor", Rgb(fogColor));
        SetShaderValue(shader, GetShaderLocation(shader, "fogStart"), data.FogStart, ShaderUniformDataType.Float);
        SetShaderValue(shader, GetShaderLocation(shader, "fogEnd"), data.FogEnd, ShaderUniformDataType.Float);
        Surfaces.SetAtmosphere(shader, data);
    }

    void Set(string name, Vector3 value)
        => SetShaderValue(shader, GetShaderLocation(shader, name), value, ShaderUniformDataType.Vec3);

    static Vector3 Rgb(Color c) => new(c.R / 255f, c.G / 255f, c.B / 255f);

    public void Begin(Camera3D camera)
    {
        if (unloaded) return;
        SetShaderValue(shader, cameraLoc, camera.Position, ShaderUniformDataType.Vec3);
        SetShaderValue(shader, timeLoc, (float)(Clock.Now % 10000.0), ShaderUniformDataType.Float);
        surfaces.Set(Surface.None);
        BeginShaderMode(shader);
    }

    /// <summary>
    /// What the next shapes are made of (ground, rock, stone...). Shapes are drawn in batches,
    /// so whatever is already queued is drawn first with the old surface.
    /// </summary>
    public void SetSurface(Surface s)
    {
        if (unloaded || s == surfaces.Current) return;
        Rlgl.DrawRenderBatchActive();
        surfaces.Set(s);
    }

    public void End()
    {
        if (!unloaded) EndShaderMode();
    }

    public void Unload()
    {
        LightEngine.Unregister(shader);
        if (unloaded) return;
        unloaded = true;
        UnloadShader(shader);
    }
}

/// <summary>Skip drawing things that are behind the camera, off the sides of the picture or lost in the fog.</summary>
public static class Culling
{
    /// <summary>While the shadow map is drawn: everything over this square (center x/z, half size) is "in view".</summary>
    public static (Vector2 Center, float Half)? Box;

    /// <summary>sideMargin above 0: also skip what's wholly off the sides of the picture, testing the radius times this
    /// (more than 1 for things whose drawing can reach past their sphere; the behind and fog tests keep the radius as
    /// given). Callers opt in only where the radius is known to hold the whole drawing.</summary>
    public static bool InView(Camera3D camera, Vector3 center, float radius, float maxDistance, float sideMargin = 0f)
    {
        if (Box is { } box)
            return MathF.Abs(center.X - box.Center.X) < box.Half + radius && MathF.Abs(center.Z - box.Center.Y) < box.Half + radius;
        Vector3 toThing = center - camera.Position;
        float distance = toThing.Length();
        if (distance <= radius) return true;
        if (distance - radius > maxDistance) return false;

        Vector3 forward = camera.Target - camera.Position;
        float len = forward.Length();
        if (len < 1e-5f) return true;
        // Whole sphere behind the camera plane?
        forward /= len;
        float ahead = Vector3.Dot(toThing, forward);
        if (ahead <= -radius) return false;
        if (sideMargin <= 0f || camera.Projection != CameraProjection.Perspective || camera.FovY <= 0f) return true;

        // Whole sphere past a side of the picture? The same frustum BeginMode3D draws with (its aspect is the
        // framebuffer's), widened 5% so nothing at an edge is ever cut; leaves out only what can't be on screen.
        int fw = Rlgl.GetFramebufferWidth(), fh = Rlgl.GetFramebufferHeight();
        if (fw <= 0 || fh <= 0) return true;
        Vector3 right = Vector3.Cross(forward, camera.Up);
        if (right.LengthSquared() < 1e-8f) return true;
        right = Vector3.Normalize(right);
        Vector3 up = Vector3.Cross(right, forward);
        float tanV = MathF.Tan(camera.FovY * 0.5f * (MathF.PI / 180f)) * 1.05f, tanH = tanV * fw / fh;
        float x = MathF.Abs(Vector3.Dot(toThing, right)), y = MathF.Abs(Vector3.Dot(toThing, up));
        radius *= sideMargin;
        return x - ahead * tanH <= radius * MathF.Sqrt(1f + tanH * tanH)
            && y - ahead * tanV <= radius * MathF.Sqrt(1f + tanV * tanV);
    }
}
