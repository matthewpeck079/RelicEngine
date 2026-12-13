using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Broken pieces that look broken: a pool of generated variants (Art/build_rubble.py: jagged concrete chunks, plaster
/// flakes, chipped bricks, wood splinters, bent rebar, dust heaps), each drawn tinted by the colour of what it broke off,
/// with the city's bump maps and wear (their vertex alpha carries the material). Crumbling's flying bits and falling
/// blocks use it, and so does any level box whose model is a rubble_* name (the blasts' heaps and rebar), fitted to the
/// box. Collision never changes: boxes stay boxes in the physics world.
/// </summary>
public static class RubblePool
{
    public enum Kind : byte { Chunk, Flake, Brick, Splinter, Rebar, Heap }

    public static readonly string[] Models = { "rubble_chunk", "rubble_flake", "rubble_brick", "rubble_splinter", "rubble_rebar", "rubble_heap" };

    /// <summary>How high a bit of this kind sits off the ground lying down, per meter of its longest side.</summary>
    public static float RestHeight(Kind k) => k switch
    {
        Kind.Chunk => 0.3f, Kind.Flake => 0.06f, Kind.Brick => 0.15f, Kind.Splinter => 0.07f, Kind.Rebar => 0.02f, _ => 0.2f,
    };

    public static readonly Color BrickColor = new((byte)150, (byte)88, (byte)64, (byte)255);
    public static readonly Color WoodColor = new((byte)120, (byte)92, (byte)64, (byte)255);
    public static readonly Color RustColor = new((byte)106, (byte)60, (byte)36, (byte)255);

    public static Kind? Parse(string model)
    {
        for (int i = 0; i < Models.Length; i++) if (model == Models[i]) return (Kind)i;
        return null;
    }

    /// <summary>The camera this frame (GameScene): pieces out of view, or small and far, aren't drawn. Null: all drawn.</summary>
    public static Camera3D? View;

    /// <summary>Worth drawing: in front of the camera, and nearer than 120 times its size (a 10 cm bit: 12 m).</summary>
    static bool Seen(Vector3 at, float radius)
    {
        if (View is not Camera3D cam || Culling.Box != null) return true;
        return Culling.InView(cam, at, radius, MathF.Min(80f, radius * 120f + 4f));
    }

    /// <summary>A loose piece: `size` its longest side, turned by `rotation` (raylib order), its middle at `at`.</summary>
    public static bool Draw(Kind kind, int variant, Vector3 at, float size, Matrix4x4 rotation, Color tint)
    {
        if (!Seen(at, size)) return true;
        var world = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixScale(size, size, size), rotation),
                                           Raymath.MatrixTranslate(at.X, at.Y, at.Z));
        return Put((int)kind, variant, world, tint);
    }

    /// <summary>A piece filling a box (a heap, a block that broke off), turned by quarter turns. Rebar keeps its bend:
    /// it is scaled evenly to the box's longest side and laid along it.</summary>
    public static bool DrawFitted(Kind kind, int variant, Aabb box, int turn, Color tint)
    {
        if (!Seen(box.Center, box.Size.Length() * 0.5f)) return true;
        string name = Models[(int)kind];
        Vector3 own = ModelLibrary.PartSize(name, variant);
        Vector3 want = box.Size;
        Matrix4x4 m;
        if (kind == Kind.Rebar)
        {
            // built along x: turn it to the box's longest axis
            float len = MathF.Max(want.X, MathF.Max(want.Y, want.Z));
            float s = len / MathF.Max(own.X, 1e-4f);
            Matrix4x4 r = want.Y >= len ? Raymath.MatrixRotateZ(MathF.PI / 2) : want.Z >= len ? Raymath.MatrixRotateY(MathF.PI / 2) : Matrix4x4.Identity;
            m = Raymath.MatrixMultiply(Raymath.MatrixMultiply(Raymath.MatrixScale(s, s, s), Raymath.MatrixRotateX(turn * MathF.PI / 2)), r);
        }
        else
        {
            bool sideways = (turn & 1) == 1;
            var scale = new Vector3((sideways ? want.Z : want.X) / MathF.Max(own.X, 1e-4f), want.Y / MathF.Max(own.Y, 1e-4f),
                                    (sideways ? want.X : want.Z) / MathF.Max(own.Z, 1e-4f));
            m = Raymath.MatrixMultiply(Raymath.MatrixScale(scale.X, scale.Y, scale.Z), Raymath.MatrixRotateY(turn * MathF.PI / 2));
        }
        Vector3 c = box.Center;
        return Put((int)kind, variant, Raymath.MatrixMultiply(m, Raymath.MatrixTranslate(c.X, c.Y, c.Z)), tint);
    }

    // ---------------------------------------------------------------- drawn in batches
    // Hundreds of pieces lie about after a blast: one DrawMesh each cost 2.4 ms a frame. Each variant's copies are
    // gathered and drawn in one instanced call instead, with its own vertex shader (ModelShading's fragment shader, so
    // the light, fog, bumps and wear are the same). Each copy's tint rides in its matrix's bottom row (unused by an
    // affine transform; the shader reads it and puts 0 0 0 back).

    static readonly List<Matrix4x4>[][] queue = Models.Select(_ => new List<Matrix4x4>[0]).ToArray();
    static Matrix4x4[] buffer = new Matrix4x4[64];
    static Shader? shader;
    static bool instancingOk;

    static string VertexShader => @"#version 330
in vec3 vertexPosition;
in vec2 vertexTexCoord;
in vec3 vertexNormal;
in vec4 vertexColor;
in mat4 instanceTransform;
uniform mat4 mvp;
out vec3 fragPos;
out vec2 fragTexCoord;
out vec4 fragColor;
out vec3 fragNormal;
out float fragShade;
void main()
{
    mat4 m = instanceTransform;
    vec3 tint = vec3(m[0][3], m[1][3], m[2][3]);
    m[0][3] = 0.0; m[1][3] = 0.0; m[2][3] = 0.0;
    fragPos = vec3(m * vec4(vertexPosition, 1.0));
    fragTexCoord = vertexTexCoord;
    fragColor = vec4(vertexColor.rgb * pow(tint, vec3(2.2)), vertexColor.a);   // (the fragment shader takes vertex colours as linear)
    fragNormal = normalize(transpose(inverse(mat3(m))) * vertexNormal);   // (squashed to a box: normals stay true)
    fragShade = 1.0;
    gl_Position = mvp * vec4(fragPos, 1.0);
}
";

    public static Shader Shader => shader ??= Load();

    static unsafe Shader Load()
    {
        Shader s = ShaderCheck.Load("RubbleShading", VertexShader, ModelShading.FragmentShader);
        int loc = Raylib.GetShaderLocationAttrib(s, "instanceTransform");
        if (s.Locs != null && loc >= 0) s.Locs[(int)ShaderLocationIndex.MatrixModel] = loc;
        instancingOk = loc >= 0 && s.Id > 0;
        LightEngine.Register(s);
        return s;
    }

    /// <summary>The live window, after a code update: built again on next use.</summary>
    internal static void Reload()
    {
        if (shader is not Shader s) return;
        LightEngine.Unregister(s);
        Raylib.UnloadShader(s);
        shader = null;
    }

    /// <summary>Set while drawing inside an Rlgl.PushMatrix (Crumbling's falling blocks): their matrix is folded in.</summary>
    public static bool Pushed;

    static bool Put(int kind, int variant, Matrix4x4 world, Color tint)
    {
        string name = Models[kind];
        int n = ModelLibrary.PartCount(name);
        if (n == 0) return false;
        _ = Shader;
        if (!instancingOk) return ModelLibrary.DrawPart(name, variant, world, tint);
        if (queue[kind].Length != n) queue[kind] = Enumerable.Range(0, n).Select(_ => new List<Matrix4x4>()).ToArray();
        if (Pushed) world = Raymath.MatrixMultiply(world, Rlgl.GetMatrixTransform());   // (inside a pushed matrix: a falling block)
        world.M41 = tint.R / 255f; world.M42 = tint.G / 255f; world.M43 = tint.B / 255f;
        queue[kind][(int)((uint)variant % (uint)n)].Add(world);
        return true;
    }

    /// <summary>Draw everything gathered since the last flush (call outside any pushed matrix).</summary>
    public static void Flush()
    {
        if (shader is not Shader s) return;
        for (int k = 0; k < queue.Length; k++)
            for (int v = 0; v < queue[k].Length; v++)
            {
                var list = queue[k][v];
                if (list.Count == 0) continue;
                if (buffer.Length < list.Count) buffer = new Matrix4x4[Math.Max(buffer.Length * 2, list.Count)];
                list.CopyTo(buffer);
                ModelLibrary.DrawPartInstanced(Models[k], v, buffer, list.Count, s);
                list.Clear();
            }
    }
}
