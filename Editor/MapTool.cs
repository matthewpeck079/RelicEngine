using System.Globalization;
using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// "--map <level.json> [--out folder]": a plan of the level for building it without guessing (Art/shots/map_<level> by default).
///   map.png         the level from above, north up, +X to the left (as in the editor's map): every solid thing with the
///                   height of its top, a coordinate grid, the start, exits, checkpoints, story zones, treasure, ammo,
///                   enemies, and where the player can get to:
///                   green walk, yellow needs a jump, orange needs a ledge grab, red somewhere to stand they can't reach
///   map_report.txt  the editor's level check, whether each exit / checkpoint / treasure can be reached, the biggest places
///                   nobody can get to (with coordinates), and the jump distances the player can manage
///
/// Reaching is worked out from the game's own numbers: the jump arc is stepped the way Player.cs steps it (gravity,
/// heavier fall, floaty apex, top run speed), plus step height and ledge grabs. It's optimistic on purpose (a run-up is
/// assumed, and nothing in the way of a jump is checked), so red is sure to be unreachable, and green/yellow/orange
/// is "probably": prove a doubtful one with a scenario. Poles, swings, ropes and crumbling floors aren't counted.
/// </summary>
public static class MapTool
{
    public static void Prepare(string file)
    {
        EditorSession.Level = LevelLoader.Load(file);
        EditorSession.FileName = file;
    }

    public static void Attach(EngineApp app, string file, string folder)
    {
        Directory.CreateDirectory(folder);
        Input.Headless = true;
        bool done = false;
        app.AfterFrame = frame =>
        {
            if (done || frame < 15) return;
            done = true;
            var checks = (app.CurrentScene as EditorScene)?.TestCheckAll() ?? new();
            try { Make(file, folder, checks); }
            catch (Exception e)
            {
                File.WriteAllText(Path.Combine(folder, "map_report.txt"), "ERROR " + e);
                Console.Error.WriteLine("ERROR " + e.Message);
                Environment.ExitCode = 1;
            }
            app.Quit();
        };
    }

    // ================================================================ how far the player can jump

    /// <summary>The running jump's path: (meters across, meters up), stepped like Player.cs.</summary>
    static List<(float X, float Y)> JumpArc()
    {
        var arc = new List<(float, float)>();
        float dt = GameSettings.FixedTimestep, v = GameSettings.JumpVelocity, y = 0f, t = 0f;
        float speed = GameSettings.RunSpeed * GameSettings.RunJumpBoost * GameSettings.JumpCarry;
        while (y > -12f && t < 5f)
        {
            float g = GameSettings.JumpGravity * (v < 0f ? GameSettings.FallGravityMultiplier : 1f);
            if (MathF.Abs(v) < GameSettings.ApexBand) g = GameSettings.JumpGravity * GameSettings.ApexFloat;
            v = MathF.Max(v + g * dt, GameSettings.MaxFallSpeed);
            y += v * dt; t += dt;
            arc.Add((speed * t, y));
        }
        return arc;
    }

    // Worked out from GameSettings, and again whenever a setting changes (Tunables).
    static int builtFor = int.MinValue;
    static List<(float X, float Y)> arc = new();
    static float[] jumpTable = Array.Empty<float>(), grabTable = Array.Empty<float>();
    static List<(float X, float Y)> Arc { get { Build(); return arc; } }
    static float[] JumpTable { get { Build(); return jumpTable; } }
    static float[] GrabTable { get { Build(); return grabTable; } }
    static void Build()
    {
        if (builtFor == Tunables.Version) return;
        builtFor = Tunables.Version;
        arc = JumpArc();
        jumpTable = Table(dh => arc.Where(p => p.Y >= dh).Select(p => p.X).DefaultIfEmpty(-1f).Max());
        grabTable = Table(dh =>
        {
            float x = arc.Where(p => p.Y >= dh - GameSettings.LedgeGrabMaxHeight).Select(p => p.X).DefaultIfEmpty(-1f).Max();
            return x < 0f ? -1f : x + GameSettings.LedgeGrabReach;
        });
    }
    public static float Peak => Arc.Max(p => p.Y);

    /// <summary>Farthest you can jump and land on something dh higher (negative: lower). -1 if too high.</summary>
    public static float MaxJump(float dh) => Lookup(JumpTable, dh);

    /// <summary>Farthest you can jump and still grab the edge of something dh higher.</summary>
    public static float MaxGrab(float dh) => dh < GameSettings.LedgeGrabMinHeight ? -1f : Lookup(GrabTable, dh);

    // Both looked up from tables every 2 cm of height (rounded the safe way: toward the harder height).
    const float TableLow = -12f, TableStep = 0.02f;
    static float[] Table(Func<float, float> f) => Enumerable.Range(0, (int)((6f - TableLow) / TableStep) + 1).Select(i => f(TableLow + i * TableStep)).ToArray();
    static float Lookup(float[] t, float dh)
    {
        int i = (int)MathF.Ceiling((dh - TableLow) / TableStep);
        return i < 0 ? t[0] : i >= t.Length ? -1f : t[i];
    }

    // ================================================================ where the player can stand and get to

    /// <summary>High: can't be reached, but it's well above anywhere that can (cliff and wall tops: scenery, not a mistake).</summary>
    internal enum How : byte { None, Walk, Jump, Climb, High }
    const float SceneryAbove = 2.5f;

    /// <summary>Places to stand ("nodes"): the tops of solid things in each square of a grid over the level, with room
    /// for the player above. Shared by the map (where can the player get to) and the flow-field bot (how to get there).</summary>
    internal sealed class Grid
    {
        public float Cell, X0, Z0;           // X0, Z0: the low corner
        public int NX, NZ;
        public readonly List<float> H = new();          // node heights
        public readonly List<int> Col = new();          // node column
        public readonly List<bool> Climb = new();       // node is the top of something climbable
        public readonly List<float> ClimbBase = new();  // ...and where that climbable thing starts (its foot)
        public How[] Reach = Array.Empty<How>();
        public List<int>[] Columns = Array.Empty<List<int>>();
        public readonly List<(int From, int To)> Links = new();   // climbs that skip the ground between: ladders, pipes, chains of holds
        public readonly Dictionary<long, Vector3> Via = new();    // ...and what to head for to start one (the foot, the first hold)
        public static long Pair(int a, int b) => ((long)a << 32) | (uint)b;
        public Vector2 Centre(int col) => new(X0 + (col % NX + 0.5f) * Cell, Z0 + (col / NX + 0.5f) * Cell);
        public Vector3 Position(int node) { var c = Centre(Col[node]); return new Vector3(c.X, H[node], c.Y); }

        /// <summary>The nearest node to feet here, in this square or the ones round it (narrow places can have none
        /// right under the middle of the body), at about the same height: null when there isn't one.</summary>
        public int? NodeNear(Vector3 feet, float reach = 1.3f)
        {
            if (NodeAt(feet) is int exact) return exact;
            int cx = (int)((feet.X - X0) / Cell), cz = (int)((feet.Z - Z0) / Cell), r = (int)MathF.Ceiling(reach / Cell);
            int? best = null; float bestD = float.MaxValue;
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    int x = cx + dx, z = cz + dz;
                    if (x < 0 || z < 0 || x >= NX || z >= NZ) continue;
                    foreach (int n in Columns[z * NX + x])
                    {
                        var p = Position(n);
                        float across = Vector2.Distance(new(p.X, p.Z), new(feet.X, feet.Z)), up = feet.Y - p.Y;
                        if (across <= reach && up > -0.4f && up < 0.7f && across < bestD) { bestD = across; best = n; }
                    }
                }
            return best;
        }

        /// <summary>The node a body with its feet here stands on (or is just above): null when there isn't one.</summary>
        public int? NodeAt(Vector3 feet, float below = 0.6f, float above = 0.35f)
        {
            int cx = (int)((feet.X - X0) / Cell), cz = (int)((feet.Z - Z0) / Cell);
            if (cx < 0 || cz < 0 || cx >= NX || cz >= NZ) return null;
            int? best = null; float bestD = float.MaxValue;
            foreach (int n in Columns[cz * NX + cx])
            {
                float d = feet.Y - H[n];
                if (d >= -above && d <= below && MathF.Abs(d) < bestD) { bestD = MathF.Abs(d); best = n; }
            }
            return best;
        }
    }

    /// <summary>The area worth looking at: where most solid things are (huge ground slabs and far scenery don't stretch it), plus a margin.</summary>
    internal static (float X0, float Z0, float X1, float Z1) Area(LevelData level, PhysicsWorld world)
    {
        var xs = new List<float>(); var zs = new List<float>();
        foreach (var c in world.Colliders)
        {
            var b = c.Bounds;
            if ((b.Max.X - b.Min.X) * (b.Max.Z - b.Min.Z) > 2500f) continue;
            xs.Add(b.Min.X); xs.Add(b.Max.X); zs.Add(b.Min.Z); zs.Add(b.Max.Z);
        }
        Vector3 spawn = LevelLoader.ToVector3(level.PlayerSpawn);
        xs.Add(spawn.X); zs.Add(spawn.Z);
        foreach (var p in PointKinds.All.SelectMany(k => k.List(level)).Concat(level.Guards.Select(g => g.Position))) { xs.Add(p[0]); zs.Add(p[2]); }
        xs.Sort(); zs.Sort();
        int lo = (int)(xs.Count * 0.01f), hi = Math.Max(lo, xs.Count - 1 - (int)(xs.Count * 0.01f));
        const float pad = 6f;
        return (MathF.Floor(xs[lo] - pad), MathF.Floor(zs[lo] - pad), MathF.Ceiling(xs[hi] + pad), MathF.Ceiling(zs[hi] + pad));
    }

    /// <summary>The move from node a to node b, d meters apart across: walk, jump, ledge grab, or none (allowing up to `max`).</summary>
    internal static How MoveBetween(PhysicsWorld world, Grid g, int a, int b, float d, How max)
    {
        float dh = g.H[b] - g.H[a];
        if (d <= g.Cell * 1.5f && dh <= GameSettings.StepHeight && !Blocked(world, g, a, b)) return How.Walk;
        if (max >= How.Jump && d <= MaxJump(dh)) return How.Jump;
        if (max >= How.Climb && g.Climb[b] && d <= MaxGrab(dh)) return How.Climb;
        // A tall climbable wall, climbed lip by lip from its foot: tall climbable things grow a lip every LipSpacing
        // up their faces (LedgeLips), each one hop from the last, so standing at the foot is enough.
        if (max >= How.Climb && g.Climb[b] && dh > GameSettings.LipSpacing && d <= g.Cell * 1.5f + 1f
            && MathF.Abs(g.H[a] - g.ClimbBase[b]) <= 0.6f) return How.Climb;
        return How.None;
    }

    /// <summary>Just the places to stand (no reach worked out yet), every `cell` meters.</summary>
    internal static Grid Surfaces(LevelData level, PhysicsWorld world, (float X0, float Z0, float X1, float Z1) area, float cell)
    {
        float spanX = area.X1 - area.X0, spanZ = area.Z1 - area.Z0;
        var g = new Grid { Cell = cell, X0 = area.X0, Z0 = area.Z0, NX = (int)MathF.Ceiling(spanX / cell), NZ = (int)MathF.Ceiling(spanZ / cell) };
        g.Columns = new List<int>[g.NX * g.NZ];

        float top = world.Colliders.Count > 0 ? world.Colliders.Max(c => c.Bounds.Max.Y) + 2f : 10f;
        float floor = level.WaterLevel is float w ? w - GameSettings.OverboardDepth : GameSettings.KillPlaneY;
        float R = GameSettings.PlayerRadius, H = GameSettings.PlayerHeight;
        for (int col = 0; col < g.Columns.Length; col++)
        {
            var list = g.Columns[col] = new List<int>(2);
            Vector2 c = g.Centre(col);
            float y = top;
            for (int layer = 0; layer < 6 && y > floor; layer++)
            {
                if (!world.Raycast(new Vector3(c.X, y, c.Y), -Vector3.UnitY, y - floor, out float d, out var hit, k => k.Solid && !k.Fallen) || hit == null) break;
                float h = y - d;
                if (h > floor && world.IsBoxFree(new Vector3(c.X, h + 0.02f, c.Y), R * 0.9f, H))
                {
                    list.Add(g.H.Count);
                    g.H.Add(h); g.Col.Add(col); g.Climb.Add(hit.Climbable); g.ClimbBase.Add(hit.Climbable ? hit.Bounds.Min.Y : float.NaN);
                }
                y = h - 0.02f;
            }
        }
        AddRims(g, world, floor, R, H);
        MarkHolds(g, world);
        AddLinks(g, level, world);
        g.Reach = new How[g.H.Count];
        return g;
    }

    /// <summary>
    /// Climbs from one place to stand to another with nothing to stand on between (Grid.Links): a ladder or drainpipe,
    /// from beside its foot to beside its top; and a chain of holds (small climbable stones sticking out of a wall, each
    /// within a leap up of the last), from the ground a standing jump catches its lowest hold from to the top its highest
    /// hold is flush with. The flow bot climbs a chain by holding up into the wall and jumping, so chains go up.
    /// </summary>
    static void AddLinks(Grid g, LevelData level, PhysicsWorld world)
    {
        IEnumerable<int> Near(Aabb b, float near, float y0, float y1)
        {
            int x0 = Math.Max(0, (int)MathF.Floor((b.Min.X - near - g.X0) / g.Cell)), x1 = Math.Min(g.NX - 1, (int)MathF.Floor((b.Max.X + near - g.X0) / g.Cell));
            int z0 = Math.Max(0, (int)MathF.Floor((b.Min.Z - near - g.Z0) / g.Cell)), z1 = Math.Min(g.NZ - 1, (int)MathF.Floor((b.Max.Z + near - g.Z0) / g.Cell));
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                    foreach (int n in g.Columns[cz * g.NX + cx])
                        if (g.H[n] >= y0 && g.H[n] <= y1) yield return n;
        }
        void Link(IEnumerable<int> from, IEnumerable<int> to, Func<int, Vector3> via)
        {
            var tops = to.ToList();
            foreach (int a in from)
                foreach (int b in tops)
                    if (a != b) { g.Links.Add((a, b)); g.Via[Grid.Pair(a, b)] = via(a); }
        }

        foreach (var box in level.Boxes)
        {
            if (!(box.Style is "ladder" or "pipe")) continue;
            var b = box.Bounds();
            // Head for the side of it a body fits up all the way to the top (a balcony can overhang another side).
            var foot = new Vector3(b.Center.X, b.Min.Y, b.Center.Z);
            var from = Near(b, 1.2f, b.Min.Y - 0.6f, b.Max.Y - 1f).ToList();
            foreach (var side in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
            {
                var at = foot + side * (MathF.Abs(Vector3.Dot(side, b.Size)) / 2f + GameSettings.PlayerRadius + 0.1f);
                bool clear = true;
                for (float y = b.Min.Y + 0.1f; y < b.Max.Y - 0.5f && clear; y += 1f)
                    clear = world.IsBoxFree(at with { Y = y }, GameSettings.PlayerRadius, GameSettings.PlayerHeight);
                if (!clear) continue;
                // Start from that side only (where there's ground there): the bot walks round to it first.
                var there = from.Where(n => Vector2.Distance(g.Centre(g.Col[n]), new(at.X, at.Z)) <= MathF.Max(0.75f, g.Cell * 0.75f)).ToList();
                if (there.Count == 0) continue;
                from = there;   // ...and from there, head straight for it (foot stays its middle)
                break;
            }
            Link(from, Near(b, 1.2f, b.Max.Y - 0.5f, b.Max.Y + 0.5f), _ => foot);
        }

        // Holds: small climbable boxes (not whole climbable walls, which grow their own lips).
        var holds = world.Colliders.Where(c => c.Climbable && c.Solid && !c.Fallen && !ClimbFeature.Styles.Contains(c.Style)
                                               && c.Bounds.Size.Y < 0.5f && MathF.Max(c.Bounds.Size.X, c.Bounds.Size.Z) < 3f).ToList();
        static float Gap(Aabb a, Aabb b) => new Vector2(MathF.Max(0f, MathF.Max(a.Min.X - b.Max.X, b.Min.X - a.Max.X)),
                                                        MathF.Max(0f, MathF.Max(a.Min.Z - b.Max.Z, b.Min.Z - a.Max.Z))).Length();
        // Lowest first: each hold collects the ground its chain can be started from.
        holds.Sort((a, b) => a.Bounds.Max.Y.CompareTo(b.Bounds.Max.Y));
        // Each hold: the ground its chain can be started from (in sight of it: not through the wall it sticks out of,
        // from inside a tower), and the first hold grabbed from there.
        bool Sees(int n, Collider h)
        {
            var eye = g.Position(n) + new Vector3(0f, 1.2f, 0f);
            var at = new Vector3(h.Bounds.Center.X, h.Bounds.Max.Y - 0.05f, h.Bounds.Center.Z);
            var d = at - eye; float len = d.Length();
            return len < 0.05f || !world.Raycast(eye, d / len, len - 0.05f, out _, out _, c => c.Solid && !c.Fallen && c != h);
        }
        var starts = holds.Select(h =>
        {
            var hb = h.Bounds;
            var first = new Vector3(hb.Center.X, hb.Max.Y, hb.Center.Z);
            return Near(hb, 1.2f, hb.Max.Y - GameSettings.LedgeGrabMaxHeight, hb.Max.Y - GameSettings.LedgeGrabMinHeight)
                   .Distinct().Where(n => Sees(n, h)).ToDictionary(n => n, _ => first);
        }).ToList();
        for (int j = 0; j < holds.Count; j++)
            for (int i = 0; i < j; i++)
            {
                float up = holds[j].Bounds.Max.Y - holds[i].Bounds.Max.Y;
                if (up > 0.05f && up <= GameSettings.JumpUpReach && Gap(holds[i].Bounds, holds[j].Bounds) <= 1.0f)
                    foreach (var (n, first) in starts[i]) starts[j].TryAdd(n, first);
            }
        for (int j = 0; j < holds.Count; j++)
        {
            var hb = holds[j].Bounds;
            if (starts[j].Count == 0) continue;
            // The places on top it's flush with (a hold at a roof's edge): hang from it, pull up onto them.
            var tops = Near(hb, 0.6f, hb.Max.Y - 0.15f, hb.Max.Y + 0.15f).ToList();
            var s = starts[j];
            if (tops.Count > 0) Link(s.Keys, tops, n => s[n]);
        }
    }

    /// <summary>
    /// A climbable hold flush with a top you can't grab yourself (the Roblox port's "shiny ledge" along a roof edge):
    /// hang from the hold, pull up onto the top. Places on that top within a body's width of the hold count as grabbable.
    /// </summary>
    static void MarkHolds(Grid g, PhysicsWorld world)
    {
        const float near = 0.6f;
        foreach (var c in world.Colliders)
        {
            if (!c.Climbable || !c.Solid || c.Fallen || ClimbFeature.Styles.Contains(c.Style)) continue;
            var b = c.Bounds;
            int x0 = Math.Max(0, (int)MathF.Floor((b.Min.X - near - g.X0) / g.Cell)), x1 = Math.Min(g.NX - 1, (int)MathF.Floor((b.Max.X + near - g.X0) / g.Cell));
            int z0 = Math.Max(0, (int)MathF.Floor((b.Min.Z - near - g.Z0) / g.Cell)), z1 = Math.Min(g.NZ - 1, (int)MathF.Floor((b.Max.Z + near - g.Z0) / g.Cell));
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                    foreach (int n in g.Columns[cz * g.NX + cx])
                        if (!g.Climb[n] && MathF.Abs(g.H[n] - b.Max.Y) < 0.1f) { g.Climb[n] = true; g.ClimbBase[n] = b.Min.Y; }
        }
    }

    /// <summary>
    /// Ladders and drainpipes (PlayerTraversal): reached anywhere near their foot (or partway up, from a top beside them),
    /// they take you to every place to stand beside their top. Returns the places newly reached.
    /// </summary>
    static List<int> ClimbFeatures(Grid g, LevelData level)
    {
        const float near = 1.2f;
        var added = new List<int>();
        foreach (var box in level.Boxes)
        {
            if (!(box.Style is "ladder" or "pipe")) continue;   // drawn-only boxes, not in the physics: PlayerTraversal finds them by style
            var b = box.Bounds();
            IEnumerable<int> Beside(float y0, float y1)
            {
                int x0 = Math.Max(0, (int)MathF.Floor((b.Min.X - near - g.X0) / g.Cell)), x1 = Math.Min(g.NX - 1, (int)MathF.Floor((b.Max.X + near - g.X0) / g.Cell));
                int z0 = Math.Max(0, (int)MathF.Floor((b.Min.Z - near - g.Z0) / g.Cell)), z1 = Math.Min(g.NZ - 1, (int)MathF.Floor((b.Max.Z + near - g.Z0) / g.Cell));
                for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                        foreach (int n in g.Columns[cz * g.NX + cx])
                            if (g.H[n] >= y0 && g.H[n] <= y1) yield return n;
            }
            // On from below its top: standing at its foot, or anywhere beside it lower than its top.
            if (!Beside(b.Min.Y - 0.6f, b.Max.Y - 1f).Any(n => g.Reach[n] != How.None)) continue;
            foreach (int n in Beside(b.Max.Y - 0.5f, b.Max.Y + 0.5f))
                if (g.Reach[n] == How.None) { g.Reach[n] = How.Climb; added.Add(n); }
        }
        foreach (var (a, b) in g.Links)   // chains of holds (and ladders and pipes again, as node pairs)
            if (g.Reach[a] != How.None && g.Reach[b] == How.None) { g.Reach[b] = How.Climb; added.Add(b); }
        return added;
    }

    /// <summary>
    /// Rims: the body is held up while any of it is over a top, so a player can stand a little past the edge of a box
    /// (the learning bots climbed rocks that way where the map said nobody could get). A square whose middle is off
    /// the box but within a body's width of its top (less a margin) gets a place to stand at that top, if the body fits.
    /// </summary>
    static void AddRims(Grid g, PhysicsWorld world, float floor, float R, float H)
    {
        float reach = R - 0.02f;   // the bots stood 0.29 m past a rock's edge (radius 0.35): the game holds you up that far
        foreach (var c in world.Colliders)
        {
            if (!c.Solid || c.Fallen) continue;
            var b = c.Bounds;
            float h = b.Max.Y;
            if (h <= floor) continue;
            int x0 = Math.Max(0, (int)MathF.Floor((b.Min.X - reach - g.X0) / g.Cell)), x1 = Math.Min(g.NX - 1, (int)MathF.Floor((b.Max.X + reach - g.X0) / g.Cell));
            int z0 = Math.Max(0, (int)MathF.Floor((b.Min.Z - reach - g.Z0) / g.Cell)), z1 = Math.Min(g.NZ - 1, (int)MathF.Floor((b.Max.Z + reach - g.Z0) / g.Cell));
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    int col = cz * g.NX + cx;
                    var p = g.Centre(col);
                    bool over = p.X >= b.Min.X && p.X <= b.Max.X && p.Y >= b.Min.Z && p.Y <= b.Max.Z;
                    float dx = MathF.Max(0f, MathF.Max(b.Min.X - p.X, p.X - b.Max.X)), dz = MathF.Max(0f, MathF.Max(b.Min.Z - p.Y, p.Y - b.Max.Z));
                    if (over || dx > reach || dz > reach) continue;   // the middle rays found it already, or it's out of reach
                    if (g.Columns[col].Any(n => MathF.Abs(g.H[n] - h) < 0.1f)) continue;
                    if (!world.IsBoxFree(new Vector3(p.X, h + 0.02f, p.Y), R * 0.9f, H)) continue;
                    g.Columns[col].Add(g.H.Count);
                    g.H.Add(h); g.Col.Add(col); g.Climb.Add(c.Climbable); g.ClimbBase.Add(c.Climbable ? b.Min.Y : float.NaN);
                }
        }
    }

    internal static Grid Analyse(LevelData level, PhysicsWorld world, (float X0, float Z0, float X1, float Z1) area, out int spawnNode)
    {
        float cell = 0.5f;
        while ((area.X1 - area.X0) / cell * ((area.Z1 - area.Z0) / cell) > 250_000) cell *= 1.5f;
        var g = Surfaces(level, world, area, cell);

        // The node under the start.
        Vector3 spawn = LevelLoader.ToVector3(level.PlayerSpawn);
        spawnNode = -1;
        float best = float.MaxValue;
        int sc = Math.Clamp((int)((spawn.X - g.X0) / cell), 0, g.NX - 1), sr = Math.Clamp((int)((spawn.Z - g.Z0) / cell), 0, g.NZ - 1);
        for (int dz = -2; dz <= 2; dz++)
            for (int dx = -2; dx <= 2; dx++)
            {
                int cx = sc + dx, cz = sr + dz;
                if (cx < 0 || cz < 0 || cx >= g.NX || cz >= g.NZ) continue;
                foreach (int n in g.Columns[cz * g.NX + cx])
                {
                    float score = MathF.Abs(g.H[n] - spawn.Y) + MathF.Abs(dx) * 0.1f + MathF.Abs(dz) * 0.1f;
                    if (g.H[n] <= spawn.Y + 0.6f && score < best) { best = score; spawnNode = n; }
                }
            }
        if (spawnNode < 0) return g;

        // Three waves: walking only, then jumps too, then ledge grabs too. Each node remembers the hardest move needed.
        float jumpReach = MaxJump(-8f), grabReach = Enumerable.Range(10, 30).Select(i => MaxGrab(i / 10f)).Max();
        g.Reach[spawnNode] = How.Walk;
        // Ladders and pipes reach new ground: the climbing wave runs again from there (until nothing new).
        var waves = new List<How> { How.Walk, How.Jump, How.Climb };
        for (int w = 0; w < waves.Count; w++)
        {
            How wave = waves[w];
            if (wave == How.Climb && w > 2 && ClimbFeatures(g, level).Count == 0) break;
            var queue = new Queue<int>(Enumerable.Range(0, g.H.Count).Where(n => g.Reach[n] != How.None));
            float radius = wave == How.Walk ? cell * 1.5f : wave == How.Jump ? jumpReach : MathF.Max(jumpReach, grabReach);
            int rc = (int)MathF.Ceiling(radius / cell);
            while (queue.Count > 0)
            {
                int a = queue.Dequeue();
                How came = g.Reach[a];
                int ac = g.Col[a], ax = ac % g.NX, az = ac / g.NX;
                Vector2 pa = g.Centre(ac);
                for (int dz = -rc; dz <= rc; dz++)
                    for (int dx = -rc; dx <= rc; dx++)
                    {
                        int bx = ax + dx, bz = az + dz;
                        if (bx < 0 || bz < 0 || bx >= g.NX || bz >= g.NZ || (dx == 0 && dz == 0)) continue;
                        int bc = bz * g.NX + bx;
                        float d = Vector2.Distance(pa, g.Centre(bc));
                        if (d > radius) continue;
                        foreach (int b in g.Columns[bc])
                        {
                            if (g.Reach[b] != How.None) continue;
                            How move = MoveBetween(world, g, a, b, d, wave);
                            if (move == How.None) continue;
                            g.Reach[b] = (How)Math.Max((byte)came, (byte)move);
                            queue.Enqueue(b);
                        }
                    }
            }
            if (wave == How.Climb && w < 20) waves.Add(How.Climb);
        }
        float highest = Enumerable.Range(0, g.H.Count).Where(n => g.Reach[n] != How.None).Select(n => g.H[n]).DefaultIfEmpty(0f).Max();
        for (int n = 0; n < g.H.Count; n++)
            if (g.Reach[n] == How.None && g.H[n] > highest + SceneryAbove) g.Reach[n] = How.High;
        return g;
    }

    /// <summary>A wall between two neighbouring spots (checked above step height, so steps don't count).</summary>
    static bool Blocked(PhysicsWorld world, Grid g, int a, int b)
    {
        Vector2 pa = g.Centre(g.Col[a]), pb = g.Centre(g.Col[b]);
        float y = MathF.Max(g.H[a], g.H[b]) + GameSettings.StepHeight + 0.1f;
        Vector3 from = new(pa.X, y, pa.Y), to = new(pb.X, y, pb.Y);
        float len = Vector3.Distance(from, to);
        return world.Raycast(from, (to - from) / len, len, out _, out _, c => c.Solid && !c.Fallen);
    }

    // ================================================================ the picture and the report

    static void Make(string file, string folder, List<(string Text, bool Serious)> checks)
    {
        var level = LevelLoader.Load(file);
        var world = new PhysicsWorld();
        LevelLoader.BuildPhysics(level, world);

        Vector3 spawn = LevelLoader.ToVector3(level.PlayerSpawn);
        var area = Area(level, world);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var g = Analyse(level, world, area, out int spawnNode);
        long ms = sw.ElapsedMilliseconds;

        var report = new List<string>
        {
            $"Map of {file} \"{level.Name}\"",
            $"Area x {area.X0:0} to {area.X1:0}, z {area.Z0:0} to {area.Z1:0} ({area.X1 - area.X0:0} x {area.Z1 - area.Z0:0} m), " +
            $"checked every {g.Cell:0.##} m: {g.H.Count} places to stand ({ms} ms)",
            "",
            "Level check (the editor's):",
        };
        report.AddRange(checks.Count == 0 ? new[] { "  no problems" } : checks.Select(c => (c.Serious ? "  PROBLEM  " : "  note     ") + c.Text));
        report.Add("");

        if (spawnNode < 0) report.Add("REACH: nothing to stand on at the start, so nothing is reachable.");
        else
        {
            int walk = g.Reach.Count(r => r == How.Walk), jump = g.Reach.Count(r => r == How.Jump), climb = g.Reach.Count(r => r == How.Climb);
            int none = g.Reach.Count(r => r == How.None), high = g.Reach.Count(r => r == How.High);
            float a = g.Cell * g.Cell;
            report.Add($"Reach from the start ({spawn.X:0.0} {spawn.Y:0.0} {spawn.Z:0.0}): walking {walk * a:0} m2, with jumps {jump * a:0} m2, " +
                       $"with ledge grabs {climb * a:0} m2; can't reach {none * a:0} m2 " +
                       $"(and {high * a:0} m2 of tops more than {SceneryAbove} m above anywhere reachable: cliffs and walls, left grey).");
            report.Add("");
            report.Add("Things to get to:");
            Targets(level, g, report);
            report.Add("");
            report.Add("Biggest places to stand that can't be reached (centre x y z, size):");
            Islands(g, report);
        }

        report.Add("");
        report.Add($"Jumps (from GameSettings; running, so {GameSettings.RunSpeed * GameSettings.RunJumpBoost * GameSettings.JumpCarry:0.0} m/s across; peak {Peak:0.00} m; " +
                   $"step up {GameSettings.StepHeight} m without jumping):");
        foreach (float dh in new[] { -4f, -2f, -1f, 0f, 0.5f, 1f, Peak - 0.05f })
            report.Add($"  landing {dh,5:+0.00;-0.00;0.00} m: up to {MaxJump(dh):0.0} m across");
        foreach (float dh in new[] { 1.5f, 2f, 2.5f, 3f, 3.5f })
            report.Add($"  grabbing a climbable edge {dh:+0.0} m: up to {MaxGrab(dh):0.0} m across" + (MaxGrab(dh) < 0 ? " (too high)" : ""));

        Draw(level, world, g, area, Path.Combine(folder, "map.png"));
        report.Add("");
        report.Add("Picture: map.png. North (+Z) is up and +X is to the LEFT, as in the editor. Numbers on blocks are the height of their top.");
        File.WriteAllLines(Path.Combine(folder, "map_report.txt"), report);
    }

    /// <summary>Reached nodes within this footprint and height range.</summary>
    static bool Reached(Grid g, float x0, float z0, float x1, float z1, float y0, float y1)
    {
        int cx0 = Math.Max(0, (int)((x0 - g.X0) / g.Cell)), cx1 = Math.Min(g.NX - 1, (int)((x1 - g.X0) / g.Cell));
        int cz0 = Math.Max(0, (int)((z0 - g.Z0) / g.Cell)), cz1 = Math.Min(g.NZ - 1, (int)((z1 - g.Z0) / g.Cell));
        for (int z = cz0; z <= cz1; z++)
            for (int x = cx0; x <= cx1; x++)
                foreach (int n in g.Columns[z * g.NX + x])
                    if (g.Reach[n] is How.Walk or How.Jump or How.Climb && g.H[n] >= y0 && g.H[n] <= y1) return true;
        return false;
    }

    static void Targets(LevelData level, Grid g, List<string> report)
    {
        float r = GameSettings.PlayerRadius;
        void Zone(BoxData b, string what)
        {
            var a = b.Bounds();
            bool ok = Reached(g, a.Min.X - r, a.Min.Z - r, a.Max.X + r, a.Max.Z + r, a.Min.Y - 1f, a.Max.Y);
            report.Add($"  {(ok ? "yes" : "NO "),-4} {what} at {a.Center.X:0.0} {a.Min.Y:0.0} {a.Center.Z:0.0}");
        }
        void Point(float[] p, string what)
        {
            bool ok = Reached(g, p[0] - 1.2f, p[2] - 1.2f, p[0] + 1.2f, p[2] + 1.2f, p[1] - 1.5f, p[1] + 1f);
            report.Add($"  {(ok ? "yes" : "NO "),-4} {what} at {p[0]:0.0} {p[1]:0.0} {p[2]:0.0}");
        }
        int count = 0;
        foreach (var b in level.Boxes)
        {
            if (!string.IsNullOrWhiteSpace(b.GoToLevel)) { Zone(b, $"exit to {b.GoToLevel}"); count++; }
            if (b.Checkpoint) { Zone(b, "checkpoint"); count++; }
            if (!string.IsNullOrWhiteSpace(b.Say)) { Zone(b, $"story zone \"{(b.Say.Length > 40 ? b.Say[..40] + "..." : b.Say)}\""); count++; }
            if (!string.IsNullOrWhiteSpace(b.Collapse)) { Zone(b, $"sets off collapse \"{b.Collapse}\""); count++; }
            if (b.EndChapter) { Zone(b, $"end of chapter \"{b.Tag}\""); count++; }
            if (!string.IsNullOrWhiteSpace(b.Event)) { Zone(b, $"sets off event \"{b.Event}\""); count++; }
        }
        foreach (var k in PointKinds.All)
            foreach (var t in k.List(level)) { Point(t, k.Word); count++; }
        if (count == 0) report.Add("  (no exits, checkpoints, story zones, treasure or ammo in this level)");
    }

    static void Islands(Grid g, List<string> report)
    {
        var seen = new bool[g.H.Count];
        var islands = new List<(int Count, Vector3 Centre)>();
        for (int s = 0; s < g.H.Count; s++)
        {
            if (seen[s] || g.Reach[s] != How.None) continue;
            var stack = new Stack<int>(); stack.Push(s); seen[s] = true;
            int count = 0; Vector3 sum = Vector3.Zero;
            while (stack.Count > 0)
            {
                int a = stack.Pop();
                count++;
                Vector2 c = g.Centre(g.Col[a]);
                sum += new Vector3(c.X, g.H[a], c.Y);
                int ax = g.Col[a] % g.NX, az = g.Col[a] / g.NX;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int bx = ax + dx, bz = az + dz;
                        if (bx < 0 || bz < 0 || bx >= g.NX || bz >= g.NZ) continue;
                        foreach (int b in g.Columns[bz * g.NX + bx])
                            if (!seen[b] && g.Reach[b] == How.None && MathF.Abs(g.H[b] - g.H[a]) <= GameSettings.StepHeight)
                            { seen[b] = true; stack.Push(b); }
                    }
            }
            islands.Add((count, sum / count));
        }
        float a2 = g.Cell * g.Cell;
        var big = islands.Where(i => i.Count * a2 >= 1f).OrderByDescending(i => i.Count).Take(10).ToList();
        if (big.Count == 0) report.Add("  none bigger than 1 m2");
        foreach (var i in big) report.Add($"  {i.Centre.X,7:0.0} {i.Centre.Y,6:0.0} {i.Centre.Z,7:0.0}   {i.Count * a2,6:0} m2");
    }

    static void Draw(LevelData level, PhysicsWorld world, Grid g, (float X0, float Z0, float X1, float Z1) area, string path)
    {
        float spanX = area.X1 - area.X0, spanZ = area.Z1 - area.Z0;
        float s = Math.Clamp(MathF.Min(2000f / spanX, 2000f / spanZ), 2f, 28f);
        const int L = 56, T = 64, Rm = 24, B = 150;
        int w = (int)(spanX * s) + L + Rm, h = (int)(spanZ * s) + T + B;
        float PX(float x) => L + (area.X1 - x) * s;     // +X to the left, as in the editor
        float PY(float z) => T + (area.Z1 - z) * s;     // north (+Z) up
        Rectangle Rect(float x0, float z0, float x1, float z1)
        {
            float a = PX(x1), b = PY(z1);
            return new Rectangle(a, b, MathF.Max(1f, (x1 - x0) * s), MathF.Max(1f, (z1 - z0) * s));
        }
        Color ink = new((byte)60, (byte)44, (byte)28, (byte)255);

        var rt = LoadRenderTexture(w, h);
        BeginTextureMode(rt);
        ClearBackground(new Color((byte)236, (byte)228, (byte)206, (byte)255));
        DrawRectangleRec(Rect(area.X0, area.Z0, area.X1, area.Z1), level.WaterLevel != null ? new Color((byte)150, (byte)186, (byte)196, (byte)255) : new Color((byte)222, (byte)210, (byte)178, (byte)255));

        // Solid things, low first, shaded darker the higher their top.
        float minTop = world.Colliders.Count > 0 ? world.Colliders.Min(c => c.Bounds.Max.Y) : 0f;
        float maxTop = world.Colliders.Count > 0 ? world.Colliders.Max(c => c.Bounds.Max.Y) : 1f;
        foreach (var c in world.Colliders.OrderBy(c => c.Bounds.Max.Y))
        {
            var b = c.Bounds;
            var r = Rect(b.Min.X, b.Min.Z, b.Max.X, b.Max.Z);
            float k = (b.Max.Y - minTop) / MathF.Max(0.01f, maxTop - minTop);
            Color fill = c.Visible ? Mix(new Color((byte)236, (byte)228, (byte)206, (byte)255), c.Color, 0.55f) : new Color((byte)200, (byte)196, (byte)190, (byte)255);
            DrawRectangleRec(r, Shade(fill, 1f - 0.45f * k));
            if (r.Width > 2 && r.Height > 2) DrawRectangleLinesEx(r, 1f, Fade(ink, c.Visible ? 0.45f : 0.8f));
            if (c.Climbable && r.Width > 4 && r.Height > 4) DrawRectangleLinesEx(r, 2f, new Color((byte)200, (byte)110, (byte)30, (byte)255));
        }

        // Where the player can get to: the top place to stand in each spot.
        float cs = g.Cell * s;
        for (int col = 0; col < g.Columns.Length; col++)
        {
            var list = g.Columns[col];
            if (list.Count == 0) continue;
            int n = list[0];
            Color tint = g.Reach[n] switch
            {
                How.Walk => new Color((byte)40, (byte)170, (byte)60, (byte)95),
                How.Jump => new Color((byte)230, (byte)200, (byte)20, (byte)120),
                How.Climb => new Color((byte)240, (byte)120, (byte)20, (byte)130),
                How.High => new Color((byte)90, (byte)90, (byte)96, (byte)70),
                _ => new Color((byte)220, (byte)30, (byte)30, (byte)120),
            };
            Vector2 c = g.Centre(col);
            DrawRectangleRec(new Rectangle(PX(c.X) - cs / 2f, PY(c.Y) - cs / 2f, cs + 0.5f, cs + 0.5f), tint);
        }

        // Heights of the tops, where there's room to write them.
        foreach (var c in world.Colliders)
        {
            var b = c.Bounds;
            var r = Rect(b.Min.X, b.Min.Z, b.Max.X, b.Max.Z);
            if (r.Width < 26 || r.Height < 12 || r.Width * r.Height > w * h * 0.2f) continue;
            string text = b.Max.Y.ToString("0.0", CultureInfo.InvariantCulture);
            int tw = MeasureText(text, 10);
            DrawText(text, (int)(r.X + r.Width / 2 - tw / 2), (int)(r.Y + r.Height / 2 - 5), 10, ink);
        }

        // Coordinate grid.
        float step = s >= 8f ? 5f : s >= 3f ? 10f : 20f;
        for (float x = MathF.Ceiling(area.X0 / step) * step; x <= area.X1; x += step)
        {
            DrawLineEx(new Vector2(PX(x), T), new Vector2(PX(x), T + spanZ * s), x % (step * 2) == 0 ? 1.2f : 0.6f, Fade(ink, 0.3f));
            if (x % (step * 2) == 0) { string t = $"x{x:0}"; DrawText(t, (int)PX(x) - MeasureText(t, 10) / 2, T - 14, 10, ink); }
        }
        for (float z = MathF.Ceiling(area.Z0 / step) * step; z <= area.Z1; z += step)
        {
            DrawLineEx(new Vector2(L, PY(z)), new Vector2(L + spanX * s, PY(z)), z % (step * 2) == 0 ? 1.2f : 0.6f, Fade(ink, 0.3f));
            if (z % (step * 2) == 0) DrawText($"z{z:0}", 4, (int)PY(z) - 5, 10, ink);
        }

        // Events: coloured outlines with a word.
        foreach (var b in level.Boxes)
        {
            string? word = !string.IsNullOrWhiteSpace(b.GoToLevel) ? "EXIT > " + b.GoToLevel
                         : b.Checkpoint ? "CHECKPOINT" : !string.IsNullOrWhiteSpace(b.Collapse) ? "COLLAPSE " + b.Collapse
                         : !string.IsNullOrWhiteSpace(b.Say) ? "SAY" : null;
            if (word == null) continue;
            var a = b.Bounds();
            Color col = word.StartsWith("EXIT") ? new Color((byte)130, (byte)40, (byte)190, (byte)255)
                      : word.StartsWith("CHECK") ? new Color((byte)30, (byte)90, (byte)200, (byte)255)
                      : word.StartsWith("COLL") ? new Color((byte)210, (byte)90, (byte)0, (byte)255) : new Color((byte)0, (byte)130, (byte)130, (byte)255);
            var r = Rect(a.Min.X, a.Min.Z, a.Max.X, a.Max.Z);
            DrawRectangleLinesEx(r, 2.5f, col);
            DrawText(word, (int)r.X + 3, (int)r.Y + 3, 10, col);
        }
        foreach (var k in PointKinds.All)   // pickups: a dot in their editor color
            foreach (var t in k.List(level))
            {
                var at = new Vector2(PX(t[0]), PY(t[2]));
                DrawCircleV(at, 5f, Theme.Hex(k.Color));
                DrawCircleLinesV(at, 5f, ink);
            }
        foreach (var e in level.Guards)
        {
            var p = new Vector2(PX(e.Position[0]), PY(e.Position[2]));
            DrawLineEx(p - new Vector2(6, 6), p + new Vector2(6, 6), 3f, Color.Red);
            DrawLineEx(p + new Vector2(-6, 6), p + new Vector2(6, -6), 3f, Color.Red);
        }
        Vector3 spawn = LevelLoader.ToVector3(level.PlayerSpawn);
        float yaw = level.PlayerSpawnYawDegrees * MathF.PI / 180f;
        var sp = new Vector2(PX(spawn.X), PY(spawn.Z));
        var dir = new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw));   // the editor's convention for the start arrow
        var side = new Vector2(-dir.Y, dir.X);
        DrawTriangle(sp + dir * 14, sp - dir * 7 - side * 9, sp - dir * 7 + side * 9, new Color((byte)20, (byte)140, (byte)40, (byte)255));
        DrawTriangle(sp + dir * 14, sp - dir * 7 + side * 9, sp - dir * 7 - side * 9, new Color((byte)20, (byte)140, (byte)40, (byte)255));
        DrawText("START", (int)sp.X + 12, (int)sp.Y - 6, 10, new Color((byte)20, (byte)110, (byte)30, (byte)255));

        // Title, scale and key.
        DrawText($"{level.Name}   ({Path.GetFileName(EditorSession.FileName)})", L, 12, 20, ink);
        DrawText("north (+Z) up, +X to the left. Numbers: height of the top (m).", L, 38, 10, ink);
        int ky = T + (int)(spanZ * s) + 18;
        DrawRectangle(L, ky, (int)(10 * s), 6, ink);
        DrawText("10 m", L + (int)(10 * s) + 6, ky - 2, 10, ink);
        (Color C, string T)[] key =
        {
            (new Color((byte)40, (byte)170, (byte)60, (byte)160), "walk to"), (new Color((byte)230, (byte)200, (byte)20, (byte)190), "needs a jump"),
            (new Color((byte)240, (byte)120, (byte)20, (byte)200), "needs a ledge grab"), (new Color((byte)220, (byte)30, (byte)30, (byte)190), "can't reach"),
            (new Color((byte)90, (byte)90, (byte)96, (byte)140), "high top (scenery)"),
            (new Color((byte)200, (byte)110, (byte)30, (byte)255), "climbable (outline)"),
            (Color.Red, "enemy"), (new Color((byte)130, (byte)40, (byte)190, (byte)255), "exit"),
        };
        key = key.Concat(PointKinds.All.DistinctBy(k => k.Color).Select(k => (Theme.Hex(k.Color), k.IsTreasure ? "treasure" : k.Word))).ToArray();
        for (int i = 0; i < key.Length; i++)
        {
            int x = L + i % 5 * 180, y = ky + 22 + i / 5 * 22;
            DrawRectangle(x, y, 16, 14, key[i].C);
            DrawText(key[i].T, x + 22, y + 2, 10, ink);
        }
        DrawText("Reach is an estimate: red is surely out of reach; prove a doubtful jump with a scenario.", L, ky + 72, 10, ink);
        EndTextureMode();

        var image = LoadImageFromTexture(rt.Texture);
        ImageFlipVertical(ref image);
        ImageFormat(ref image, PixelFormat.UncompressedR8G8B8);
        ExportImage(image, path);
        UnloadImage(image);
        UnloadRenderTexture(rt);
    }

    static Color Mix(Color a, Color b, float t) => new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t), (byte)255);
    static Color Shade(Color c, float k) => new((byte)(c.R * k), (byte)(c.G * k), (byte)(c.B * k), c.A);
}
