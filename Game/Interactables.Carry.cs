using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// "carry" things: hold E and he walks over to the decor lying where "carryFrom" puts it, picks it up off the floor in
/// both hands (UAL2's Farm_Harvest, as pick_up), carries it (Walk_Carry_Loop, as walk_carry) to the second stand and
/// lowers it into the place the level has it: the end of the pick-up played back down, then up again as made. The
/// decor itself never moves: until it's back it's drawn here, turned and moved from its own place, and the last of the
/// lowering eases that turn and move to none, so it ends exactly where the level has it (then the decor draws it again).
/// Only drawing follows his hands; play (where he stands, when it ends) is the timeline below, the same every run.
/// </summary>
public sealed partial class Interactables
{
    public sealed class CarryJob
    {
        public readonly DecorData Decor;
        public readonly Vector3 Rest;           // the decor's middle where the level has it
        public readonly Vector3 Size;
        public readonly Vector3 Floor;          // its middle where it lies at first
        public readonly Quaternion FloorTurn;   // and how it lies there, from how the level has it
        public readonly Vector3 PickStand, PutStand;
        public Vector3 At;                      // drawn now: its middle...
        public Quaternion Turn = Quaternion.Identity;   // ...and its turn from rest
        public bool Back;                       // put back: the decor draws it again

        public CarryJob(DecorData decor, float[] from, float[] stands)
        {
            Decor = decor;
            Size = LevelLoader.ToVector3(decor.Size);
            Rest = LevelLoader.ToVector3(decor.Position) + new Vector3(0f, Size.Y * 0.5f, 0f);
            FloorTurn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, from[3] * MathF.PI / 180f)
                      * Quaternion.CreateFromAxisAngle(Vector3.UnitX, from[4] * MathF.PI / 180f);
            // Resting on the floor: its middle as high as its turned box reaches down.
            var m = Matrix4x4.CreateFromQuaternion(FloorTurn);
            float down = MathF.Abs(m.M12) * Size.X * 0.5f + MathF.Abs(m.M22) * Size.Y * 0.5f + MathF.Abs(m.M32) * Size.Z * 0.5f;
            Floor = new Vector3(from[0], from[1] + down, from[2]);
            PickStand = new Vector3(stands[0], 0f, stands[1]);
            PutStand = new Vector3(stands[2], 0f, stands[3]);
            At = Floor; Turn = FloorTurn;
        }
    }

    // The clips' times (s, as made: Farm_Harvest is 2.5 s) and paces (m/s, their planted toes: walk 1.05, walk_carry 0.669).
    const float WalkPace = 1.05f, CarryPace = 0.669f;
    const float GrabAt = 0.9f;       // pick_up: both hands at the floor
    const float LiftedAt = 1.8f;     // pick_up: up to the waist again, where the carry takes over (and the put-down starts back from)
    const float LowAt = 1.3f;        // pick_up: hands down at a seat's height (the put-down's lowest)
    const float PickEnd = 2.5f;
    const float TurnTime = 0.45f;    // a turn on the spot

    Use? carrying;
    float carryT;
    readonly List<(string Clip, float From, float To, bool Loop, Vector3 A, Vector3 B, float YawA, float YawB, float Time, string Beat)> beats = new();
    Vector3 carryOffset;             // (drawing) the load's middle from between his hands, in his own frame, at the grab
    Quaternion carryHeld;            // (drawing) its turn in his frame at the grab
    float carryYaw;                  // his yaw now
    float carryFloor;                // his feet's height when it began (kept: he's walked, not pushed, over the floor)
    static readonly Vector3 HeldOffset = new(0f, 0.06f, 0.1f);   // the load's middle from between his hands once lifted (his frame: up, forward)
    const float SettleTime = 0.5f;   // s after the grab for the load to settle into his hands
    long carryFrame = -1;

    /// <summary>Scenarios: where the carry is ("none", "walk", "pick", "carry", "turn", "put", "rise"), and how far the
    /// load is from where the level has it (m, plus its turn's degrees / 100): 0 when it's back.</summary>
    public string CarryBeat => carrying == null ? "none" : CurrentBeat().Beat;
    public float CarryError => uses.Select(u => u.Carry).Concat(doneJobs).Where(j => j != null)
        .Select(j => Vector3.Distance(j!.At, j.Rest) + 2f * MathF.Acos(Math.Clamp(MathF.Abs(j.Turn.W), 0f, 1f)) * 180f / MathF.PI / 100f)
        .DefaultIfEmpty(0f).Max();
    public int CarriesDone => doneJobs.Count;
    public Vector3 CarryAt => carrying?.Carry?.At ?? Vector3.Zero;   // (scenarios) the load's middle as drawn
    public Vector3 HandsAt => player.HandsMid ?? Vector3.Zero;        // (scenarios) between his hands as drawn
    readonly List<CarryJob> doneJobs = new();

    static float YawTo(Vector3 from, Vector3 to) => MathF.Atan2(to.X - from.X, to.Z - from.Z);

    void StartCarry(Use u)
    {
        var j = u.Carry!;
        carrying = u;
        carryT = 0f;
        Input.Blocked = a => !StoryDirector.passThrough.Contains(a);
        var feet = player.Position;
        float y = carryFloor = feet.Y;
        Vector3 p1 = j.PickStand with { Y = y }, p2 = j.PutStand with { Y = y };
        float yaw0 = MathF.Atan2(player.Facing.X, player.Facing.Z);
        float pickYaw = YawTo(p1, j.Floor), putYaw = YawTo(p2, j.Rest);
        beats.Clear();
        float d1 = Vector3.Distance(feet with { Y = 0f }, p1 with { Y = 0f });
        float yaw = yaw0;
        if (d1 > 0.05f)
        {
            float go = YawTo(feet, p1);
            beats.Add(("walk", 0f, 0f, true, feet, p1, yaw, go, d1 / WalkPace, "walk"));
            yaw = go;
        }
        beats.Add(("idle", 0f, 0f, true, p1, p1, yaw, pickYaw, TurnTime, "turn"));
        beats.Add(("pick_up", 0f, LiftedAt, false, p1, p1, pickYaw, pickYaw, LiftedAt, "pick"));
        float go2 = YawTo(p1, p2);
        beats.Add(("walk_carry", 0f, 0f, true, p1, p1, pickYaw, go2, TurnTime, "carry"));
        beats.Add(("walk_carry", 0f, 0f, true, p1, p2, go2, go2, Vector3.Distance(p1, p2) / CarryPace, "carry"));
        beats.Add(("walk_carry", 0f, 0f, true, p2, p2, go2, putYaw, TurnTime, "carry"));
        beats.Add(("pick_up", LiftedAt, LowAt, false, p2, p2, putYaw, putYaw, LiftedAt - LowAt, "put"));
        beats.Add(("pick_up", LowAt, PickEnd, false, p2, p2, putYaw, putYaw, PickEnd - LowAt, "rise"));
        if (u.Thing.Sets is { Length: > 0 } flag && !flags.Contains(flag)) { StoryState.SetFlag(flag); EventLog.Add("Use", "set", flag); }
        Uses++;
        EventLog.Add("Use", "carry started", u.Thing.Tag);
    }

    (string Clip, float From, float To, bool Loop, Vector3 A, Vector3 B, float YawA, float YawB, float Time, string Beat) CurrentBeat()
        => CurrentBeat(out _, out _);

    (string Clip, float From, float To, bool Loop, Vector3 A, Vector3 B, float YawA, float YawB, float Time, string Beat) CurrentBeat(out float into, out int index)
    {
        float t = carryT;
        for (index = 0; index < beats.Count; index++)
        {
            if (t < beats[index].Time || index == beats.Count - 1) { into = MathF.Min(t, beats[index].Time); return beats[index]; }
            t -= beats[index].Time;
        }
        into = 0f; index = 0;
        return beats[0];
    }

    float BeatStart(string beat)
    {
        float t = 0f;
        foreach (var b in beats) { if (b.Beat == beat) return t; t += b.Time; }
        return t;
    }

    void StepCarry(float dt)
    {
        var u = carrying!;
        var j = u.Carry!;
        string was = CurrentBeat().Beat;
        carryT += dt;
        float total = beats.Sum(b => b.Time);
        var b = CurrentBeat(out float into, out _);
        if (b.Beat != was)
        {
            if (b.Beat == "carry") EventLog.Add("Use", "picked up", u.Thing.Tag);
            if (b.Beat == "rise") EventLog.Add("Use", "put down", u.Thing.Tag);
        }
        float k = b.Time > 0f ? Math.Clamp(into / b.Time, 0f, 1f) : 1f;
        float turn = MathUtil.SmoothStep(MathF.Min(1f, k * (b.Beat == "walk" ? b.Time / MathF.Min(b.Time, 0.3f) : 1f)));
        carryYaw = LerpAngle(b.YawA, b.YawB, turn);
        Vector3 feet = Vector3.Lerp(b.A, b.B, k);
        player.Position = feet with { Y = carryFloor };
        player.Velocity = Vector3.Zero;
        float clipT = b.Loop ? into : b.From + (b.To - b.From) * k;
        player.ScriptedClip = (b.Clip, clipT, b.Loop, player.Position, carryYaw);
        if (b.Beat == "rise" && !j.Back) { j.At = j.Rest; j.Turn = Quaternion.Identity; j.Back = true; DecorRenderer.Hidden.Remove(j.Decor); }
        if (carryT < total) return;

        // Done: the controls back, facing the sofa; no prompt there ever again.
        player.ScriptedClip = null;
        player.FaceDirection(new Vector3(MathF.Sin(carryYaw), 0f, MathF.Cos(carryYaw)));
        Input.Blocked = null;
        uses.Remove(u);
        doneJobs.Add(j);
        carrying = null;
        EventLog.Add("Use", "put back", u.Thing.Tag);
    }

    static float LerpAngle(float a, float b, float t)
    {
        float d = MathF.IEEERemainder(b - a, MathF.Tau);
        return a + d * t;
    }

    /// <summary>The load where it is now (on the floor, in his hands, coming down into its place), drawn as the decor is.</summary>
    void DrawCarried(WorldLighting? light)
    {
        foreach (var u in uses)
        {
            if (u.Carry is not { Back: false } j) continue;
            if (u == carrying && Clock.Frame != carryFrame) { carryFrame = Clock.Frame; PlaceLoad(j); }
            var box = Aabb.FromCenter(j.Rest, j.Size);
            Rlgl.DrawRenderBatchActive();
            Rlgl.PushMatrix();
            Rlgl.Translatef(j.At.X, j.At.Y, j.At.Z);
            var q = Quaternion.Normalize(j.Turn);
            if (q.W < 0f) q = -q;
            float angle = 2f * MathF.Acos(Math.Clamp(q.W, -1f, 1f)), sin = MathF.Sqrt(MathF.Max(0f, 1f - q.W * q.W));
            if (angle > 1e-5f && sin > 1e-6f) Rlgl.Rotatef(angle * 180f / MathF.PI, q.X / sin, q.Y / sin, q.Z / sin);
            Rlgl.Translatef(-j.Rest.X, -j.Rest.Y, -j.Rest.Z);
            light?.SetSurface(Surface.None);
            ModelLibrary.DrawFitted(j.Decor.Model!, box, j.Decor.ModelTurn(j.Decor.Seed ?? NatureRenderer.SeedFrom(LevelLoader.ToVector3(j.Decor.Position))),
                                    doubleSided: true, surface: Surfaces.Parse(j.Decor.Surface, ""));
            Rlgl.DrawRenderBatchActive();
            Rlgl.PopMatrix();
        }
    }

    /// <summary>(drawing) Where the load is this frame: on the floor till his hands reach it, then held where they are
    /// (as it was in them at the grab, turning upright on the way), and over the put-down eased into its place.</summary>
    void PlaceLoad(CarryJob j)
    {
        var b = CurrentBeat(out float into, out _);
        float since = carryT - BeatStart("pick");
        if (b.Beat is "walk" or "turn" || since < GrabAt) { j.At = j.Floor; j.Turn = j.FloorTurn; return; }
        var body = Quaternion.CreateFromAxisAngle(Vector3.UnitY, carryYaw);
        var inv = Quaternion.Inverse(body);
        Vector3 hands = player.HandsMid ?? player.Position + Vector3.Transform(new Vector3(0f, 0.9f, 0.45f), body);
        if (carryHeldFor != carrying)
        {   // the grab: keep it as it lies, from between his hands, in his frame
            carryHeldFor = carrying;
            carryOffset = Vector3.Transform(j.Floor - hands, inv);
            carryHeld = inv * j.FloorTurn;
        }
        // Upright as it will sit by the time he turns to put it down: its turn in his frame then is the rest's.
        float putYaw = beats[^1].YawB;
        var restInBody = Quaternion.Inverse(Quaternion.CreateFromAxisAngle(Vector3.UnitY, putYaw));
        float carryStart = BeatStart("carry");
        // Upright while he lifts, so it doesn't swing out tilted as he turns away with it.
        float up = MathUtil.SmoothStep(Math.Clamp((since - GrabAt) / MathF.Max(0.01f, carryStart - BeatStart("pick") - GrabAt), 0f, 1f));
        var held = Quaternion.Slerp(carryHeld, restInBody, up);
        float settle = MathUtil.SmoothStep(Math.Clamp((since - GrabAt) / SettleTime, 0f, 1f));
        Vector3 inHands = hands + Vector3.Transform(Vector3.Lerp(carryOffset, HeldOffset, settle), body);
        Quaternion turnHeld = body * held;
        float down = b.Beat == "put" ? MathUtil.SmoothStep(Math.Clamp(into / b.Time, 0f, 1f)) : 0f;
        j.At = Vector3.Lerp(inHands, j.Rest, down);
        j.Turn = Quaternion.Slerp(turnHeld, Quaternion.Identity, down);
    }
    Use? carryHeldFor;
}
