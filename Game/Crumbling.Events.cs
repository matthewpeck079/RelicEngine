using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Scripted events: set pieces that play out as a timeline once a zone with "event": "&lt;name&gt;" is entered (with
/// "when": "hanging" / "standing", only while the player is). Each one is a plain timeline here, as in the Roblox
/// game's Events modules: do a thing, wait, do the next. Its pieces are boxes grouped "&lt;Event&gt;.&lt;Piece&gt;"
/// (e.g. "TempleRockfall.Loose"). A piece either breaks off and falls (it leaves the physics world, like every
/// crumbling piece) or is moved somewhere and stays solid there (a beam that becomes a bridge, blocks that seal a door,
/// a hold that slips down the wall with you on it). A restart rebuilds the level, so a retry finds them as built.
/// Distances in the Roblox scripts are studs; Stud turns them into metres (the level converter's scale).
/// </summary>
public sealed partial class Crumbling
{
    const float Stud = 0.36f;   // the level converter's scale (port-levels: relic = (studs - origin) * 0.36)
    const float Tick = 1f / 60f;

    sealed class EventRun
    {
        public required string Name;
        public required IEnumerator<float> Steps;
        public float Wait;
        public string Beat = "";
        public bool Done;
    }

    readonly List<EventRun> runs = new();

    /// <summary>Every scripted event there is, by the name a zone's "event" uses.</summary>
    public static readonly string[] EventNames =
        { "TempleRockfall", "TempleBeamFall", "TempleLedgeFall", "TempleLedgeSlip", "TempleSlabSlide", "TempleWalkway", "Lever1", "Lever2" };

    /// <summary>Starts an event once (a zone set it off; the zone's box is where it was set off from).</summary>
    public void StartEvent(string name, Aabb from)
    {
        if (runs.Any(r => r.Name == name)) return;
        IEnumerator<float>? steps = name switch
        {
            "TempleRockfall" => RunRockfall(),
            "TempleBeamFall" => RunBeamFall(),
            "TempleLedgeFall" => RunLedgeFall(),
            "TempleLedgeSlip" => RunLedgeSlip(),
            "TempleSlabSlide" => RunSlabSlide(),
            "TempleWalkway" => RunWalkway(from.Center),
            "Lever1" or "Lever2" => Lever(name),
            _ => null,
        };
        if (steps == null) { StoryLog.Add($"No scripted event \"{name}\""); return; }
        runs.Add(new EventRun { Name = name, Steps = steps });
        StoryLog.Add($"Event {name} started");
        EventLog.Add("Event", "started", name);
    }

    /// <summary>The last beat an event reached ("" = not started), for scenarios and the dev menu.</summary>
    public string BeatOf(string name) => runs.FirstOrDefault(r => r.Name == name) is { } r ? r.Beat.Replace(' ', '_') : "none";

    // scenarios: "expect game.TestCrumbling.Rockfall == sealed" (spaces in a beat read as _)
    public string Rockfall => BeatOf("TempleRockfall");
    public string BeamFall => BeatOf("TempleBeamFall");
    public string LedgeFall => BeatOf("TempleLedgeFall");
    public string LedgeSlip => BeatOf("TempleLedgeSlip");
    public string SlabSlide => BeatOf("TempleSlabSlide");
    public string Walkway => BeatOf("TempleWalkway");
    public string Levers => BeatOf("VaultDoor");

    void RunEvents(float dt)
    {
        for (int i = 0; i < runs.Count; i++)   // (an event can start another: the levers' door)
        {
            var r = current = runs[i];
            if (r.Done) continue;
            r.Wait -= dt;
            while (r.Wait <= 0f && !r.Done)
            {
                if (!r.Steps.MoveNext()) { r.Done = true; EventLog.Add("Event", "finished", r.Name); break; }
                r.Wait += MathF.Max(r.Steps.Current, Tick);
            }
        }
    }

    void ResetEvents() => runs.Clear();

    EventRun? current;   // the timeline being stepped

    void Beat(string name)
    {
        if (current != null) current.Beat = name;
        EventLog.Add("Event", "beat", $"{current?.Name}: {name}");
    }

    // ---------------------------------------------------------------- what timelines do

    List<Piece> Pieces(string group) => pieces.Where(p => p.Thing.Group == group).ToList();

    static Vector3 Middle(List<Piece> list) => list.Count == 0 ? Vector3.Zero : list.Aggregate(Vector3.Zero, (s, p) => s + p.Bounds.Center) / list.Count;

    void Shake(float amount, Vector3 at)
    {
        float near = Vector3.Distance(player.Position, at);
        Juice.Shake(amount * 0.35f * Math.Clamp(1f - near / 35f, 0f, 1f));
    }

    void DustAt(List<Piece> any, Vector3 at, int n)
    {
        if (any.Count > 0) for (int i = 0; i < n; i++) Dust(any[0], 1, at: at + new Vector3((float)rng.NextDouble() - 0.5f, 0f, (float)rng.NextDouble() - 0.5f));
    }

    /// <summary>Each piece breaks off after its own delay (it shakes until then) and falls, thrown by push.</summary>
    void Fracture(List<Piece> list, Func<Piece, float> delay, Func<Piece, Vector3?>? push = null)
    {
        foreach (var p in list)
        {
            if (p.Phase >= Phase.Falling) continue;
            p.Phase = Phase.Shaking;
            p.Timer = 0f;
            p.ShakeFor = MathF.Max(0f, delay(p));
            p.Push = push?.Invoke(p);
            Hide(p);
        }
    }

    /// <summary>Carries pieces by `by` over `seconds` (eased); they stay solid, and whoever is on them rides along.</summary>
    void Move(List<Piece> list, Vector3 by, float seconds, Func<float, float>? ease = null)
    {
        foreach (var p in list)
        {
            if (p.Phase >= Phase.Falling) continue;
            if (p.Phase == Phase.Moving) MoveTo(p, p.MoveFrom + p.MoveBy);   // a move still going finishes first
            p.MoveFrom = p.Moved;   // (a second move goes on from where the first left it)
            p.MoveBy = by;
            p.MoveTime = seconds;
            p.MoveEase = ease ?? (t => t * t);   // default: speeding up as it goes, a fall
            p.Timer = 0f;
            p.Phase = Phase.Moving;
            Hide(p);
        }
    }

    /// <summary>Puts a piece's colliders `offset` from where it was built.</summary>
    void MoveTo(Piece p, Vector3 offset)
    {
        Vector3 d = offset - p.Moved;
        if (d.LengthSquared() < 1e-12f) return;
        bool carry = PlayerIsOn(p);
        p.Moved = offset;
        foreach (var c in p.Parts)
        {
            bool solid = world.Colliders.Contains(c);
            if (solid) world.Remove(c);   // (out and back in: systems that index the level see it changed)
            c.Bounds = new Aabb(c.Bounds.Min + d, c.Bounds.Max + d);
            if (solid) world.Add(c);
        }
        p.Bounds = new Aabb(p.Bounds.Min + d, p.Bounds.Max + d);
        if (carry) player.Position += d;
    }

    bool PlayerInside(string zoneTag)
    {
        var zone = level.Boxes.FirstOrDefault(b => b.Tag == zoneTag);
        if (zone == null || player.IsDead) return false;
        var c = LevelLoader.ToVector3(zone.Position);
        var h = LevelLoader.ToVector3(zone.Size) / 2f;
        return Aabb.FromFeet(player.Position, GameSettings.PlayerRadius, GameSettings.PlayerHeight).Intersects(new Aabb(c - h, c + h));
    }

    Vector3 Rand(float x0, float x1, float y0, float y1, float z0, float z1) => new(
        x0 + (float)rng.NextDouble() * (x1 - x0), y0 + (float)rng.NextDouble() * (y1 - y0), z0 + (float)rng.NextDouble() * (z1 - z0));

    /// <summary>The way a marker looks, flat (a fall direction set in the level), or null.</summary>
    Vector3? MarkerLook(string name) => level.Markers.FirstOrDefault(m => m.Name == name) is { } m
        ? Vector3.Normalize(new Vector3(m.Look[0], 0f, m.Look[2]) + new Vector3(1e-4f, 0f, 0f)) : null;

    Vector3 AwayFromPlayer(Vector3 at)
    {
        var a = at - player.Position;
        a.Y = 0f;
        return a.LengthSquared() > 1e-4f ? Vector3.Normalize(a) : Vector3.UnitX;
    }

    // ---------------------------------------------------------------- the temple's set pieces (TempleRuinsBuilder B.events)

    /// <summary>The temple's door comes down around you: the wall above it breaks off from a crack at its foot outward,
    /// the column by the door goes over, and once nobody is in the doorway (up to 12 s) the three blocks over it drop
    /// into it: no way back.</summary>
    IEnumerator<float> RunRockfall()
    {
        var loose = Pieces("TempleRockfall.Loose");
        var plugs = Pieces("TempleRockfall.Plug").OrderBy(p => p.Bounds.Min.Y).ToList();
        var drums = Pieces("TempleRockfall.Drum").OrderBy(p => p.Bounds.Min.Y).ToList();
        var wall = Middle(loose);
        Beat("groan");
        Shake(0.3f, wall);
        for (int i = 0; i < 4 && loose.Count > 0; i++)
        {
            var b = loose[rng.Next(loose.Count)];
            Dust(b, 4);
            yield return 0.2f;
        }
        Beat("wall");
        var crack = new Vector3(wall.X, loose.Count > 0 ? loose.Min(p => p.Bounds.Min.Y) : wall.Y, wall.Z);
        Shake(0.7f, wall);
        Fracture(loose, p => Vector3.Distance(p.Bounds.Center, crack) * 0.05f / Stud + (float)rng.NextDouble() * 0.1f,
            p => AwayFromPlayer(p.Bounds.Center) * (5f + (float)rng.NextDouble() * 7f) * Stud + new Vector3(0f, (float)rng.NextDouble() * 3f * Stud, 0f));
        yield return 1.3f;
        Shake(0.9f, wall);
        yield return 0.3f;
        if (drums.Count > 0)
        {
            Beat("column");
            float foot = drums[0].Bounds.Min.Y;
            var dir = MarkerLook("TempleRockfall.Fall") ?? AwayFromPlayer(drums[0].Bounds.Center);
            Dust(drums[0], 6);
            // it goes over as one: the higher a drum, the faster it's thrown along the fall
            Fracture(drums, p => 0.35f + (p.Bounds.Min.Y - foot) * 0.02f, p => dir * (1.5f + (p.Bounds.Center.Y - foot) * 1.2f));
            yield return 0.8f;
            Shake(1.3f, drums[0].Bounds.Center + dir * 2f);
            yield return 0.5f;
        }
        Beat("waiting for the doorway to clear");
        float waited = 0f;
        while (PlayerInside("TempleRockfall.DoorZone") && waited < 12f) { waited += Tick; yield return Tick; }
        bool clear = !PlayerInside("TempleRockfall.DoorZone");
        if (clear && plugs.Count > 0)
        {
            Beat("sealing");
            for (int i = 0; i < plugs.Count; i++)
            {
                Dust(plugs[i], 6);
                float t = 0.5f + 0.06f * (i + 1);
                Move(new() { plugs[i] }, new Vector3(0f, -12.5f * Stud, 0f), t);
                yield return t;
                Shake(1f, plugs[i].Bounds.Center);
                Dust(plugs[i], 10);
                yield return 0.12f;
            }
        }
        yield return 2.2f;
        Beat(clear ? "sealed" : "settled");
    }

    /// <summary>Walking the top of the cross wall: the pier at its end buckles from the bottom up, and the roof beam it
    /// carried drops, its pier end first, and comes to rest across the gap, its top flush with the wall: your bridge.</summary>
    IEnumerator<float> RunBeamFall()
    {
        var beam = Pieces("TempleBeamFall.Beam");
        var pier = Pieces("TempleBeamFall.Pier");
        if (beam.Count == 0 || pier.Count == 0) yield break;
        float foot = pier.Min(p => p.Bounds.Min.Y);
        float drop = beam[0].Bounds.Max.Y - foot - 0.05f * Stud;
        var mid = Middle(pier);
        Beat("crack");
        Shake(0.3f, mid);
        DustAt(pier, mid, 8);
        yield return 0.7f;
        Beat("pier goes");
        Fracture(pier, p => (p.Bounds.Min.Y - foot) * 0.012f / Stud,
            p => new Vector3(((float)rng.NextDouble() * 14f - 7f) * Stud, 0f, (float)rng.NextDouble() * 4f * Stud));
        yield return 0.15f;
        Move(beam, new Vector3(0f, -drop / 2f, 0f), 0.5f);   // shortcut: AABB colliders can't tip, so the pier end's drop is half the whole drop, level
        yield return 0.5f;
        Shake(0.8f, beam[0].Bounds.Center);
        DustAt(beam, beam[0].Bounds.Center, 10);
        yield return 0.12f;
        Beat("beam down");
        Move(beam, new Vector3(0f, -drop / 2f, 0f), 0.38f);
        yield return 0.38f;
        Shake(1.1f, beam[0].Bounds.Center);
        DustAt(beam, beam[0].Bounds.Center, 14);
        yield return 2f;
        Beat("bridge");
    }

    /// <summary>Hanging from the hold on the terrace face: the parapet above comes down past you into the hall.</summary>
    IEnumerator<float> RunLedgeFall()
    {
        var stones = Pieces("TempleLedgeFall.Loose");
        var at = Middle(stones);
        Beat("crack");
        Shake(0.45f, at);
        DustAt(stones, at, 8);
        yield return 0.3f;
        Beat("falling");
        Fracture(stones, _ => (float)rng.NextDouble() * 0.9f, p => AwayFromPlayer(p.Bounds.Center) * (3.5f + (float)rng.NextDouble() * 3.5f) * Stud);
        yield return 0.5f;
        Shake(0.6f, at);
        yield return 3.1f;
        Beat("settled");
    }

    /// <summary>The hold you hang from tears loose and scrapes 7 studs down the wall with you on it, then jams: from
    /// down there the last hold is in reach.</summary>
    IEnumerator<float> RunLedgeSlip()
    {
        var hold = Pieces("TempleLedgeSlip.Ledge");
        if (hold.Count == 0) yield break;
        var at = hold[0].Bounds.Center;
        Beat("crack");
        Shake(0.4f, at);
        DustAt(hold, at, 8);
        yield return 0.6f;
        Beat("slipping");
        Move(hold, new Vector3(0f, -7f * Stud, 0f), 0.45f);
        yield return 0.45f;
        Shake(0.9f, hold[0].Bounds.Center);
        DustAt(hold, hold[0].Bounds.Center, 12);
        yield return 2f;
        Beat("held");
    }

    /// <summary>The floor slab in the breach tips under you and you go down onto the mud slope; stones come off the
    /// lintel overhead.</summary>
    IEnumerator<float> RunSlabSlide()
    {
        var slab = Pieces("TempleSlabSlide.Slab");
        var stones = Pieces("TempleSlabSlide.Loose");
        if (slab.Count == 0) yield break;
        var at = slab[0].Bounds.Center;
        Beat("crack");
        Shake(0.5f, at);
        DustAt(slab, at, 10);
        yield return 0.15f;   // short: at a run you are off the end of it in half a second
        Beat("tipping");
        Fracture(stones, _ => (float)rng.NextDouble() * 0.8f);
        // shortcut: AABB colliders can't tip into a ramp, so the slab drops away and tumbles; the level's mud slope under it is the slide
        Fracture(slab, _ => 0f, p => AwayFromPlayer(p.Bounds.Center) * 1.2f);
        yield return 0.7f;
        Shake(1f, at);
        DustAt(slab, at, 16);
        yield return 3f;
        Beat("gone");
    }

    /// <summary>The walkway over the pit gives way span by span from the end you stepped on, a little slower than you
    /// run: don't stop.</summary>
    IEnumerator<float> RunWalkway(Vector3 from)
    {
        var spans = Pieces("TempleWalkway.Span");
        var mid = Middle(spans);
        Beat("crack");
        Shake(0.5f, mid);
        DustAt(spans, from, 8);
        Beat("falling");
        Fracture(spans, p => 0.55f + MathF.Max(0f, Vector2.Distance(new(p.Bounds.Center.X, p.Bounds.Center.Z), new(from.X, from.Z))) * 0.058f / Stud,
            _ => Vector3.Zero);
        yield return 2.6f;
        DustAt(spans, mid - new Vector3(0f, 6f, 0f), 16);
        yield return 2f;
        Beat("gone");
    }

    // ---------------------------------------------------------------- the crypt's two levers (Chapter6Levers)

    /// <summary>Walking into a lever pulls it (the Roblox game's own fallback for its prompt); both pulled, the vault door
    /// slides down into the floor and stops blocking the way.</summary>
    IEnumerator<float> Lever(string name)
    {
        var handle = Pieces("Levers.Handle" + name[^1]);
        Beat("pulled");
        Move(handle, new Vector3(0f, -0.25f, 0f), 0.45f, t => 1f - MathF.Pow(1f - t, 4f));   // shortcut: the handle swings 55° in Roblox; a box can only slide
        yield return 0.45f;
        if (!(runs.Any(r => r.Name == "Lever1") && runs.Any(r => r.Name == "Lever2")) || runs.Any(r => r.Name == "VaultDoor")) yield break;
        runs.Add(new EventRun { Name = "VaultDoor", Steps = VaultDoor() });
    }

    IEnumerator<float> VaultDoor()
    {
        var door = Pieces("Levers.VaultDoor");
        Beat("opening");
        yield return 0.4f;
        Move(door, new Vector3(0f, -8.8f * Stud, 0f), 2.6f, t => t < 0.5f ? 8f * t * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 4f) / 2f);
        yield return 2.2f;
        foreach (var p in door) foreach (var c in p.Parts) if (world.Colliders.Contains(c)) world.Remove(c);   // the way is open
        yield return 0.4f;
        Beat("open");
    }
}
