using System.Numerics;
using Raylib_cs;
using RelicEngine.Game;
using static Raylib_cs.Raylib;

namespace RelicEngine.Editor;

/// <summary>
/// The reach ruler: while you place, move or pick a solid thing, a measuring stick beside it shows how
/// high its top is above the ground the player would stand on, and whether the player can get up there:
/// walk up, jump up, jump-grab-and-climb, or too high. The numbers come from GameSettings, so the ruler
/// stays right when the jump or the climbing changes.
/// </summary>
public sealed partial class EditorScene
{
    public enum ReachKind { Walk, Jump, Climb, NeedsClimb, TooHigh }

    /// <summary>How high the player can jump (feet), from the jump speed and gravity.</summary>
    public static float JumpReach => GameSettings.JumpVelocity * GameSettings.JumpVelocity / (2f * MathF.Abs(GameSettings.JumpGravity)) - 0.05f;

    /// <summary>Can the player get on top of something this high (above where they stand)?</summary>
    public static (ReachKind Kind, string Words) ReachFor(float height, bool climbable)
    {
        if (height <= GameSettings.StepHeight) return (ReachKind.Walk, "walk up");
        if (height <= JumpReach) return (ReachKind.Jump, "jump up");
        if (height <= GameSettings.LedgeGrabMaxHeight)
            return climbable ? (ReachKind.Climb, "jump, grab the edge, climb up")
                             : (ReachKind.NeedsClimb, "too high to jump: turn on Climb");
        return (ReachKind.TooHigh, climbable ? "too high to grab: add a ledge on the way up" : "too high to get up");
    }

    struct ReachInfo
    {
        public Vector3 Foot, Top;   // the measuring stick, from the ground beside the thing to its top
        public float Height;
        public ReachKind Kind;
        public string Words;
    }

    ReachInfo? reach;

    /// <summary>What the ruler measures right now (for the self-test).</summary>
    internal (float Height, ReachKind Kind)? TestReach => reach is ReachInfo r ? (r.Height, r.Kind) : null;

    static Color ReachColor(ReachKind k) => k switch
    {
        ReachKind.Walk or ReachKind.Jump => Theme.Good,
        ReachKind.Climb => Theme.Hex(0xE0A030),
        _ => Theme.Danger,
    };

    /// <summary>Works out what to measure: the thing being placed, or the one picked / being moved.</summary>
    void UpdateReach()
    {
        reach = null;
        if (looking || dialog != Dialog.None) return;
        BoundingBox box;
        bool climbable;
        if (EditorSession.Tool == Tool.Stamp)
        {
            if (!stampValid || StampEntry is not PaletteEntry entry) return;
            var scratch = new LevelData { PlayerSpawn = new[] { 0f, -5000f, 0f }, WaterLevel = L.WaterLevel };
            List<Sel> added;
            try { added = entry.Add(scratch, stampPoint); }
            catch (Exception) { return; }
            if (!OneSolid(scratch, added, out box, out climbable)) return;
            box = Turned(box, stampPoint, stampTurn);
        }
        else if (EditorSession.Tool == Tool.Select && drag is Drag.None or Drag.Pending or Drag.Move)
        {
            var sel = Selection.ToList();
            if (sel.Count != 1) return;
            if (!OneSolid(L, sel, out box, out climbable)) return;
        }
        else return;

        Vector3 size = box.Max - box.Min;
        if (size.X * size.Z >= 900f && size.Y <= 2f) return;   // the level's ground
        if (Measure(box, out var info, climbable)) reach = info;
    }

    /// <summary>
    /// The one solid thing among these. Groups (kits, several picked) get no ruler: their pieces are
    /// steps for each other, which one measurement from the ground can't show.
    /// </summary>
    static bool OneSolid(LevelData l, List<Sel> sels, out BoundingBox box, out bool climbable)
    {
        box = default;
        climbable = false;
        int solid = 0;
        foreach (var s in sels)
        {
            if (!LevelItems.Exists(l, s) || LevelItems.Thing(l, s) is not ThingData t || !t.Solid) continue;
            box = LevelItems.Bounds(l, s);
            climbable = t.Climbable;
            solid++;
        }
        return solid == 1;
    }

    /// <summary>The box after the R key's quarter turns around the stamp point (as the ghost is drawn).</summary>
    static BoundingBox Turned(BoundingBox b, Vector3 about, int turns)
    {
        if (turns % 2 == 0) return b;
        Vector3 c = (b.Min + b.Max) / 2 - about, h = (b.Max - b.Min) / 2;
        for (int i = 0; i < turns; i++) c = new Vector3(-c.Z, c.Y, c.X);
        Vector3 center = about + c, half = new(h.Z, h.Y, h.X);
        return new BoundingBox(center - half, center + half);
    }

    /// <summary>Finds the ground right beside the box (the easiest side to get up from) and measures.</summary>
    bool Measure(BoundingBox b, out ReachInfo info, bool climbable)
    {
        info = default;
        Vector3 c = (b.Min + b.Max) / 2;
        float top = b.Max.Y;
        const float Out = 0.55f;   // where the player would stand: a body's width out from the side
        Vector3[] sides =
        {
            new(b.Min.X - Out, 0f, c.Z), new(b.Max.X + Out, 0f, c.Z),
            new(c.X, 0f, b.Min.Z - Out), new(c.X, 0f, b.Max.Z + Out),
        };
        // The stick stands a little out from the side, so it isn't hidden in the wall (or its stone lip).
        const float StickOut = 0.3f;
        Vector3[] edges =
        {
            new(b.Min.X - StickOut, 0f, c.Z), new(b.Max.X + StickOut, 0f, c.Z), new(c.X, 0f, b.Min.Z - StickOut), new(c.X, 0f, b.Max.Z + StickOut),
        };
        float best = float.MinValue;
        int bestSide = -1;
        float camBias = float.MaxValue;
        for (int i = 0; i < 4; i++)
        {
            var from = new Vector3(sides[i].X, top - 0.02f, sides[i].Z);
            float ground;
            if (world.Raycast(from, -Vector3.UnitY, 80f, out float d, out _, col => col.Solid && col.Style != LedgeLips.Style))
                ground = from.Y - d;
            else if (L.WaterLevel == null) ground = 0f;    // the endless floor at 0
            else continue;                                 // water: nowhere to stand
            if (top - ground < 0.02f) continue;
            // Highest ground wins (that's where it's easiest to get up from); on a tie, the side facing the camera.
            float toCam = Vector3.DistanceSquared(new Vector3(sides[i].X, 0, sides[i].Z), new Vector3(cam.Position.X, 0, cam.Position.Z));
            if (ground > best + 0.05f || (MathF.Abs(ground - best) <= 0.05f && toCam < camBias))
            {
                best = ground;
                bestSide = i;
                camBias = toCam;
            }
        }
        if (bestSide < 0) return false;
        float height = top - best;
        var (kind, words) = ReachFor(height, climbable);
        Vector3 e = edges[bestSide];
        info = new ReachInfo
        {
            Foot = new Vector3(e.X, best, e.Z),
            Top = new Vector3(e.X, top, e.Z),
            Height = height,
            Kind = kind,
            Words = words,
        };
        return true;
    }

    /// <summary>The measuring stick in the 3D view: a line with a tick every meter.</summary>
    void DrawReachRuler3D()
    {
        if (reach is not ReachInfo r) return;
        Color col = ReachColor(r.Kind);
        // Thickness that reads at any zoom: a fixed size on screen, more or less.
        float w = Math.Clamp(Vector3.Distance(cam.Position, (r.Foot + r.Top) / 2) * 0.0035f, 0.02f, 0.25f);
        Vector3 side = new(cam.Position.X - r.Foot.X, 0f, cam.Position.Z - r.Foot.Z);
        side = side.LengthSquared() > 1e-6f ? Vector3.Normalize(side) : Vector3.UnitZ;
        Vector3 across = Vector3.Cross(side, Vector3.UnitY);
        float tick = w * 7f;
        Rlgl.DrawRenderBatchActive();
        Rlgl.DisableDepthTest();
        DrawCylinderEx(r.Foot, r.Top, w, w, 6, Theme.Fade(col, 0.95f));
        DrawCylinderEx(r.Foot - across * tick, r.Foot + across * tick, w, w, 6, col);
        DrawCylinderEx(r.Top - across * tick, r.Top + across * tick, w, w, 6, col);
        for (float m = 1f; m < r.Height - 0.05f; m += 1f)
        {
            Vector3 t = r.Foot + Vector3.UnitY * m;
            DrawCylinderEx(t - across * tick * 0.55f, t + across * tick * 0.55f, w * 0.7f, w * 0.7f, 6, Theme.Fade(col, 0.85f));
        }
        // How high a jump-and-grab reaches from the ground: a dotted band beside the stick.
        if (r.Kind is ReachKind.Climb or ReachKind.NeedsClimb or ReachKind.TooHigh)
        {
            Vector3 off = across * tick * 1.3f;
            float lo = GameSettings.LedgeGrabMinHeight, hi = MathF.Min(GameSettings.LedgeGrabMaxHeight, r.Height);
            for (float m = lo; m < hi; m += 0.2f)
                DrawCylinderEx(r.Foot + off + Vector3.UnitY * m, r.Foot + off + Vector3.UnitY * MathF.Min(m + 0.1f, hi), w * 0.6f, w * 0.6f, 5,
                               Theme.Fade(Theme.Hex(0xE0A030), 0.8f));
        }
        Rlgl.DrawRenderBatchActive();
        Rlgl.EnableDepthTest();
    }

    /// <summary>The ruler's words, next to the stick: "1.6 m · jump up".</summary>
    void DrawReachLabel()
    {
        if (reach is not ReachInfo r || !InFront(r.Top)) return;
        // At the foot of the stick: the bubble sits above the thing, so this stays clear of it.
        Vector2 a = GetWorldToScreen(r.Foot + Vector3.UnitY * MathF.Min(0.4f, r.Height / 2), cam);
        Color col = ReachColor(r.Kind);
        string text = $"{r.Height:0.0} m  ·  {r.Words}";
        float tw = Ui.Measure(text, 13, true) + 36;
        var box = new Rectangle(a.X + 14, a.Y - 13, tw, 26);
        if (box.X + box.Width > GetScreenWidth() - M || (lastBubble is Rectangle lb && CheckCollisionRecs(box, lb))) box.X = a.X - 14 - tw;
        Ui.Shadow(box, 13f, 6);
        Ui.RoundFill(box, Theme.Fade(Theme.Note, 235 / 255f), 13f);
        Ui.RoundLine(box, col, 13f, 1.5f);
        Ui.DrawIcon(r.Kind is ReachKind.Walk or ReachKind.Jump or ReachKind.Climb ? Icon.Up : Icon.Warning, box.X + 15, box.Y + 13, 12, col);
        Ui.Text(text, box.X + 27, box.Y + 5, 13, Theme.Text, bold: true);
    }
}
