using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Draws a level's boxes the way they look in the game (models, rocks, trees, ruins, plain boxes).
/// Shared by the game and the level editor, so the editor shows exactly what you'll play.
/// </summary>
public static class LevelDrawing
{
    static readonly Color LedgeRim = new((byte)235, (byte)200, (byte)70, (byte)255);

    /// <summary>Every visible level box that's in front of the camera and not lost in the fog.</summary>
    public static void DrawColliders(IEnumerable<Collider> colliders, Camera3D camera, WorldLighting? lighting, float drawDistance)
    {
        foreach (var c in colliders)
        {
            if (c.Owner != null || !c.Visible) continue; // entities with colliders draw themselves
            float radius = c.Bounds.Size.Length() * 0.5f + (c.Style == "tree" ? 7f : 0f); // canopies spread past the trunk
            // Models can reach past their box (a rock is drawn 12% wider and sunk 40% of its height; heaps sink): a
            // margin so the view's sides never cut one that's partly on screen.
            if (Culling.InView(camera, c.Bounds.Center, radius, drawDistance, c.Style == "rock" ? 1.8f : 1.25f)) DrawCollider(c, lighting);
        }
        RubblePool.Flush();
    }

    /// <summary>
    /// raylib's DrawCube is unlit, so fake simple lighting: three slightly different-sized
    /// cubes so the top, X sides and Z sides each show a different shade.
    /// Climbable boxes get a painted rim on their top edge, Uncharted-style.
    /// </summary>
    public static void DrawCollider(Collider c, WorldLighting? lighting)
    {
        Surface surface = Surfaces.Parse(c.SurfaceName, c.Style);
        int seed = NatureRenderer.SeedFrom(c.Bounds.Center);

        // A Blender model named in the level (pillar, carved block, crate...) fills the box.
        int turn = c.ModelTurn ?? ((seed & 1) == 1 ? 2 : 0);
        if (c.Model.Length > 0 && RubblePool.Parse(c.Model) is RubblePool.Kind rk)   // a heap or rebar: a variant from the pool, the box's colour
        {
            if (RubblePool.DrawFitted(rk, seed, rk == RubblePool.Kind.Heap ? Crumbling.Sunk(c.Bounds) : c.Bounds, c.ModelTurn ?? (seed >> 3) & 3, c.Color)) return;
        }
        else if (c.Model.Length > 0 && ModelLibrary.DrawFitted(c.Model, c.Bounds, turn, surface: surface))
            return;

        switch (c.Style)
        {
            case "rock":
            {
                // Blender rock model stretched to the collision box; the old shapes if it's missing.
                // The rocks are round underneath, so the model is sunk into whatever the rock sits on (it sits
                // solidly instead of perching on a point), and drawn a little wider than the box so the box's
                // corners never poke out of it into thin air.
                Vector3 bs = c.Bounds.Size;
                float sink = bs.Y * GameSettings.RockSink;
                var look = Aabb.FromCenter(c.Bounds.Center - new Vector3(0f, sink * 0.5f, 0f),
                                           new Vector3(bs.X * GameSettings.RockWiden, bs.Y + sink, bs.Z * GameSettings.RockWiden));
                if (!ModelLibrary.DrawFitted(ModelSets.RockFor(c.Bounds.Size, seed), look, turn, surface: surface))
                {
                    lighting?.SetSurface(surface);
                    NatureRenderer.DrawRock(c.Bounds, c.Color, c.Climbable, seed);
                }
                break;
            }
            case "tree":
            {
                // Blender tree standing on the trunk box, as tall as the box (bark textured, leaves not).
                // Its roots and buttresses run on into the ground below the box's foot.
                string model = ModelSets.Trees[(seed & 0x7fffffff) % ModelSets.Trees.Length];
                var basePos = new Vector3(c.Bounds.Center.X, c.Bounds.Min.Y, c.Bounds.Center.Z);
                if (!ModelLibrary.DrawToHeight(model, basePos, c.Bounds.Size.Y, c.ModelTurn is int t ? t * 90 : seed % 360, doubleSided: true, surface: surface, rooted: true))
                {
                    lighting?.SetSurface(Surface.None); // the old shape tree is mostly leaves
                    NatureRenderer.DrawTree(c.Bounds, c.Color, seed);
                }
                break;
            }
            case "pipe":
            case "ladder":
            case "bar":
            case "rope":
                lighting?.SetSurface(Surface.None);
                DrawClimbable(c);
                break;
            case LedgeLips.Style:
                lighting?.SetSurface(surface);
                LedgeLips.Draw(c, seed);
                break;
            case "wall":
                lighting?.SetSurface(surface);
                NatureRenderer.ShadedBox(c.Bounds, c.Color, lit: true);
                break;
            case "ruin":
                lighting?.SetSurface(surface);
                NatureRenderer.DrawRuin(c.Bounds, c.Color, c.Climbable, seed);
                break;
            default:
                lighting?.SetSurface(surface);
                DrawShadedBox(c);
                break;
        }
    }

    /// <summary>Drainpipes, ladders, swing bars and hanging ropes (things the player climbs or swings on).</summary>
    static void DrawClimbable(Collider c)
    {
        Aabb b = c.Bounds;
        Vector3 ctr = b.Center, size = b.Size;
        Color col = c.Color, dark = MathUtil.Shade(c.Color, 0.7f), light = MathUtil.Shade(c.Color, 1.15f);
        switch (c.Style)
        {
            case "pipe":
            {
                float rad = MathF.Max(0.04f, MathF.Min(size.X, size.Z) / 2f);
                var bottom = new Vector3(ctr.X, b.Min.Y, ctr.Z);
                var top = new Vector3(ctr.X, b.Max.Y, ctr.Z);
                DrawCylinderEx(bottom, top, rad, rad, 10, col);
                // Joints every 1.5 m, and a bend at the top.
                for (float y = b.Min.Y + 0.75f; y < b.Max.Y - 0.2f; y += 1.5f)
                    DrawCylinderEx(new Vector3(ctr.X, y - 0.05f, ctr.Z), new Vector3(ctr.X, y + 0.05f, ctr.Z), rad * 1.3f, rad * 1.3f, 10, dark);
                DrawSphereEx(top, rad * 1.05f, 6, 10, light);
                break;
            }
            case "ladder":
            {
                // Rails along the wide side, rungs LadderRung apart (the ladder_climb clip's step).
                Vector3 along = size.X >= size.Z ? Vector3.UnitX : Vector3.UnitZ;
                float half = MathF.Max(size.X, size.Z) / 2f - 0.04f;
                var railA = ctr + along * half;
                var railB = ctr - along * half;
                foreach (var rail in new[] { railA, railB })
                    DrawCylinderEx(new Vector3(rail.X, b.Min.Y, rail.Z), new Vector3(rail.X, b.Max.Y, rail.Z), 0.035f, 0.035f, 6, col);
                for (float y = b.Min.Y + 0.25f; y < b.Max.Y - 0.05f; y += GameSettings.LadderRung)
                    DrawCylinderEx(new Vector3(railA.X, y, railA.Z), new Vector3(railB.X, y, railB.Z), 0.022f, 0.022f, 6, light);
                break;
            }
            case "bar":
            {
                Vector3 axis = size.X >= size.Z ? Vector3.UnitX : Vector3.UnitZ;
                float half = MathF.Max(size.X, size.Z) / 2f;
                float rad = MathF.Max(0.03f, MathF.Min(size.Y, MathF.Min(size.X, size.Z)) / 2f);
                DrawCylinderEx(ctr - axis * half, ctr + axis * half, rad, rad, 10, col);
                DrawSphereEx(ctr - axis * half, rad * 1.2f, 5, 8, dark);
                DrawSphereEx(ctr + axis * half, rad * 1.2f, 5, 8, dark);
                break;
            }
            case "rope":
            {
                var top = new Vector3(ctr.X, b.Max.Y, ctr.Z);
                var bottom = new Vector3(ctr.X, b.Min.Y, ctr.Z);
                DrawCylinderEx(top, bottom, 0.035f, 0.03f, 6, col);
                DrawSphereEx(bottom + new Vector3(0, 0.06f, 0), 0.07f, 5, 6, dark);   // the knot at the end
                DrawCylinderEx(top, top + new Vector3(0, 0.05f, 0), 0.08f, 0.08f, 8, dark);
                break;
            }
        }
    }

    static void DrawShadedBox(Collider c)
    {
        Vector3 center = c.Bounds.Center;
        Vector3 s = c.Bounds.Size;
        NatureRenderer.ShadedBox(c.Bounds, c.Color);

        if (c.Climbable)
        {
            // Four thin strips round the top edge, not one slab: a slab's top lies exactly on the box's top and the
            // two fight for the depth buffer, flashing the whole top yellow for single frames.
            float y = c.Bounds.Max.Y - 0.04f;
            DrawCube(new Vector3(c.Bounds.Max.X + 0.005f, y, center.Z), 0.01f, 0.08f, s.Z + 0.02f, LedgeRim);
            DrawCube(new Vector3(c.Bounds.Min.X - 0.005f, y, center.Z), 0.01f, 0.08f, s.Z + 0.02f, LedgeRim);
            DrawCube(new Vector3(center.X, y, c.Bounds.Max.Z + 0.005f), s.X, 0.08f, 0.01f, LedgeRim);
            DrawCube(new Vector3(center.X, y, c.Bounds.Min.Z - 0.005f), s.X, 0.08f, 0.01f, LedgeRim);
        }
    }

}
