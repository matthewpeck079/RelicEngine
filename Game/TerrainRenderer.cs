using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Shows a drawn map (TileMapData) as natural ground instead of boxes: a fine mesh where flat parts get
/// gentle bumps and color variation, raised areas end in rough rock cliffs (wobbly outlines, rock texture
/// on anything steep), and the outside edge slopes away like a shore. Collision stays as the map's
/// invisible blocks, which match the plateaus, so walking and climbing feel the same.
/// </summary>
public sealed class TerrainRenderer
{
    sealed class Group
    {
        public Surface Surface;
        public readonly List<Vector3> Pos = new();
        public readonly List<Color> Col = new();
    }

    readonly List<Group> groups = new();
    public int Triangles { get; }

    const int Sub = 6;            // samples per cell side (2 m cells: one every 33 cm)
    const float Void = -1.4f;     // how far the ground drops away outside the map

    public TerrainRenderer(TileMapData map)
    {
        var grid = map.ToGrid();
        if (grid.Count == 0) return;
        float cs = map.CellSize, s = cs / Sub;
        int minX = grid.Keys.Min(k => k.X) - 1, maxX = grid.Keys.Max(k => k.X) + 1;
        int minZ = grid.Keys.Min(k => k.Z) - 1, maxZ = grid.Keys.Max(k => k.Z) + 1;
        int i0 = minX * Sub, i1 = (maxX + 1) * Sub, j0 = minZ * Sub, j1 = (maxZ + 1) * Sub;
        int nx = i1 - i0 + 1, nz = j1 - j0 + 1;

        // The map as a plain array (much faster to look up than the dictionary, for every sample).
        var dense = new (int H, int M)[maxX - minX + 1, maxZ - minZ + 1];
        for (int x = 0; x < dense.GetLength(0); x++)
            for (int z = 0; z < dense.GetLength(1); z++)
                dense[x, z] = (int.MinValue, 0);
        foreach (var kv in grid) dense[kv.Key.X - minX, kv.Key.Z - minZ] = kv.Value;

        var h = new float[nx, nz];
        var land = new bool[nx, nz];
        var mat = new int[nx, nz];
        for (int a = 0; a < nx; a++)
            for (int b = 0; b < nz; b++)
            {
                int i = i0 + a, j = j0 + b;
                // The cells this sample touches (two or four on a cell edge or corner): it takes the highest,
                // so plateaus reach right to the edge of their blocks and cliffs fall just outside.
                float best = float.MinValue;
                int m = 0;
                int cxa = FloorDiv(i), cza = FloorDiv(j);
                int cxb = i - cxa * Sub == 0 ? cxa - 1 : cxa, czb = j - cza * Sub == 0 ? cza - 1 : cza;
                // Same order as always (this cell, then the one before), so ties pick the same material.
                for (int cx = Math.Min(cxa, maxX); cx >= Math.Max(cxb, minX); cx--)
                    for (int cz = Math.Min(cza, maxZ); cz >= Math.Max(czb, minZ); cz--)
                        if (dense[cx - minX, cz - minZ] is var v && v.H != int.MinValue && v.H > best) { best = v.H; m = v.M; }
                land[a, b] = best > float.MinValue;
                h[a, b] = land[a, b] ? best : Void;
                mat[a, b] = m;
            }

        // Positions: wobble the edges of cliffs and shores, add soft bumps to flat ground.
        var pos = new Vector3[nx, nz];
        var steepish = new bool[nx, nz];
        for (int a = 0; a < nx; a++)
            for (int b = 0; b < nz; b++)
            {
                int i = i0 + a, j = j0 + b;
                bool edge = false;
                for (int k = 0; k < 4; k++)
                {
                    int aa = a + (k == 0 ? 1 : k == 1 ? -1 : 0), bb = b + (k == 2 ? 1 : k == 3 ? -1 : 0);
                    if (aa >= 0 && bb >= 0 && aa < nx && bb < nz && h[aa, bb] != h[a, b]) edge = true;
                }
                steepish[a, b] = edge;
                float x = i * s, z = j * s, y = map.BaseY + h[a, b];
                if (edge)
                {
                    x += (Noise(i, j, 1) - 0.5f) * s * 0.55f;
                    z += (Noise(i, j, 2) - 0.5f) * s * 0.55f;
                    if (!land[a, b]) y += (Noise(i, j, 3) - 0.5f) * 0.5f;
                }
                else if (land[a, b])
                {
                    y += (Smooth(x * 0.45f, z * 0.45f) - 0.5f) * 0.08f + (Noise(i, j, 4) - 0.5f) * 0.03f;
                }
                else y += (Noise(i, j, 5) - 0.5f) * 0.3f;
                pos[a, b] = new Vector3(x, y, z);
            }

        var byKey = new Dictionary<int, Group>();
        Group For(Surface surface)
        {
            if (!byKey.TryGetValue((int)surface, out var g)) { g = new Group { Surface = surface }; byKey[(int)surface] = g; groups.Add(g); }
            return g;
        }

        int tris = 0;
        for (int a = 0; a < nx - 1; a++)
            for (int b = 0; b < nz - 1; b++)
            {
                if (!land[a, b] && !land[a + 1, b] && !land[a, b + 1] && !land[a + 1, b + 1]) continue;
                // Two triangles, wound to face up.
                AddTri((a, b), (a, b + 1), (a + 1, b + 1));
                AddTri((a, b), (a + 1, b + 1), (a + 1, b));
            }
        Triangles = tris;

        void AddTri((int A, int B) p, (int A, int B) q, (int A, int B) r)
        {
            Vector3 v0 = pos[p.A, p.B], v1 = pos[q.A, q.B], v2 = pos[r.A, r.B];
            Vector3 n = Vector3.Cross(v1 - v0, v2 - v0);
            float up = n.LengthSquared() > 1e-10f ? Vector3.Normalize(n).Y : 1f;
            // The material: from the highest land corner (the plateau this triangle belongs to).
            int m = 0;
            float top = float.MinValue;
            if (land[p.A, p.B] && h[p.A, p.B] > top) { top = h[p.A, p.B]; m = mat[p.A, p.B]; }
            if (land[q.A, q.B] && h[q.A, q.B] > top) { top = h[q.A, q.B]; m = mat[q.A, q.B]; }
            if (land[r.A, r.B] && h[r.A, r.B] > top) { top = h[r.A, r.B]; m = mat[r.A, r.B]; }

            bool cliff = up < 0.62f;
            Surface surface = cliff ? Surface.Rock : SurfaceFor(m);
            var g = For(surface);
            Color baseColor = cliff ? CliffColor : MaterialColor(m);
            Corner(g, p, baseColor, cliff);
            Corner(g, q, baseColor, cliff);
            Corner(g, r, baseColor, cliff);
            tris++;
        }

        void Corner(Group g, (int A, int B) c, Color baseColor, bool cliff)
        {
            float vary = 0.86f + Noise(c.A + i0, c.B + j0, 7) * 0.2f;
            if (!cliff && steepish[c.A, c.B] && h[c.A, c.B] > 0) vary *= 0.85f;   // darker rim at the top of a drop
            g.Pos.Add(pos[c.A, c.B]);
            g.Col.Add(Scale(baseColor, vary));
        }
    }

    public void Draw(WorldLighting? lighting)
    {
        if (groups.Count == 0) return;
        Rlgl.DisableBackfaceCulling();
        foreach (var g in groups)
        {
            lighting?.SetSurface(g.Surface);
            const int Chunk = 3 * 900;
            for (int start = 0; start < g.Pos.Count; start += Chunk)
            {
                int end = Math.Min(start + Chunk, g.Pos.Count);
                Rlgl.CheckRenderBatchLimit(end - start);
                Rlgl.Begin(DrawMode.Triangles);
                for (int k = start; k < end; k++)
                {
                    var c = g.Col[k];
                    Rlgl.Color4ub(c.R, c.G, c.B, c.A);
                    var v = g.Pos[k];
                    Rlgl.Vertex3f(v.X, v.Y, v.Z);
                }
                Rlgl.End();
            }
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableBackfaceCulling();
    }

    /// <summary>The cell a sample lies in (samples on a cell's edge also touch the cell before it).</summary>
    static int FloorDiv(int sample) => (int)MathF.Floor(sample / (float)Sub);

    static Surface SurfaceFor(int m) => m switch { 0 => Surface.Ground, 1 => Surface.Rock, 2 => Surface.Stone, 4 => Surface.Bark, _ => Surface.None };

    // Worked out once: parsing the hex code for every corner made big maps slow to redraw while painting.
    static readonly Color[] materialColors = Enumerable.Range(0, TileMapData.MaterialNames.Length)
        .Select(m => MathUtil.ParseHexColor(TileMapData.MaterialColor(m), Color.Gray)).ToArray();
    static readonly Color CliffColor = Theme(0x7C766B);

    static Color MaterialColor(int m) => materialColors[Math.Clamp(m, 0, materialColors.Length - 1)];

    static Color Theme(int rgb) => new((byte)(rgb >> 16), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), (byte)255);

    static Color Scale(Color c, float k) =>
        new((byte)Math.Clamp(c.R * k, 0, 255), (byte)Math.Clamp(c.G * k, 0, 255), (byte)Math.Clamp(c.B * k, 0, 255), c.A);

    /// <summary>0..1, the same every time for the same inputs.</summary>
    public static float Noise(int x, int z, int salt)
    {
        unchecked
        {
            uint n = (uint)(x * 73856093) ^ (uint)(z * 19349663) ^ (uint)(salt * 83492791);
            n = (n ^ (n >> 13)) * 1274126177u;
            n ^= n >> 16;
            return (n & 0xFFFFFF) / (float)0xFFFFFF;
        }
    }

    /// <summary>Smooth 0..1 noise for gentle rolls in flat ground.</summary>
    static float Smooth(float x, float z)
    {
        int xi = (int)MathF.Floor(x), zi = (int)MathF.Floor(z);
        float fx = x - xi, fz = z - zi;
        fx = fx * fx * (3 - 2 * fx);
        fz = fz * fz * (3 - 2 * fz);
        float a = Noise(xi, zi, 9), b = Noise(xi + 1, zi, 9), c = Noise(xi, zi + 1, 9), d = Noise(xi + 1, zi + 1, 9);
        return a + (b - a) * fx + (c - a) * fz + (a - b - c + d) * fx * fz;
    }
}
