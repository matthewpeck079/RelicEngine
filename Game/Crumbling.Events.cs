using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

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
        { "TempleRockfall", "TempleBeamFall", "TempleLedgeFall", "TempleLedgeSlip", "TempleSlabSlide", "TempleWalkway", "Lever1", "Lever2", "NorthFlatRocket", "FlatBoom", "WakeCrash" };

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
            "NorthFlatRocket" => RunNorthFlatRocket(),
            "FlatBoom" => RunFlatBoom(),
            "WakeCrash" => RunWakeCrash(),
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
    public string NorthRocket => BeatOf("NorthFlatRocket");
    public string FlatBoom => BeatOf("FlatBoom");
    public string WakeCrash => BeatOf("WakeCrash");
    /// <summary>How many pieces of the boom's damage are showing (soot, rubble, the broken ceiling): 0 = the flat as built.</summary>
    public int FlatDamage => pieces.Count(p => p.Thing.Group == "FlatBoom.After" && p.Shown);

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

    void ResetEvents()
    {
        runs.Clear(); if (rocketAt != null) Input.Blocked = null;
        rocketAt = null; RocketMiss = -1f;
        heli = HeliPhase.None; HeliLoudness = 0f; RocketFromMuzzle = -1f;
        knockPending = null; smoulderAt = null; collapsing = null;
        if (knockT >= 0f) { knockT = -1f; player.ScriptedClip = null; Input.Blocked = null; }
    }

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
    void Fracture(List<Piece> list, Func<Piece, float> delay, Func<Piece, Vector3?>? push = null, bool keep = false)
    {
        foreach (var p in list)
        {
            if (p.Phase >= Phase.Falling) continue;
            p.Phase = Phase.Shaking;
            p.Timer = 0f;
            p.ShakeFor = MathF.Max(0f, delay(p));
            p.Push = push?.Invoke(p);
            p.Keep = keep;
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
            bool solid = c.InWorld;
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

    // ---------------------------------------------------------------- the start block's north flat (build_city.py north_collapse)

    Vector3? rocketAt;   // the rocket in flight (drawn by DrawRocket)
    /// <summary>For scenarios: the closest the rocket came to his chest (m), -1 before it flies.</summary>
    public float RocketMiss { get; private set; } = -1f;
    Vector3 rocketDir;

    /// <summary>Stepping into the north flat's living room: a rocket comes in from over the street and bursts at its balcony
    /// door. Everything goes from there: the balcony and the one over it are blown off into the street, the front wall
    /// round the door and up through the storey over blows out in a ragged hole (stone outward, plaster into the room),
    /// what stood near the door is thrown across the room, the bedroom's wall falls, the ceiling comes down out of the
    /// storey over, and the floor goes (and the two storeys' floors under it, bottom first): you fall three storeys into
    /// the flat below. It leaves scorch, rebar and rubble, and the hole smokes and smoulders for half a minute.
    /// Its own seed: it plays the same every time.</summary>
    IEnumerator<float> RunNorthFlatRocket()
    {
        var floor = Pieces("NorthFlatRocket.Floor");
        if (floor.Count == 0) yield break;
        float top = floor.Max(p => p.Bounds.Max.Y), low = floor.Min(p => p.Bounds.Min.Y);
        // hit: where the front blows out (the one hole: its smoke, the fall); impact: where the rocket strikes, the party
        // wall (build_city.py north_blast): in through the window, across the room past you, one blast there.
        var hit = MarkerAt("NorthFlatRocket.Hit") ?? Middle(floor.Where(p => p.Bounds.Max.Y > top - 0.05f).ToList()) with { Y = top + 0.4f };
        var impact = MarkerAt("NorthFlatRocket.Impact") ?? hit;
        var from = MarkerAt("NorthFlatRocket.From") ?? impact + new Vector3(30f, 6f, 0f);
        static Vector3 Flat(Vector3 v) { v.Y = 0f; return v.LengthSquared() > 1e-6f ? Vector3.Normalize(v) : Vector3.UnitX; }
        Vector3 outward = Flat(impact != hit ? hit - impact : from - hit), side = Vector3.Cross(outward, Vector3.UnitY);
        Input.Blocked = a => !StoryDirector.passThrough.Contains(a);   // he stops dead as it comes (never walks into it)
        // A helicopter rises into the window over the street, a gunman in its door shoulders an RPG and fires
        // (Crumbling.Helicopter.cs): the rocket leaves his launcher's muzzle, where the From marker is at the hover.
        Beat("helicopter");
        // It hovers out over the street on the From marker's line (in through the living room's window, whose shutter
        // build_city.py leaves up), nearer than the marker: at 47 m it was a speck in the window.
        HeliBegin(impact + Vector3.Normalize(from - impact) * MathF.Min(Vector3.Distance(from, impact), HeliStandOff), impact);
        while (heli != HeliPhase.Aiming) yield return Tick;
        yield return 0.45f;   // he holds the aim a beat
        HeliFire();
        from = launchedFrom!.Value;
        RocketFromMuzzle = Vector3.Distance(from, HeliMuzzle());
        Beat("rocket");
        float dist = Vector3.Distance(from, impact), flight = dist / GameSettings.RocketSpeed;
        rocketDir = Vector3.Normalize(impact - from);
        bool slowed = false;
        for (float t = 0f; t < flight; t += Tick)
        {
            // the last moment of its flight (as it passes him), the blast and the floor going all play slow, then the
            // world catches up as you drop
            if (!slowed && flight - t < 0.25f)
            {
                Juice.SlowMo(GameSettings.RocketSlowMoTime, GameSettings.RocketSlowMoScale, GameSettings.RocketSlowMoEase);
                slowed = true;
            }
            rocketAt = from + rocketDir * (dist * t / flight);
            RocketMiss = MathF.Min(RocketMiss < 0f ? float.MaxValue : RocketMiss, Vector3.Distance(rocketAt.Value, player.Position + Vector3.UnitY * 1.2f));
            Dust(floor[0], 1, at: rocketAt.Value - rocketDir * 0.5f);   // its smoke trail
            yield return Tick;
        }
        rocketAt = null;
        Input.Blocked = null;

        Beat("blast");
        hazeFrom = Clock.Now;   // the dust it throws up never settles (DustHaze)
        EventLog.Add("Story", "rocket_impact", "NorthFlatRocket");   // the one impact (scenarios count it)
        var r = new Random(703);   // a set piece: its own seed, so it plays the same whatever went before
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        Vector3 Ball(float s) => new Vector3(R(-1f, 1f), R(-1f, 1f), R(-1f, 1f)) * s;
        Juice.Boom(1f);
        Juice.HitStop(0.14f);
        Juice.Kick(7f);   // the view jolts out with it
        Shake(2f, impact);
        player.NoGrab(2f);   // no catching the hole's rim on the way down
        StoryState.SetFlag("NorthFlatRocket");   // from here a restart or Continue finds it wrecked (Already)
        BlowNorthFlat(r, instant: false, impact, hit, outward);
        WreckRooksFlat(impact);
        // The fireball: a white-hot flash lighting both flats and the street, fire through the wall and out of the front's
        // hole, rolling into black smoke.
        LightEngine.AddFlash(impact, new Vector3(1f, 0.62f, 0.28f), 9f, 18f, 1.4f);
        for (int i = 0; i < 64; i++)
            Puff((i % 2 == 0 ? impact : hit) + Ball(1.4f), Ball(4.5f) + outward * R(1f, 5f), R(0.45f, 1.2f), R(0.6f, 1.4f),
                i % 3 == 0 ? new Color((byte)255, (byte)230, (byte)150, (byte)255) : new Color((byte)255, (byte)130, (byte)40, (byte)255), 1.5f, 230, glow: true);
        for (int i = 0; i < 48; i++)
            Puff((i % 2 == 0 ? impact : hit) + Ball(1.7f), Ball(2.8f) + outward * R(0.5f, 3f), R(0.6f, 1.4f), R(3f, 5.5f), new Color((byte)46, (byte)42, (byte)38, (byte)255), 0.9f, 180);
        DustAt(floor, hit, 30);
        yield return 0.6f;
        Shake(1.2f, hit);
        DustAt(floor, hit - new Vector3(0f, 1f, 0f), 20);
        // a second burst as the floors give: fire bellying up out of the hole under you
        LightEngine.AddFlash(hit - Vector3.UnitY * 2f, new Vector3(1f, 0.55f, 0.22f), 5f, 12f, 0.9f);
        for (int i = 0; i < 24; i++)
            Puff(hit - Vector3.UnitY * R(1f, 3f) + Ball(1.2f), Ball(2f) + Vector3.UnitY * R(1f, 3f) + outward * R(0f, 2f), R(0.4f, 0.9f), R(0.5f, 1f),
                new Color((byte)255, (byte)140, (byte)45, (byte)255), 1.4f, 210, glow: true);
        yield return 1.2f;

        Beat("fallen");
        knockPending = hit; knockWait = 4f;   // knocked flat as he lands, then up (KnockDown waits till he's on the ground)
        var down = hit with { Y = low - 3.9f };
        Shake(1.2f, down);
        DustAt(floor, down, 20);
        // The building coming down round him: rubble and dust rain from the hole for a while, never on his head.
        Juice.Boom(0.5f);
        var middle = Middle(floor) with { Y = top - 1f };
        for (float t = 0f; t < 1.6f; t += 0.1f)
        {
            float a = R(0f, MathF.Tau), d = R(1.2f, 2.8f);
            var at = new Vector3(middle.X + MathF.Cos(a) * d, middle.Y, middle.Z + MathF.Sin(a) * d * 0.6f);
            Rubble(floor[0], 3, at, 0.6f);
            Dust(floor[0], 2, at: at);
            if (t > 0.7f && t < 0.8f) Shake(0.6f, down);
            yield return 0.1f;
        }
        yield return 0.4f;
        Beat("settled");

        // Then it smoulders: smoke rolls out of the hole and up the front, embers drift off its burning edges, and dust
        // still sifts down the shaft.
        for (float t = 0f; t < 30f; t += 0.1f)
        {
            float fade = 1f - t / 30f;
            var at = hit + outward * 0.4f + side * R(-2f, 2f) + Vector3.UnitY * R(-1f, 4f);
            if (r.NextDouble() < 0.6 + 0.4 * fade)
                Puff(at, outward * R(0.3f, 1f) + side * R(-0.2f, 0.2f), R(0.8f, 1.6f), R(5f, 8f), new Color((byte)58, (byte)54, (byte)50, (byte)255), 0.7f, (byte)(100 + 80 * fade));
            if (r.NextDouble() < 0.35 * fade)
                Puff(hit + side * R(-2.2f, 2.2f) + Vector3.UnitY * R(-1.2f, 4.2f), new Vector3(R(-0.3f, 0.3f), R(0.2f, 0.8f), R(-0.3f, 0.3f)), R(0.04f, 0.09f), R(1f, 2f),
                    new Color((byte)255, (byte)140, (byte)40, (byte)255), 0.6f, 230, glow: true);
            if (r.NextDouble() < 0.25 * fade)
                Puff(hit + side * R(-1.8f, 1.8f) + Vector3.UnitY * R(-1f, 0.5f) - outward * 0.2f, Vector3.UnitY * 0.3f, R(0.12f, 0.25f), R(0.4f, 0.8f),
                    new Color((byte)255, (byte)110, (byte)30, (byte)255), 0.9f, 160, glow: true);
            if (r.NextDouble() < 0.3) Dust(floor[0], 1, at: middle + new Vector3(R(-1f, 1f), R(-4f, 1f), R(-1f, 1f)));
            yield return 0.1f;
        }
    }

    /// <summary>The rocket's damage to the north flat: what it leaves shows; stone into the street, plaster into the room,
    /// the balconies off their brackets, the room's things thrown, the floors and the ceiling over them down (at once
    /// when instant, else rippling out from where it struck).</summary>
    void BlowNorthFlat(Random r, bool instant, Vector3 impact, Vector3 hit, Vector3 outward)
    {
        var floor = Pieces("NorthFlatRocket.Floor");
        float low = floor.Min(p => p.Bounds.Min.Y), k = instant ? 0f : 1f;
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        static Vector3 Flat(Vector3 v) { v.Y = 0f; return v.LengthSquared() > 1e-6f ? Vector3.Normalize(v) : Vector3.UnitX; }
        Vector3 Away(Piece p) => Flat(p.Bounds.Center - impact);
        float Dist(Piece p) => Vector3.Distance(p.Bounds.Center, impact);
        Show(Pieces("NorthFlatRocket.After"));
        // What was seen of what goes (the model's own wall, ceiling, floor and balconies, cut out raggedly: build_city.py
        // north_blast's plug) goes; its pieces, only collision till now, break off as jagged rubble.
        foreach (var p in Pieces("NorthFlatRocket.Plug")) { Hide(p); p.Phase = Phase.Gone; }
        var hole =floor.Aggregate(floor[0].Bounds, (b, p) => new Aabb(Vector3.Min(b.Min, p.Bounds.Min), Vector3.Max(b.Max, p.Bounds.Max)));
        bool OverHole(Piece p) => p.Bounds.Center.X > hole.Min.X && p.Bounds.Center.X < hole.Max.X && p.Bounds.Center.Z > hole.Min.Z && p.Bounds.Center.Z < hole.Max.Z;
        var ceiling = Pieces("NorthFlatRocket.Ceiling");
        Fracture(Pieces("NorthFlatRocket.Facade"), p => k * Dist(p) * 0.015f,
            p => outward * R(3f, 7f) + Away(p) * R(1f, 3f) + Vector3.UnitY * R(0.5f, 2.5f), keep: true);
        Fracture(Pieces("NorthFlatRocket.Inner"), p => k * Dist(p) * 0.015f,
            p => -outward * R(2f, 5f) + Away(p) * R(0.5f, 1.5f) + Vector3.UnitY * R(0.5f, 2f), keep: true);
        Fracture(Pieces("NorthFlatRocket.Balcony"), p => k * (0.02f + Dist(p) * 0.01f),
            p => outward * R(2f, 4.5f) + Away(p) * R(0.5f, 2f) + Vector3.UnitY * R(0f, 2f), keep: true);
        Scorch(Pieces("NorthFlatRocket.Room").Concat(Pieces("NorthFlatRocket.Hurl")), impact);
        Fracture(Pieces("NorthFlatRocket.Room").Concat(Pieces("NorthFlatRocket.Hurl")).ToList(), p => k * Dist(p) * 0.02f,
            p => Away(p) * (12f / (1f + Dist(p) * 0.4f)) * R(0.7f, 1.2f) + Vector3.UnitY * R(1f, 3f), keep: true);
        Fracture(Pieces("NorthFlatRocket.Wall"), _ => k * R(0.35f, 0.8f), p => Away(p) * R(0.5f, 1.5f) + Vector3.UnitY * R(0.3f, 1f), keep: true);
        Fracture(floor, p => k * (p.Bounds.Min.Y - low) * 0.004f, p => new Vector3(R(-0.5f, 0.5f), -0.5f, R(-0.5f, 0.5f)) * 1.5f);
        // the ceiling out of the storey over, nearest the blast first (over the hole it follows you down, and breaks up)
        Fracture(ceiling.Where(OverHole).ToList(), p => k * (0.15f + Dist(p) * 0.05f + R(0f, 0.25f)), _ => new Vector3(R(-0.5f, 0.5f), -1f, R(-0.5f, 0.5f)));
        Fracture(ceiling.Where(p => !OverHole(p)).ToList(), p => k * (0.15f + Dist(p) * 0.05f + R(0f, 0.25f)), _ => new Vector3(R(-0.5f, 0.5f), -1f, R(-0.5f, 0.5f)), keep: true);
        smoulderAt = (hit, outward, impact);
        // Half the tower over it comes down (the user: "I want half the building to collapse"): the corner over the flat
        // (Art/build_city.py's chunk, its own model) drops down into itself and out over the street in a cloud.
        var top = Pieces("NorthFlatRocket.Collapse");
        if (instant) foreach (var p in top) { Hide(p); p.Phase = Phase.Gone; }
        else if (top.Count > 0) { collapsing = top; collapseT = -CollapseDelay; collapseOut = outward; }
    }

    // ---------------------------------------------------------------- the corner coming down
    const float CollapseDelay = 0.7f, TopplePart = 2.3f, CollapseTime = 3.7f, ToppleTo = 85f;
    List<Piece>? collapsing;
    float collapseT;
    Vector3 collapseOut;

    /// <summary>For scenarios: the tower's corner is coming down / has come down (and is gone for good).</summary>
    public bool Collapsing => collapsing != null;
    public bool CollapseGone => Pieces("NorthFlatRocket.Collapse") is { Count: > 0 } c && c.All(p => p.Phase == Phase.Gone);

    /// <summary>The tower's corner a moment after the blast: it tips out over the street on the broken front edge of the
    /// storey under it (speeding up, as a thing that tips over does), and once it lies out past the front, drops onto the
    /// heap in the street and the dust it raises; then it's gone. It never goes back through the rooms under it (the player
    /// is in one). Drawing only: it never collides (it can't be reached).</summary>
    void Collapse(float dt)
    {
        if (collapsing == null) return;
        float was = collapseT;
        collapseT += dt;
        if (was < 0f && collapseT >= 0f)
        {
            foreach (var p in collapsing) { p.Phase = Phase.Moved; Hide(p); }
            if (Vector3.Distance(player.Position, collapsing[0].Bounds.Center) < 60f) Juice.Shake(0.9f);
            EventLog.Add("Event", "collapse", "NorthFlatRocket");
        }
        if (collapseT >= CollapseTime)
        {
            foreach (var p in collapsing) p.Phase = Phase.Gone;
            collapsing = null;
            return;
        }
        if (collapseT >= 0f)
            foreach (var p in collapsing)
            {   // turned about its foot's front edge (the hinge stays put), then the whole of it falling
                Vector3 c = p.Bounds.Center, h = p.Bounds.Size * 0.5f;
                float reach = MathF.Abs(collapseOut.X) * h.X + MathF.Abs(collapseOut.Z) * h.Z;
                Vector3 hinge = new Vector3(c.X, p.Bounds.Min.Y, c.Z) + collapseOut * reach;
                float k = MathF.Min(collapseT / TopplePart, 1f), fall = MathF.Max(0f, collapseT - TopplePart);
                p.Axis = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, collapseOut));
                p.Angle = ToppleTo * k * k;
                var turn = Matrix4x4.CreateFromAxisAngle(p.Axis, p.Angle * MathF.PI / 180f);
                p.Offset = hinge + Vector3.Transform(c - hinge, turn) - c - Vector3.UnitY * (0.5f * 22f * fall * fall);
            }
        if (collapseT < -0.3f || !GameScene.DrawWorld) return;
        var r = Clock.Cosmetic;
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        foreach (var p in collapsing)
        {   // dust off its foot as it goes, and rolling out along the street
            var b = new Aabb(p.Bounds.Min + p.Offset, p.Bounds.Max + p.Offset);
            for (int i = 0; i < 2; i++)   // (thick while it falls, thinned out in seconds: the rooms it buries go brown, not for long)
                Puff(new Vector3(R(b.Min.X, b.Max.X), b.Min.Y + R(-1f, 3f), R(b.Min.Z, b.Max.Z)),
                    new Vector3(R(-2f, 2f), R(0.5f, 2.5f), R(-2f, 2f)) + collapseOut * R(1f, 4f), R(3f, 6.5f), R(3.5f, 6.5f),
                    new Color((byte)120, (byte)112, (byte)100, (byte)255), 0.35f, 150);
            Puff(new Vector3(R(b.Min.X, b.Max.X), R(1.2f, 4f), R(b.Min.Z, b.Max.Z)) + collapseOut * R(4f, 12f),
                collapseOut * R(3f, 7f) + new Vector3(R(-2f, 2f), R(0f, 0.6f), R(-2f, 2f)), R(4f, 7f), R(5f, 9f),
                new Color((byte)132, (byte)124, (byte)112, (byte)255), 0.12f, 160);
        }
    }

    // ---------------------------------------------------------------- what the rocket leaves burning (cosmetic only)
    (Vector3 Hole, Vector3 Outward, Vector3 Impact)? smoulderAt;
    int smoulderPuffs;   // (counted for scenarios: it never stops)

    /// <summary>For scenarios: how many puffs of the lingering smoke column and embers have gone up.</summary>
    public int SmoulderPuffs => smoulderPuffs;

    /// <summary>After the blast, for good: a thin column of smoke out of the front's hole and up the building, embers
    /// glowing and drifting off the burnt rooms. From Clock.Cosmetic (never the crumbling dice: play stays the same) and
    /// never counted as dust in the air (DustAt's light shafts).</summary>
    void Smoulder(float dt)
    {
        if (smoulderAt is not var (hole, outward, impact) || !GameScene.DrawWorld) return;
        var r = Clock.Cosmetic;
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        var side = Vector3.Cross(outward, Vector3.UnitY);
        if (r.NextDouble() < dt * 14f)  // the column: out of the gash and up the front in a thin grey plume, spreading as it
        {                               // rises (the user's "black circle": big dark puffs sat over the hole as one ball)
            smoulderPuffs++;
            bits.Add(new Bit { Pos = hole + outward * R(0.4f, 1.0f) + side * R(-1.6f, 1.6f) + Vector3.UnitY * R(-2f, 3f),
                Vel = outward * R(0.3f, 0.7f) + side * R(-0.2f, 0.2f), Size = R(0.8f, 1.6f), Life = R(10f, 14f),
                Color = new Color((byte)84, (byte)80, (byte)76, (byte)255), Dust = true, Lift = 1.7f, Alpha = 95, Ambient = true });
        }
        if (r.NextDouble() < dt * 3f)   // embers off the burnt edges of the hole and the rooms
            foreach (var at in (ReadOnlySpan<Vector3>)[hole, impact])
                bits.Add(new Bit { Pos = at + side * R(-1.8f, 1.8f) + new Vector3(R(-0.6f, 0.6f), R(-1.2f, 1.5f), R(-0.6f, 0.6f)),
                    Vel = new Vector3(R(-0.2f, 0.2f), R(0.15f, 0.6f), R(-0.2f, 0.2f)), Size = R(0.03f, 0.07f), Life = R(1.2f, 2.4f),
                    Color = new Color((byte)255, (byte)125, (byte)35, (byte)255), Dust = true, Lift = 0.5f, Alpha = 230, Glow = true, Ambient = true });
    }

    /// <summary>FlatBoom on its own (Art/build_city.py flat_blast; nothing in the story sets it off now: the RPG next door
    /// does this damage, WreckRooksFlat): the party wall by the kitchen blows in, what stood near it is thrown, soot and
    /// rubble round the breach, the front round the north flat's hole scorched and pocked. The collision is as built, so
    /// every way through the flat stays open. Its own seed: it plays the same every time.</summary>
    IEnumerator<float> RunFlatBoom()
    {
        var any = Pieces("FlatBoom.After");
        if (any.Count == 0) yield break;
        var (hit, outward) = BlowFlat(new Random(911), instant: false);
        Beat("blast");
        Juice.Shake(0.95f);
        Juice.Kick(5f);
        EventLog.Add("Story", "boom", "FlatBoom");   // GameAudio: the bang
        if (Vector3.Distance(player.Position, hit) < 9f) KnockDown(hit);
        LightEngine.AddFlash(hit, new Vector3(1f, 0.62f, 0.28f), 9f, 16f, 1.2f);
        var r = new Random(912);
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        Vector3 Ball(float s) => new Vector3(R(-1f, 1f), R(-1f, 1f), R(-1f, 1f)) * s;
        for (int i = 0; i < 48; i++)   // fire through the room and out of the hole, rolling into black smoke
            Puff(hit + Ball(1.2f), Ball(4f) + outward * R(-3f, 4f), R(0.4f, 1f), R(0.5f, 1.2f),
                i % 3 == 0 ? new Color((byte)255, (byte)230, (byte)150, (byte)255) : new Color((byte)255, (byte)130, (byte)40, (byte)255), 1.5f, 230, glow: true);
        for (int i = 0; i < 40; i++)
            Puff(hit + Ball(1.5f), Ball(2.5f) + outward * R(-1f, 3f), R(0.6f, 1.3f), R(3f, 5f), new Color((byte)46, (byte)42, (byte)38, (byte)255), 0.9f, 170);
        DustAt(any, hit, 30);
        yield return 1.5f;
        Beat("after");
        // Then smoke rolls out of the hole and up the front, and plaster dust sifts down in the room, for a while.
        var side = Vector3.Cross(outward, Vector3.UnitY);
        for (float t = 0f; t < 12f; t += 0.1f)
        {
            float fade = 1f - t / 12f;
            if (r.NextDouble() < 0.5 + 0.4 * fade)
                Puff(hit + outward * 0.5f + side * R(-1.5f, 1.5f) + Vector3.UnitY * R(-0.5f, 2.5f), outward * R(0.3f, 1f) + Vector3.UnitY * R(0.2f, 0.6f),
                    R(0.7f, 1.4f), R(5f, 8f), new Color((byte)58, (byte)54, (byte)50, (byte)255), 0.7f, (byte)(90 + 70 * fade));
            if (r.NextDouble() < 0.3 * fade) Dust(any[0], 1, at: hit - outward * R(0.5f, 2.5f) + side * R(-2f, 2f) + Vector3.UnitY * 1.5f);
            yield return 0.1f;
        }
        Beat("done");
    }

    /// <summary>The crash that wakes him (Story's chapter "wake"): something hits the building up over his flat. The ceiling
    /// over the sofa cracks and drops plaster round him in a burst and then in trickles, dust rolling through the room.
    /// Nothing it leaves blocks a way (bits only). Its own seed: it plays the same every time.</summary>
    IEnumerator<float> RunWakeCrash()
    {
        var at = player.Position;
        float floor = at.Y, ceiling = world.Raycast(at + Vector3.UnitY * 1f, Vector3.UnitY, 5f, out float up, out _, c => c.Solid) ? at.Y + 1f + up - 0.05f : at.Y + 2.8f;
        var r = new Random(1207);
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        Beat("crash");
        Vector3 Spot(float spread) => new(at.X + R(-spread, spread), ceiling, at.Z + R(-spread, spread));
        void Plaster(Vector3 from, int n, float burst)
        {
            for (int i = 0; i < n; i++)
            {
                byte k = (byte)R(170f, 225f);
                bits.Add(new Bit { Pos = from + new Vector3(R(-0.3f, 0.3f), 0f, R(-0.3f, 0.3f)), Vel = new Vector3(R(-1f, 1f) * burst, R(-1.5f, 0f), R(-1f, 1f) * burst),
                    Size = R(0.03f, 0.11f), Life = 30f, Color = new Color(k, (byte)(k - 6), (byte)(k - 18), (byte)255), Kind = RubblePool.Kind.Flake });
                Puff(from, new Vector3(R(-0.4f, 0.4f), R(-1.4f, -0.4f), R(-0.4f, 0.4f)), R(0.15f, 0.3f), R(1.2f, 2f), new Color((byte)205, (byte)195, (byte)175, (byte)255), -0.2f, 110);
            }
        }
        for (int i = 0; i < 6; i++) Plaster(Spot(2.2f), 6, 1.2f);   // the burst: chunks down all over round the sofa
        for (int i = 0; i < 18; i++) Puff(new Vector3(at.X + R(-1.8f, 1.8f), R(floor + 0.2f, floor + 1.4f), at.Z + R(-1.8f, 1f)), new Vector3(R(-0.8f, 0.8f), R(-0.1f, 0.2f), R(-0.8f, 0.8f)),
            R(0.3f, 0.55f), R(2f, 3.2f), new Color((byte)190, (byte)180, (byte)160, (byte)255), 0.05f, 90);   // dust rolling low through the room (not a sheet over the camera)
        yield return 0.5f;
        for (int i = 0; i < 14; i++) { Plaster(Spot(1.8f), 2, 0.3f); yield return R(0.12f, 0.35f); }   // then trickles
        Beat("done");
    }

    // ---------------------------------------------------------------- knocked flat by a blast (FlatBoom)
    // He faces the blast and falls on his back away from it (knock_down: UAL1's Death01, as made), lies there a moment,
    // then gets up (lie_to_idle, as made: it begins lying as knock_down ends, hips put where they lay). The controls are
    // his again once he's up. Drawing only follows the clips; play is this timeline (the clips' lengths), the same
    // every run. (No body loaded, as in unit tests: the clips' lengths as made, his feet where he stood.)
    const string KnockClip = "knock_down", UpClip = "lie_to_idle";
    const float KnockHitsFloor = 0.95f;   // s into knock_down: his back hits the floor (Death01, between its 0.71 and 1.04 s frames)
    float knockT = -1f, knockLen, upLen, knockYaw, knockWait;
    Vector3? knockPending;
    Vector3 knockFeet, knockUpRoot;

    /// <summary>For scenarios: "none", "falling" (down and lying), "getting_up".</summary>
    public string Knock => knockT < 0f ? "none" : knockT < knockLen ? "falling" : "getting_up";

    void KnockDown(Vector3 hit)
    {
        if (player.IsDead || knockT >= 0f) return;
        // In the air (a jump through the room): he goes down as he lands.
        if (player.State != PlayerState.Grounded) { knockPending = hit; knockWait = 2f; return; }
        knockPending = null;
        knockLen = player.ClipLength(KnockClip) is > 0f and var k ? k : 2.42f;
        upLen = player.ClipLength(UpClip) is > 0f and var u ? u : 1.54f;
        knockFeet = player.Position;
        knockYaw = MathF.Atan2(hit.X - knockFeet.X, hit.Z - knockFeet.Z);
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, knockYaw);
        static Vector3 Flat(Vector3 v) => v with { Y = 0f };
        Vector3 lay = knockFeet + Vector3.Transform(Flat(player.ClipHips(KnockClip, knockLen)), turn);
        knockUpRoot = lay - Vector3.Transform(Flat(player.ClipHips(UpClip, 0f)), turn);
        knockT = 0f;
        player.FaceDirection(new Vector3(MathF.Sin(knockYaw), 0f, MathF.Cos(knockYaw)));
        player.NoGrab(2f);
        Input.Blocked = a => !StoryDirector.passThrough.Contains(a);
        EventLog.Add("Player", "knocked down", "FlatBoom");
    }

    void StepKnock(float dt)
    {
        if (knockPending is Vector3 pending)
        {
            knockWait -= dt;
            if (knockWait <= 0f) knockPending = null;
            else if (player.State == PlayerState.Grounded) KnockDown(pending);
        }
        if (knockT < 0f) return;
        bool wasDown = knockT < knockLen, wasUp = knockT < KnockHitsFloor;
        knockT += dt;
        player.Position = knockFeet;
        player.Velocity = Vector3.Zero;
        if (wasUp && knockT >= KnockHitsFloor) { EventLog.Add("Story", "thrown", "FlatBoom"); Juice.Shake(0.35f); }   // GameAudio: the body fall
        if (knockT < knockLen) { player.ScriptedClip = (KnockClip, knockT, false, knockFeet, knockYaw); return; }
        if (wasDown) EventLog.Add("Story", "gets up", "FlatBoom");
        if (knockT < knockLen + upLen) { player.ScriptedClip = (UpClip, knockT - knockLen, false, knockUpRoot, knockYaw); return; }
        // Up: where the clip left him standing (if there's room), the controls back.
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, knockYaw);
        var h = player.ClipHips(UpClip, upLen);
        var stand = knockUpRoot + Vector3.Transform(h with { Y = 0f }, turn);
        stand.Y = knockFeet.Y;
        if (world.IsBoxFree(stand + new Vector3(0f, 0.05f, 0f), GameSettings.PlayerRadius, GameSettings.PlayerHeight - 0.05f)) player.TeleportTo(stand);
        player.FaceDirection(new Vector3(MathF.Sin(knockYaw), 0f, MathF.Cos(knockYaw)));
        player.ScriptedClip = null;
        Input.Blocked = null;
        knockT = -1f;
        EventLog.Add("Player", "up", "FlatBoom");
    }

    /// <summary>The RPG next door (RunNorthFlatRocket) strikes the party wall: the same blast blows it in across your
    /// living room, throws what stood near it, and scorches the front round the north flat's hole. Once only; the
    /// FlatBoom flag keeps it for a restart or Continue (GameScene calls Already).</summary>
    void WreckRooksFlat(Vector3 rpgHit)
    {
        if (Pieces("FlatBoom.After").Count == 0 || runs.Any(r => r.Name == "FlatBoom")) return;
        BlowFlat(new Random(911), instant: false, rpgHit);
        StoryState.SetFlag("FlatBoom");
        runs.Add(new EventRun { Name = "FlatBoom", Steps = Enumerable.Empty<float>().GetEnumerator(), Beat = "done", Done = true });
    }

    /// <summary>The blast's damage to your flat: what it leaves shows, the party wall's blocks blow in and the things
    /// near it are thrown, away from where it struck (at once when instant, else rippling out from it). Returns where it
    /// struck and the way out to the street.</summary>
    (Vector3 Hit, Vector3 Outward) BlowFlat(Random r, bool instant, Vector3? origin = null)
    {
        // origin: the RPG's impact on the party wall (RunNorthFlatRocket): the damage runs out from there
        var hit = origin ?? MarkerAt("NorthFlatRocket.Impact") ?? MarkerAt("FlatBoom.Hit") ?? Middle(Pieces("FlatBoom.After"));
        static Vector3 Flat(Vector3 v) { v.Y = 0f; return v.LengthSquared() > 1e-6f ? Vector3.Normalize(v) : Vector3.UnitX; }
        var front = MarkerAt("NorthFlatRocket.Hit");
        Vector3 outward = front is Vector3 f ? Flat(f - hit) : Vector3.UnitX;
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        Vector3 Away(Piece p) => Flat(p.Bounds.Center - hit);
        float Dist(Piece p) => Vector3.Distance(p.Bounds.Center, hit);
        float k = instant ? 0f : 1f;
        Show(Pieces("FlatBoom.After"));
        // the wall's blocks across the room (the plaster breaks up where it lands, into the rubble it leaves)
        Fracture(Pieces("FlatBoom.Inner"), p => k * Dist(p) * 0.015f, p => Away(p) * R(3f, 7f) + Vector3.UnitY * R(0.5f, 2.5f));
        // the furniture and the fridge land and stay, scorched
        Scorch(Pieces("FlatBoom.Hurl"), hit);
        Fracture(Pieces("FlatBoom.Hurl"), p => k * Dist(p) * 0.02f,
            p => Away(p) * (10f / (1f + Dist(p) * 0.4f)) * R(0.7f, 1.2f) + Vector3.UnitY * R(1f, 3f), keep: true);
        return (hit, outward);
    }

    /// <summary>The level as an event left it, with nothing to see happen (a restart after the intro's boom, or the dev
    /// menu): its pieces thrown and settled, what it leaves showing, no smoke.</summary>
    public void Already(string name)
    {
        if (runs.Any(r => r.Name == name)) return;
        if (name == "NorthFlatRocket" && Pieces("NorthFlatRocket.Floor").Count > 0)
        {   // the front blown out, the floors gone, the rooms wrecked: as the rocket left it
            var impact = MarkerAt("NorthFlatRocket.Impact") ?? Middle(Pieces("NorthFlatRocket.Floor"));
            var hit = MarkerAt("NorthFlatRocket.Hit") ?? impact;
            var away = hit - impact; away.Y = 0f;
            BlowNorthFlat(new Random(703), instant: true, impact, hit, away.LengthSquared() > 1e-6f ? Vector3.Normalize(away) : Vector3.UnitX);
            for (int i = 0; i < 300; i++) FixedUpdate(Tick);
            bits.RemoveAll(b => !b.Ambient);
            hazeFrom = double.NegativeInfinity;   // its dust already hangs over everything
            huntOnRestart = true;   // the helicopter's still out there if he's still inside (Crumbling.Helicopter.cs)
            runs.Add(new EventRun { Name = name, Steps = Enumerable.Empty<float>().GetEnumerator(), Beat = "settled", Done = true });
            return;
        }
        if (name != "FlatBoom" || Pieces("FlatBoom.After").Count == 0) return;
        BlowFlat(new Random(911), instant: true, MarkerAt("NorthFlatRocket.Impact"));   // as the RPG left it (the same origin)
        for (int i = 0; i < 300; i++) FixedUpdate(Tick);   // let the debris fly and land
        bits.Clear();
        runs.Add(new EventRun { Name = name, Steps = Enumerable.Empty<float>().GetEnumerator(), Beat = "done", Done = true });
    }

    Vector3? MarkerAt(string tag) => level.Boxes.FirstOrDefault(b => b.Tag == tag) is { } m ? LevelLoader.ToVector3(m.Position) : null;
    void DrawRocket()
    {
        if (rocketAt is not Vector3 r) return;
        var warhead = new Color((byte)95, (byte)100, (byte)70, (byte)255);   // as RpgAmbush's
        DrawCylinderEx(r - rocketDir * 0.35f, r + rocketDir * 0.2f, 0.06f, 0.06f, 8, warhead);
        DrawCylinderEx(r + rocketDir * 0.2f, r + rocketDir * 0.45f, 0.09f, 0.01f, 8, warhead);
        BeginBlendMode(BlendMode.Additive);
        DrawSphere(r - rocketDir * 0.45f, 0.16f, new Color((byte)255, (byte)170, (byte)60, (byte)220));
        DrawSphere(r - rocketDir * 0.45f, 0.3f, new Color((byte)255, (byte)120, (byte)30, (byte)70));
        EndBlendMode();
    }

    IEnumerator<float> VaultDoor()
    {
        var door = Pieces("Levers.VaultDoor");
        Beat("opening");
        yield return 0.4f;
        Move(door, new Vector3(0f, -8.8f * Stud, 0f), 2.6f, t => t < 0.5f ? 8f * t * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 4f) / 2f);
        yield return 2.2f;
        foreach (var p in door) foreach (var c in p.Parts) if (c.InWorld) world.Remove(c);   // the way is open
        yield return 0.4f;
        Beat("open");
    }
}
