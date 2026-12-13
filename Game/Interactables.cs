using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Things in a level you press E at (level things with "use": the prompt's words):
/// - "useSay": a line shown the first time (the photo, the books);
/// - "swing" + "hinge": a door. It swings open that many degrees about +y and shut again, every box with its tag
///   turning with it; its collision moves with it (and waits while you stand where it would go);
/// - "note": a page of text to read (Hud.DrawNote), the game frozen while it's open (GameScene);
/// - "toggles": switches a group on and off: boxes with that "toggledBy" are shown and lights lit only while it's on;
/// - "sets": a story flag the press sets; "needs": locked (says "lockedSay" or "It's locked.", rattles) until it's set;
/// - "hold": E held for HoldTime instead of pressed ("Hold E to ...", a bar filling);
/// - "carry": he picks up the decor with that tag from where "carryFrom" has it lie and puts it back where the level has
///   it, playing the pick-up and carry mocap (Interactables.Carry.cs); once, with its "sets" flag kept by a reload.
/// The nearest one you're at and facing gets the prompt; "open"/"close" and "on"/"off" in it swap as it changes.
/// </summary>
public sealed partial class Interactables : Entity
{
    sealed class Door
    {
        public required List<Collider> Parts;      // drawn turned (hidden from the level's own drawing)
        public required List<Collider> Solid;      // the parts in the world while it's at rest
        public required Vector3 Hinge;
        public required float Swing;
        public required Aabb Rest, Swung;          // its leaf's bounds either way
        public Collider? Blocker;                  // its collision while swung
        public bool Open, Pending;                 // Pending: its collision is waiting for the player to step clear
        public float T;                            // 0 at rest .. 1 swung
    }

    sealed class Use
    {
        public required ThingData Thing;
        public required Aabb Box;
        public string Words = "";
        public Door? Door;
        public bool Said;
        public CarryJob? Carry;
    }

    const float SwingTime = 0.6f;   // seconds for a door to swing open or shut
    const float Reach = 0.6f;       // how far round a thing you can use it from
    public const float HoldTime = 0.6f;   // seconds E is held for a "hold" thing
    float held;                     // how long E has been held at the current "hold" thing

    readonly List<Use> uses = new();
    readonly List<Door> doors = new();
    readonly Dictionary<string, List<Collider>> groups = new();
    readonly HashSet<string> groupsOn = new();
    // Story flags set by presses ("sets") that locked things wait for ("needs"): the story's own (StoryState.Flags), so a
    // zone's "sets" (after a talk) unlocks a door too; kept through a death and saved with the chapter.
    static HashSet<string> flags => StoryState.Flags;
    readonly PhysicsWorld world;
    readonly Player player;
    readonly LookPoints looks;
    readonly Func<WorldLighting?> lighting;
    Use? current;

    /// <summary>The prompt showing now ("open the door"), for scenarios and the play tool; null when there's none.</summary>
    public string? Prompt => current?.Words;
    public string? PromptKey => Prompt?.Replace(' ', '_');   // for scenarios, whose words split at spaces
    public int Uses { get; private set; }
    public int SwungDoors => doors.Count(d => d.Open);   // doors moved from how the level has them (open or shut)
    public bool IsOn(string group) => groupsOn.Contains(group);
    public int GroupsOn => groupsOn.Count;
    public string FlagNames => string.Join(",", flags.Order());   // for scenarios: use.FlagNames (Probe ignores case, so not "Flags")

    public Interactables(LevelData level, PhysicsWorld world, List<Collider> drawOnly, Player player, LookPoints looks, Func<WorldLighting?> lighting)
    {
        this.world = world;
        this.player = player;
        this.looks = looks;
        this.lighting = lighting;
        DecorRenderer.Hidden.Clear();
        var all = world.Colliders.Concat(drawOnly).ToList();
        foreach (var c in all)
            if (c.Data is ThingData { ToggledBy: { Length: > 0 } g })
            {
                c.Visible = false;
                (groups.TryGetValue(g, out var list) ? list : groups[g] = new()).Add(c);
            }
        foreach (var b in level.Boxes.Where(b => !string.IsNullOrEmpty(b.Use)))
        {
            var use = new Use { Thing = b, Box = b.Bounds(), Words = b.Use! };
            if (b.Swing is float swing && swing != 0f)
            {
                var parts = all.Where(c => c.Data == b || (b.Tag.Length > 0 && c.Data is ThingData t && t.Tag == b.Tag)).ToList();
                foreach (var p in parts) p.Visible = false;
                var rest = b.Bounds();
                Vector3 size = rest.Size, ctr = rest.Center;
                bool alongX = size.X >= size.Z;
                float end = b.Hinge == "max" ? 1f : -1f;
                var hinge = alongX ? new Vector3(ctr.X + end * size.X / 2f, ctr.Y, ctr.Z) : new Vector3(ctr.X, ctr.Y, ctr.Z + end * size.Z / 2f);
                var door = new Door
                {
                    Parts = parts, Solid = parts.Where(world.Colliders.Contains).ToList(), Hinge = hinge, Swing = swing,
                    Rest = rest, Swung = Turned(rest, hinge, swing),
                };
                doors.Add(door);
                use.Door = door;
            }
            if (b.Carry is { Length: > 0 } carry)
            {
                if (b.Sets is { Length: > 0 } done && flags.Contains(done)) continue;   // put back already: stays where the level has it, no prompt
                var decor = level.Decor.FirstOrDefault(d => d.Tag == carry && d.Shape == "model");
                if (decor == null || b.CarryFrom is not { Length: 5 } || b.CarryStands is not { Length: 4 }) continue;
                use.Carry = new CarryJob(decor, b.CarryFrom, b.CarryStands);
                DecorRenderer.Hidden.Add(decor);   // drawn by the job (on the floor) until it's back
            }
            uses.Add(use);
        }
    }

    /// <summary>The bounds of a box turned about +y through a point (exact for quarter turns).</summary>
    static Aabb Turned(Aabb box, Vector3 about, float degrees)
    {
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * MathF.PI / 180f);
        Vector3 mn = new(float.MaxValue), mx = new(float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? box.Min.X : box.Max.X, (i & 2) == 0 ? box.Min.Y : box.Max.Y, (i & 4) == 0 ? box.Min.Z : box.Max.Z);
            var p = about + Vector3.Transform(corner - about, q);
            mn = Vector3.Min(mn, p); mx = Vector3.Max(mx, p);
        }
        return new Aabb(mn, mx);
    }

    public override void Update(float dt)
    {
        foreach (var d in doors)
        {
            d.T = Math.Clamp(d.T + (d.Open ? dt : -dt) / SwingTime, 0f, 1f);
            if (d.Pending) Settle(d);
        }

        if (carrying != null) { StepCarry(dt); return; }
        current = null;
        if (player.IsDead) return;
        var body = Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight);
        float best = float.MaxValue;
        foreach (var u in uses)
        {
            var box = u.Door is { Open: true } d ? d.Swung : u.Door?.Rest ?? u.Box;
            var pad = new Vector3(Reach);
            if (!body.Intersects(new Aabb(box.Min - pad, box.Max + pad))) continue;
            var to = box.Center - player.Position;
            to.Y = 0f;
            float dist = to.Length();
            if (dist > 0.3f && Vector3.Dot(player.Facing, to / dist) < 0.35f) continue;   // only what he's turned towards
            if (dist < best) { best = dist; current = u; }
        }
        if (current is { Thing.Hold: true })
        {
            held = Input.IsDown(GameActions.Interact) ? held + dt : 0f;
            if (held >= HoldTime) { held = 0f; Press(current); }
        }
        else
        {
            held = 0f;
            if (current != null && Input.IsPressed(GameActions.Interact)) Press(current);
        }
    }

    void Press(Use u)
    {
        var t = u.Thing;
        if (t.Needs is { Length: > 0 } need && !flags.Contains(need))
        {
            Hud.Say(string.IsNullOrWhiteSpace(t.LockedSay) ? "It's locked." : t.LockedSay);
            EventLog.Add("Use", "locked", t.Tag);   // GameAudio rattles
            return;   // the prompt keeps its words: still "open the door"
        }
        Uses++;
        if (t.Sets is { Length: > 0 } flag && !flags.Contains(flag)) { StoryState.SetFlag(flag); EventLog.Add("Use", "set", flag); }
        if (!u.Said && !string.IsNullOrWhiteSpace(t.UseSay)) { Hud.Say(t.UseSay); u.Said = true; }
        if (!string.IsNullOrWhiteSpace(t.Note)) { Hud.OpenNote(t.Note); EventLog.Add("Use", "read", t.Tag); }   // every press: it can be read again
        if (u.Door is { } d)
        {
            d.Open = !d.Open;
            Settle(d);
            EventLog.Add("Use", d.Open ? "door opened" : "door shut", t.Tag);
        }
        if (t.Toggles is { Length: > 0 } g)
        {
            bool on = !groupsOn.Contains(g);
            if (on) groupsOn.Add(g); else groupsOn.Remove(g);
            if (groups.TryGetValue(g, out var list)) foreach (var c in list) c.Visible = on;
            LightEngine.SetGroupOn(g, on);
            EventLog.Add("Use", on ? "switched on" : "switched off", g);
        }
        if (u.Carry != null) { StartCarry(u); return; }
        if (u.Door == null && t.Toggles == null && t.Note == null && t.Sets == null) EventLog.Add("Use", "looked at", t.Tag);
        u.Words = Swap(u.Words);
    }

    static string Swap(string words)
        => string.Join(' ', words.Split(' ').Select(w => w switch { "open" => "close", "close" => "open", "on" => "off", "off" => "on", _ => w }));

    /// <summary>Moves a door's collision to the side it's going to, unless the player stands there (then it waits).</summary>
    void Settle(Door d)
    {
        var target = d.Open ? d.Swung : d.Rest;
        var body = Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight);
        foreach (var c in d.Solid) world.Remove(c);
        if (d.Blocker != null) { world.Remove(d.Blocker); d.Blocker = null; }
        d.Pending = body.Intersects(target);
        if (d.Pending) return;
        if (d.Open) d.Blocker = world.Add(new Collider { Bounds = d.Swung, Visible = false, Static = true, Tag = d.Solid.FirstOrDefault()?.Tag ?? "" });
        else foreach (var c in d.Solid) world.Add(c);
    }

    public override void Draw3D(float alpha)
    {
        var light = lighting();
        DrawCarried(light);
        foreach (var d in doors)
        {
            float k = d.T * d.T * (3f - 2f * d.T);   // eased
            Rlgl.DrawRenderBatchActive();
            Rlgl.PushMatrix();
            Rlgl.Translatef(d.Hinge.X, d.Hinge.Y, d.Hinge.Z);
            Rlgl.Rotatef(d.Swing * k, 0f, 1f, 0f);
            Rlgl.Translatef(-d.Hinge.X, -d.Hinge.Y, -d.Hinge.Z);
            foreach (var c in d.Parts) LevelDrawing.DrawCollider(c, light);
            Rlgl.DrawRenderBatchActive();
            Rlgl.PopMatrix();
        }
        light?.SetSurface(Surface.None);
    }

    public override void DrawUi()
    {
        if (Hud.NoteOpen) { Hud.DrawNote(); return; }
        if (current != null && looks.Current == null)
            Hud.DrawPrompt((current.Thing.Hold ? "Hold " : "Press ") + Input.KeyName(GameActions.Interact) + " to " + current.Words, current.Thing.Hold ? held / HoldTime : -1f);
    }
}
