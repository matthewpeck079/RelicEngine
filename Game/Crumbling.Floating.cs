using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>The check that nothing is left hanging in the air where the rocket and the collapse took the walls away (the
/// user: "Fix the floating stuff that's supposed to be on walls"): every picture, lamp, decal, piece of furniture or
/// rubble still drawn near the wreck must have something drawn behind, under or over it - a wall, floor, ceiling or
/// the thing it stands on. For scenarios (tower_collapse); it tests every triangle, so it's slow and never runs in play.</summary>
public sealed partial class Crumbling
{
    const float FloatGap = 0.2f;   // how far past its own box something may be from what holds it

    /// <summary>For scenarios: how many things near the wreck are drawn with nothing holding them.</summary>
    public int FloatingThings => FindFloating().Count;

    /// <summary>For scenarios and the event log: what they are and where (the first dozen).</summary>
    public string FloatingList => string.Join("; ", FindFloating().Take(12));

    List<string> FindFloating()
    {
        var found = new List<string>();
        var wreck = pieces.Where(p => p.Thing.Group?.StartsWith("NorthFlatRocket.") == true).ToList();
        if (wreck.Count == 0) return found;
        var area = wreck.Aggregate(wreck[0].Bounds, (b, p) => new Aabb(Vector3.Min(b.Min, p.Bounds.Min), Vector3.Max(b.Max, p.Bounds.Max)));
        area = new Aabb(area.Min - Vector3.One, area.Max + Vector3.One);
        var reach = new Aabb(area.Min - new Vector3(2f), area.Max + new Vector3(2f));   // (what holds them may stand outside it)

        // What's drawn (and so can hold something up): decor models, the level's seen boxes, what events left showing.
        var models = new List<(object Who, string Model, Aabb Box, int Turn)>();
        var boxes = new List<(object Who, Aabb Box)>();
        var things = new List<(object Who, string Name, Aabb Box)>();
        foreach (var d in level.Decor)
        {
            if (DecorRenderer.Hidden.Contains(d)) continue;
            Vector3 pos = LevelLoader.ToVector3(d.Position);
            if (d.Shape == "model" && !string.IsNullOrEmpty(d.Model))
            {
                Vector3 size = LevelLoader.ToVector3(d.Size);
                var box = Aabb.FromCenter(pos + new Vector3(0f, size.Y * 0.5f, 0f), size);
                if (!box.Intersects(reach)) continue;
                models.Add((d, d.Model, box, d.ModelTurn(d.Seed ?? NatureRenderer.SeedFrom(pos))));
                if (box.Intersects(area) && MathF.Max(size.X, MathF.Max(size.Y, size.Z)) < 4f) things.Add((d, d.Model, box));
            }
        }
        void Seen(Collider c, bool check)
        {
            if (!c.Bounds.Intersects(reach)) return;
            bool thin = MathF.Min(c.Bounds.Size.X, MathF.Min(c.Bounds.Size.Y, c.Bounds.Size.Z)) <= 0.05f;
            if (c.Model.Length > 0 && RubblePool.Parse(c.Model) == null)
                models.Add((c, c.Model, c.Bounds, c.ModelTurn ?? ((NatureRenderer.SeedFrom(c.Bounds.Center) & 1) == 1 ? 2 : 0)));
            else if (!thin) boxes.Add((c, c.Bounds));
            if (check && c.Bounds.Intersects(area) && MathF.Max(c.Bounds.Size.X, MathF.Max(c.Bounds.Size.Y, c.Bounds.Size.Z)) < 4f)
                things.Add((c, c.Model.Length > 0 ? c.Model : thin ? "decal " + c.Tag : "box " + c.Tag, c.Bounds));
        }
        foreach (var c in world.Colliders) if (c.Visible && !c.Fallen && !partOf.ContainsKey(c)) Seen(c, true);
        foreach (var c in drawOnly) if (c.Visible && !c.Fallen && !partOf.ContainsKey(c)) Seen(c, true);
        foreach (var p in pieces)
        {
            bool still = p.Phase == Phase.Still || (p.Phase == Phase.Moved && p.Offset == Vector3.Zero && p.Scale >= 1f && p.Angle == 0f);
            if (!still) continue;   // (moving, thrown, or landed on what it hit)
            bool hanging = (p.Thing as BoxData)?.Tilt is { Length: 3 };   // a slab hanging off a broken edge: holds the rebar, isn't checked itself
            for (int i = 0; i < p.Parts.Count; i++)
                if (p.Phase == Phase.Still ? p.Parts[i].Visible : p.WasVisible[i] || p.Shown) Seen(p.Parts[i], !hanging);
        }

        // The ground (the level's collision: no model of its own under a heap in the street) holds what lies on it.
        var floors = world.Colliders.Where(c => c.Solid && !c.Visible && !partOf.ContainsKey(c) && c.Bounds.Intersects(reach)).Select(c => c.Bounds).ToList();
        var dirs = new List<Vector3>();   // the 26 ways out of a box: faces, edges and corners (a mark on a broken edge)
        for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
            if (x != 0 || y != 0 || z != 0) dirs.Add(Vector3.Normalize(new Vector3(x, y, z)));
        foreach (var (who, name, box) in things)
        {
            var near = new Aabb(box.Min - new Vector3(FloatGap), box.Max + new Vector3(FloatGap));
            Vector3 from = box.Center, half = box.Size * 0.5f;
            bool held = false;
            foreach (var (other, b) in boxes)
                if (other != who && b.Intersects(near)) { held = true; break; }
            foreach (var b in floors)
                if (!held && b.Min.Y <= box.Center.Y && b.Max.Y >= box.Min.Y - FloatGap && b.Intersects(near)) held = true;   // (on it, or sunk in it: the street's hidden terrain block stands 3.7 m over the drawn street)
            for (int k = 0; !held && k < models.Count; k++)
            {
                var (other, model, b, turn) = models[k];
                if (other == who || !b.Intersects(near)) continue;
                foreach (var dir in dirs)
                    if (ModelLibrary.RayHitsFitted(model, b, turn, from, dir, MathF.Abs(half.X * dir.X) + MathF.Abs(half.Y * dir.Y) + MathF.Abs(half.Z * dir.Z) + FloatGap)) { held = true; break; }
            }
            if (!held) found.Add($"{name} at {from.X:0.0} {from.Y:0.0} {from.Z:0.0}");
        }
        return found;
    }
}
