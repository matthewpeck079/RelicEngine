using System.Numerics;
using Raylib_cs;
using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>Every kind of thing a level holds.</summary>
public enum Kind { Box, Decor, Glint, Treasure, Spawn, Lane, Rpg, Plane, Guard, Ammo }

/// <summary>A reference to one thing in the level: its kind and its index in that list.</summary>
public readonly record struct Sel(Kind Kind, int Index);

/// <summary>
/// A grab point on the selected thing. Axis handles (a colored cube) stretch along one axis;
/// free handles (a white ball) move a single point, like a rope point or a boat route end.
/// </summary>
public sealed record Handle(Vector3 Position, Vector3 Axis, Action<Vector3> Apply, Color Color, string Hint);

/// <summary>What the editor can do with each kind of thing: find, name, bound, move, resize, copy, delete.</summary>
public static class LevelItems
{
    static Vector3 V(float[]? a) => LevelLoader.ToVector3(a);

    static float[] Fix3(float[]? a)
    {
        if (a is { Length: >= 3 }) return a;
        var r = new float[3];
        if (a != null) Array.Copy(a, r, Math.Min(a.Length, 3));
        return r;
    }

    static void Add(float[] a, Vector3 d) { a[0] += d.X; a[1] += d.Y; a[2] += d.Z; }

    public static float WaterY(LevelData l) => l.WaterLevel ?? 0f;

    /// <summary>Everything in the level, in outliner order.</summary>
    public static IEnumerable<Sel> All(LevelData l)
    {
        yield return new Sel(Kind.Spawn, 0);
        for (int i = 0; i < l.Boxes.Count; i++) yield return new Sel(Kind.Box, i);
        for (int i = 0; i < l.Decor.Count; i++) yield return new Sel(Kind.Decor, i);
        for (int i = 0; i < l.Glints.Count; i++) yield return new Sel(Kind.Glint, i);
        for (int i = 0; i < l.Treasures.Count; i++) yield return new Sel(Kind.Treasure, i);
        for (int i = 0; i < l.Guards.Count; i++) yield return new Sel(Kind.Guard, i);
        for (int i = 0; i < l.AmmoPickups.Count; i++) yield return new Sel(Kind.Ammo, i);
        if (l.EnemyWaves != null)
            for (int i = 0; i < l.EnemyWaves.Lanes.Count; i++) yield return new Sel(Kind.Lane, i);
        if (l.RpgAmbush != null) yield return new Sel(Kind.Rpg, 0);
        if (l.RescuePlane != null) yield return new Sel(Kind.Plane, 0);
    }

    public static bool Exists(LevelData l, Sel s) => s.Kind switch
    {
        Kind.Box => s.Index < l.Boxes.Count,
        Kind.Decor => s.Index < l.Decor.Count,
        Kind.Glint => s.Index < l.Glints.Count,
        Kind.Treasure => s.Index < l.Treasures.Count,
        Kind.Spawn => true,
        Kind.Guard => s.Index < l.Guards.Count,
        Kind.Ammo => s.Index < l.AmmoPickups.Count,
        Kind.Lane => l.EnemyWaves != null && s.Index < l.EnemyWaves.Lanes.Count,
        Kind.Rpg => l.RpgAmbush != null,
        Kind.Plane => l.RescuePlane != null,
        _ => false,
    } && s.Index >= 0;

    // ---------------------------------------------------------------- events, in plain words

    public enum EventKind { None, Message, Checkpoint, LevelEnd, Collapse }

    public static EventKind EventOf(ThingData t) =>
        !string.IsNullOrWhiteSpace(t.GoToLevel) ? EventKind.LevelEnd
        : t.Checkpoint ? EventKind.Checkpoint
        : !string.IsNullOrWhiteSpace(t.Collapse) ? EventKind.Collapse
        : !string.IsNullOrWhiteSpace(t.Say) ? EventKind.Message
        : EventKind.None;

    public static string EventName(ThingData t) => EventOf(t) switch
    {
        EventKind.Message => "Message",
        EventKind.Checkpoint => "Checkpoint",
        EventKind.LevelEnd => "Level end",
        EventKind.Collapse => "Collapse",
        _ => "Event zone",
    };

    public static Color EventColor(ThingData t) => EventOf(t) switch
    {
        EventKind.Checkpoint => Theme.Hex(0x5CCB72),
        EventKind.LevelEnd => Theme.Hex(0xF0A73C),
        EventKind.Collapse => CollapseColor,
        _ => Theme.Hex(0xB07CE8),
    };

    /// <summary>Crumbling and collapsing things (and the zones that set collapses off) are marked in this color.</summary>
    public static readonly Color CollapseColor = Theme.Hex(0xD9653B);

    /// <summary>Every collapse group named in the level (things that are part of one, and triggers).</summary>
    public static string[] Groups(LevelData l) =>
        l.Boxes.Select(b => b.Group).Concat(l.Boxes.Select(b => b.Collapse)).Concat(l.Decor.Select(d => d.Collapse))
         .Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g!.Trim()).Distinct().OrderBy(g => g).ToArray();

    /// <summary>How it crumbles, in plain words (or "" if it doesn't).</summary>
    public static string CrumbleSentence(ThingData t)
    {
        string how = t.Crumble switch
        {
            "after" => $"It crumbles {Delay(t.CrumbleDelay ?? GameSettings.CrumbleAfterDelay)} after the player jumps off or climbs past it.",
            "hold" => $"It starts to shake when the player gets on it and falls {Delay(t.CrumbleDelay ?? GameSettings.CrumbleHoldDelay)} later.",
            _ => "",
        };
        if (!string.IsNullOrWhiteSpace(t.Group)) how = (how + $" Part of the \"{t.Group}\" collapse.").Trim();
        return how;
    }

    static string Delay(float s) => s < 1f ? $"{s:0.##} s" : $"{s:0.#} seconds";

    /// <summary>What happens, as a sentence: "The words "Look out!" appear on screen."</summary>
    public static string EventSentence(ThingData t) => EventOf(t) switch
    {
        EventKind.Message => Hud.Lines(t.Say) is { Count: > 1 } lines
            ? $"A conversation of {lines.Count} lines plays, one after another, starting \"{lines[0]}\"{(t.Once ? " (the first time only)" : "")}."
            : $"The words \"{t.Say?.Trim()}\" appear on screen{(t.Once ? " (the first time only)" : "")}.",
        EventKind.Checkpoint => "The game is saved here: if the player dies, they come back to this spot.",
        EventKind.LevelEnd => $"The game goes to {Pretty(Path.GetFileNameWithoutExtension(t.GoToLevel ?? ""))}"
                              + (string.IsNullOrWhiteSpace(t.CutsceneText) ? "." : $", showing \"{t.CutsceneText}\" while it loads."),
        EventKind.Collapse => $"The \"{t.Collapse}\" collapse is set off: every piece in it shakes, then falls, top first{(t.Once ? "" : " (every time)")}.",
        _ => "Nothing happens.",
    };

    public static string Name(LevelData l, Sel s)
    {
        switch (s.Kind)
        {
            case Kind.Box:
            {
                var b = l.Boxes[s.Index];
                string what = !string.IsNullOrEmpty(b.Model) ? Pretty(b.Model) : b.Style switch
                {
                    "rock" => "Boulder", "tree" => "Tree", "ruin" => "Ruin",
                    _ => !b.Solid && b.Hidden ? EventName(b) : b.Hidden ? "Invisible wall" : "Box",
                };
                return b.Tag.Length > 0 ? $"{what}  ·  {b.Tag}" : what;
            }
            case Kind.Decor:
            {
                var d = l.Decor[s.Index];
                return d.Shape == "model" && !string.IsNullOrEmpty(d.Model) ? Pretty(d.Model) + "  (scenery)" : Pretty(d.Shape);
            }
            case Kind.Glint: return $"Hidden treasure {s.Index + 1}";
            case Kind.Treasure: return $"Treasure {s.Index + 1}";
            case Kind.Guard: return $"Enemy {s.Index + 1}  ·  {l.Guards[s.Index].Type}";
            case Kind.Ammo: return $"Ammo {s.Index + 1}";
            case Kind.Spawn: return "Player start";
            case Kind.Lane: return $"Enemy boat route {s.Index + 1}";
            case Kind.Rpg: return "RPG boat";
            case Kind.Plane: return "Rescue plane";
        }
        return "?";
    }

    public static string Pretty(string name)
    {
        string t = name.Replace('_', ' ').Replace('-', ' ');
        return t.Length == 0 ? t : char.ToUpperInvariant(t[0]) + t[1..];
    }

    /// <summary>A color per kind, used for the outliner dots and the 3D markers.</summary>
    public static Color KindColor(LevelData l, Sel s) => s.Kind switch
    {
        Kind.Box => l.Boxes[s.Index].HasBehavior ? EventColor(l.Boxes[s.Index])
                  : l.Boxes[s.Index].Hidden ? Theme.Hex(0x47B5C9) : Theme.Hex(0xA89F8A),
        Kind.Guard => Theme.Hex(0xE5534B),
        Kind.Ammo => Theme.Hex(0x9AAF5C),
        Kind.Decor => Theme.Hex(0x6FA35A),
        Kind.Glint or Kind.Treasure => Theme.Hex(0xF2C14E),
        Kind.Spawn => Theme.Hex(0x5DBB63),
        Kind.Lane => Theme.Hex(0xE88B3D),
        Kind.Rpg => Theme.Hex(0xD9534F),
        Kind.Plane => Theme.Hex(0x4C8DF6),
        _ => Theme.Text,
    };

    // ---------------------------------------------------------------- shapes

    public static BoundingBox Bounds(LevelData l, Sel s)
    {
        switch (s.Kind)
        {
            case Kind.Box: return ToBox(l.Boxes[s.Index].Bounds());
            case Kind.Decor: return DecorBounds(l.Decor[s.Index]);
            case Kind.Guard:
            {
                Vector3 p = V(l.Guards[s.Index].Position);
                return new BoundingBox(p + new Vector3(-0.4f, 0, -0.4f), p + new Vector3(0.4f, 1.85f, 0.4f));
            }
            case Kind.Ammo:
            {
                Vector3 p = V(l.AmmoPickups[s.Index]);
                return new BoundingBox(p + new Vector3(-0.3f, 0, -0.2f), p + new Vector3(0.3f, 0.35f, 0.2f));
            }
            case Kind.Glint: return Around(V(l.Glints[s.Index]) + new Vector3(0, 0.15f, 0), 0.3f);
            case Kind.Treasure: return Around(V(l.Treasures[s.Index]) + new Vector3(0, 0.3f, 0), 0.35f);
            case Kind.Spawn:
            {
                Vector3 p = V(l.PlayerSpawn);
                return new BoundingBox(p + new Vector3(-0.35f, 0, -0.35f), p + new Vector3(0.35f, 1.8f, 0.35f));
            }
            case Kind.Lane:
            {
                var lane = l.EnemyWaves!.Lanes[s.Index];
                return AroundPoints(new[] { Flat(lane.From, l), Flat(lane.To, l) }, 1.5f);
            }
            case Kind.Rpg: return AroundPoints(new[] { Flat(l.RpgAmbush!.From, l), Flat(l.RpgAmbush.To, l) }, 1.5f);
            case Kind.Plane:
            {
                var pts = l.RescuePlane!.ApproachPath.Select(V).ToArray();
                return pts.Length > 0 ? AroundPoints(pts, 1f) : Around(Vector3.Zero, 1f);
            }
        }
        return Around(Vector3.Zero, 0.5f);
    }

    /// <summary>A boat route end (x, z) on the water.</summary>
    public static Vector3 Flat(float[] xz, LevelData l)
        => new(xz.ElementAtOrDefault(0), WaterY(l), xz.ElementAtOrDefault(1));

    static BoundingBox Around(Vector3 c, float r) => new(c - new Vector3(r), c + new Vector3(r));

    static BoundingBox AroundPoints(IEnumerable<Vector3> pts, float pad)
    {
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        foreach (var p in pts) { mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p); }
        return new BoundingBox(mn - new Vector3(pad), mx + new Vector3(pad));
    }

    /// <summary>How a decor shape's position relates to its box: center, bottom (base) or top.</summary>
    enum Anchor { Center, Base, Top }

    static Anchor SizeAnchor(string shape) => shape switch
    {
        "model" => Anchor.Base,
        "waterfall" => Anchor.Top,
        _ => Anchor.Center,
    };

    public static bool UsesSize(string shape) => DecorData.UsesSize(shape);
    public static bool UsesPoints(string shape) => DecorData.UsesPoints(shape);
    public static bool UsesRadius(string shape) => DecorData.UsesRadius(shape);

    public static BoundingBox ToBox(RelicEngine.Core.Aabb a) => new(a.Min, a.Max);
    public static BoundingBox DecorBounds(DecorData d) => ToBox(d.Bounds());

    /// <summary>The thing's shared properties (solid, climbable, what happens on touch), if it has them.</summary>
    public static ThingData? Thing(LevelData l, Sel s) => s.Kind switch
    {
        Kind.Box => l.Boxes[s.Index],
        Kind.Decor => l.Decor[s.Index],
        _ => null,
    };

    /// <summary>
    /// A quarter turn: models, rocks and trees turn; boxes swap width and depth so collision turns too;
    /// paths turn round their middle. Returns false for things that don't turn.
    /// </summary>
    public static bool Rotate(LevelData l, Sel s)
    {
        switch (s.Kind)
        {
            case Kind.Box:
            {
                var b = l.Boxes[s.Index];
                b.Size = Fix3(b.Size);
                (b.Size[0], b.Size[2]) = (b.Size[2], b.Size[0]);
                b.Turn = ((b.Turn ?? (b.Flip == true ? 2 : 0)) + 1) % 4;
                return true;
            }
            case Kind.Decor:
            {
                var d = l.Decor[s.Index];
                if (UsesPoints(d.Shape) && d.Points.Count > 0)
                {
                    var box = DecorBounds(d);
                    Vector3 c = (box.Min + box.Max) * 0.5f;
                    for (int i = 0; i < d.Points.Count; i++)
                    {
                        var p = Fix3(d.Points[i]);
                        float dx = p[0] - c.X, dz = p[2] - c.Z;
                        d.Points[i] = new[] { c.X - dz, p[1], c.Z + dx };
                    }
                    return true;
                }
                if (UsesSize(d.Shape))
                {
                    d.Size = Fix3(d.Size);
                    (d.Size[0], d.Size[2]) = (d.Size[2], d.Size[0]);
                }
                d.Turn = ((d.Turn ?? (d.Flip == true ? 2 : 0)) + 1) % 4;
                return true;
            }
            case Kind.Spawn:
                // A quarter turn of which way the player faces when the level starts.
                l.PlayerSpawnYawDegrees = ((MathF.Round(l.PlayerSpawnYawDegrees / 90f) * 90f + 90f) % 360f + 360f) % 360f;
                return true;
        }
        return false;
    }

    // ---------------------------------------------------------------- editing

    public static void Move(LevelData l, Sel s, Vector3 d)
    {
        switch (s.Kind)
        {
            case Kind.Box: l.Boxes[s.Index].Position = Fix3(l.Boxes[s.Index].Position); Add(l.Boxes[s.Index].Position, d); break;
            case Kind.Decor:
            {
                var item = l.Decor[s.Index];
                item.Position = Fix3(item.Position);
                Add(item.Position, d);
                for (int i = 0; i < item.Points.Count; i++) { item.Points[i] = Fix3(item.Points[i]); Add(item.Points[i], d); }
                break;
            }
            case Kind.Glint: l.Glints[s.Index] = Fix3(l.Glints[s.Index]); Add(l.Glints[s.Index], d); break;
            case Kind.Treasure: l.Treasures[s.Index] = Fix3(l.Treasures[s.Index]); Add(l.Treasures[s.Index], d); break;
            case Kind.Guard: l.Guards[s.Index].Position = Fix3(l.Guards[s.Index].Position); Add(l.Guards[s.Index].Position, d); break;
            case Kind.Ammo: l.AmmoPickups[s.Index] = Fix3(l.AmmoPickups[s.Index]); Add(l.AmmoPickups[s.Index], d); break;
            case Kind.Spawn: l.PlayerSpawn = Fix3(l.PlayerSpawn); Add(l.PlayerSpawn, d); break;
            case Kind.Lane:
            {
                var lane = l.EnemyWaves!.Lanes[s.Index];
                MoveXZ(lane.From = Fix2(lane.From), d); MoveXZ(lane.To = Fix2(lane.To), d);
                break;
            }
            case Kind.Rpg:
                MoveXZ(l.RpgAmbush!.From = Fix2(l.RpgAmbush.From), d); MoveXZ(l.RpgAmbush.To = Fix2(l.RpgAmbush.To), d);
                break;
            case Kind.Plane:
                for (int i = 0; i < l.RescuePlane!.ApproachPath.Count; i++)
                {
                    l.RescuePlane.ApproachPath[i] = Fix3(l.RescuePlane.ApproachPath[i]);
                    Add(l.RescuePlane.ApproachPath[i], d);
                }
                break;
        }
    }

    static float[] Fix2(float[]? a)
    {
        if (a is { Length: >= 2 }) return a;
        var r = new float[2];
        if (a != null) Array.Copy(a, r, Math.Min(a.Length, 2));
        return r;
    }

    static void MoveXZ(float[] a, Vector3 d) { a[0] += d.X; a[1] += d.Z; }

    /// <summary>The grab points for the selected thing.</summary>
    public static List<Handle> Handles(LevelData l, Sel s)
    {
        var list = new List<Handle>();
        switch (s.Kind)
        {
            case Kind.Box:
            {
                var b = l.Boxes[s.Index];
                SizeHandles(list, () => Bounds(l, s), (mn, mx) =>
                {
                    b.Position = new[] { (mn.X + mx.X) / 2, (mn.Y + mx.Y) / 2, (mn.Z + mx.Z) / 2 };
                    b.Size = new[] { mx.X - mn.X, mx.Y - mn.Y, mx.Z - mn.Z };
                });
                break;
            }
            case Kind.Decor:
            {
                var d = l.Decor[s.Index];
                if (UsesSize(d.Shape))
                {
                    var anchor = SizeAnchor(d.Shape);
                    SizeHandles(list, () => DecorBounds(d), (mn, mx) =>
                    {
                        float y = anchor switch { Anchor.Base => mn.Y, Anchor.Top => mx.Y, _ => (mn.Y + mx.Y) / 2 };
                        d.Position = new[] { (mn.X + mx.X) / 2, y, (mn.Z + mx.Z) / 2 };
                        d.Size = new[] { mx.X - mn.X, mx.Y - mn.Y, mx.Z - mn.Z };
                    });
                }
                if (UsesRadius(d.Shape))
                {
                    Vector3 p = V(d.Position);
                    list.Add(new Handle(p + new Vector3(d.Radius, 0.05f, 0), Vector3.UnitX,
                        delta => d.Radius = MathF.Max(0.05f, d.Radius + delta.X), Theme.AxisX, "Drag to change the radius"));
                    if (d.Shape is "cylinder" or "cone")
                        list.Add(new Handle(p + new Vector3(0, d.Height, 0), Vector3.UnitY,
                            delta => d.Height = MathF.Max(0.01f, d.Height + delta.Y), Theme.AxisY, "Drag to change the height"));
                }
                if (UsesPoints(d.Shape))
                    for (int i = 0; i < d.Points.Count; i++)
                    {
                        int k = i;
                        list.Add(new Handle(V(d.Points[k]), Vector3.Zero, delta =>
                        {
                            d.Points[k] = Fix3(d.Points[k]);
                            Add(d.Points[k], delta);
                        }, Theme.Text, $"Point {k + 1}: drag to move it (Shift: up / down)"));
                    }
                break;
            }
            case Kind.Lane:
            {
                var lane = l.EnemyWaves!.Lanes[s.Index];
                list.Add(new Handle(Flat(lane.From, l), Vector3.Zero, d => MoveXZ(lane.From = Fix2(lane.From), d), Theme.Hex(0xE88B3D), "Where the boat starts (far out at sea)"));
                list.Add(new Handle(Flat(lane.To, l), Vector3.Zero, d => MoveXZ(lane.To = Fix2(lane.To), d), Theme.Good, "Where the boat stops"));
                break;
            }
            case Kind.Rpg:
            {
                var r = l.RpgAmbush!;
                list.Add(new Handle(Flat(r.From, l), Vector3.Zero, d => MoveXZ(r.From = Fix2(r.From), d), Theme.Hex(0xE88B3D), "Where the RPG boat starts"));
                list.Add(new Handle(Flat(r.To, l), Vector3.Zero, d => MoveXZ(r.To = Fix2(r.To), d), Theme.Danger, "Where it stops and fires"));
                break;
            }
            case Kind.Plane:
            {
                var path = l.RescuePlane!.ApproachPath;
                for (int i = 0; i < path.Count; i++)
                {
                    int k = i;
                    list.Add(new Handle(V(path[k]), Vector3.Zero, d => { path[k] = Fix3(path[k]); Add(path[k], d); },
                        k == path.Count - 1 ? Theme.Good : Theme.AxisZ,
                        k == path.Count - 1 ? "Where the plane stops" : $"Flight path point {k + 1}"));
                }
                break;
            }
        }
        return list;
    }

    /// <summary>Six colored cubes on the faces of a box: drag one to stretch that side.</summary>
    static void SizeHandles(List<Handle> list, Func<BoundingBox> get, Action<Vector3, Vector3> set)
    {
        var b = get();
        Vector3 c = (b.Min + b.Max) * 0.5f, half = (b.Max - b.Min) * 0.5f;
        Vector3[] axes = { Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ };
        Color[] colors = { Theme.AxisX, Theme.AxisY, Theme.AxisZ };
        string[] names = { "width", "height", "depth" };
        for (int a = 0; a < 3; a++)
            foreach (int sign in new[] { 1, -1 })
            {
                int axis = a, sg = sign;
                Vector3 pos = c + axes[a] * sign * Comp(half, a);
                list.Add(new Handle(pos, axes[a], delta =>
                {
                    var cur = get();
                    Vector3 mn = cur.Min, mx = cur.Max;
                    float d = Comp(delta, axis);
                    if (sg > 0) mx = With(mx, axis, MathF.Max(Comp(mx, axis) + d, Comp(mn, axis) + 0.05f));
                    else mn = With(mn, axis, MathF.Min(Comp(mn, axis) + d, Comp(mx, axis) - 0.05f));
                    set(mn, mx);
                }, colors[a], $"Drag to change the {names[a]}"));
            }
    }

    static float Comp(Vector3 v, int a) => a == 0 ? v.X : a == 1 ? v.Y : v.Z;
    static Vector3 With(Vector3 v, int a, float value) => a == 0 ? v with { X = value } : a == 1 ? v with { Y = value } : v with { Z = value };

    /// <summary>
    /// A copy, added at the end of its list (so other selected things keep their places), moved by offset.
    /// Returns the copy, or null for one-of-a-kind things (player start, RPG boat, plane).
    /// </summary>
    public static Sel? Duplicate(LevelData l, Sel s, Vector3 offset)
    {
        Sel? copy = s.Kind switch
        {
            Kind.Box => AddTo(l.Boxes, LevelLoader.CloneItem(l.Boxes[s.Index]), Kind.Box),
            Kind.Decor => AddTo(l.Decor, LevelLoader.CloneItem(l.Decor[s.Index]), Kind.Decor),
            Kind.Glint => AddTo(l.Glints, (float[])Fix3(l.Glints[s.Index]).Clone(), Kind.Glint),
            Kind.Treasure => AddTo(l.Treasures, (float[])Fix3(l.Treasures[s.Index]).Clone(), Kind.Treasure),
            Kind.Guard => AddTo(l.Guards, LevelLoader.CloneItem(l.Guards[s.Index]), Kind.Guard),
            Kind.Ammo => AddTo(l.AmmoPickups, (float[])Fix3(l.AmmoPickups[s.Index]).Clone(), Kind.Ammo),
            Kind.Lane => AddTo(l.EnemyWaves!.Lanes, LevelLoader.CloneItem(l.EnemyWaves.Lanes[s.Index]), Kind.Lane),
            _ => null,
        };
        if (copy is Sel c) Move(l, c, s.Kind == Kind.Lane ? offset * 4f : offset);
        return copy;
    }

    static Sel AddTo<T>(List<T> list, T item, Kind kind)
    {
        list.Add(item);
        return new Sel(kind, list.Count - 1);
    }

    /// <summary>Delete several things at once (highest index first, so the rest stay valid).</summary>
    public static void DeleteAll(LevelData l, IEnumerable<Sel> sels)
    {
        foreach (var s in sels.Where(CanDelete).Distinct().OrderByDescending(x => x.Index).ToList())
            if (Exists(l, s)) Delete(l, s);
    }

    public static bool CanDelete(Sel s) => s.Kind != Kind.Spawn;

    public static void Delete(LevelData l, Sel s)
    {
        switch (s.Kind)
        {
            case Kind.Box: l.Boxes.RemoveAt(s.Index); break;
            case Kind.Decor: l.Decor.RemoveAt(s.Index); break;
            case Kind.Glint: l.Glints.RemoveAt(s.Index); break;
            case Kind.Treasure: l.Treasures.RemoveAt(s.Index); break;
            case Kind.Guard: l.Guards.RemoveAt(s.Index); break;
            case Kind.Ammo: l.AmmoPickups.RemoveAt(s.Index); break;
            case Kind.Lane: l.EnemyWaves!.Lanes.RemoveAt(s.Index); break;
            case Kind.Rpg: l.RpgAmbush = null; break;
            case Kind.Plane: l.RescuePlane = null; break;
        }
    }

    /// <summary>The object the inspector shows for this thing.</summary>
    public static object? Target(LevelData l, Sel s) => s.Kind switch
    {
        Kind.Box => l.Boxes[s.Index],
        Kind.Decor => l.Decor[s.Index],
        Kind.Guard => l.Guards[s.Index],
        Kind.Lane => l.EnemyWaves!.Lanes[s.Index],
        Kind.Rpg => l.RpgAmbush,
        Kind.Plane => l.RescuePlane,
        _ => null,
    };
}
