using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// The north flat's rocket comes from a helicopter (RunNorthFlatRocket): as Rook steps into the room it rises into the
/// window over the street, a gunman in its open side door shoulders an RPG and fires; the rocket leaves the launcher's
/// muzzle (backblast, smoke) on the near-miss path, and the helicopter banks away and is gone. Models from
/// Art/build_helicopter.py (heli_body, heli_rotor, heli_tail_rotor, rpg); the gunman is the crew's body with its rifle
/// hold. Scenarios: game.TestCrumbling.Heli (none, arriving, aiming, fired, leaving, gone), .RocketFromMuzzle.
/// It's play only through the rocket's start (where the muzzle is), worked out from the timeline, never from drawing.
/// </summary>
public sealed partial class Crumbling
{
    // Model space (game: x across, the door side -x; y up; nose +z), from build_helicopter.py: Blender (x, y, z) -> (x, z, -y).
    static readonly Vector3 HeliHub = new(0f, 3.55f, -0.3f), HeliTail = new(0.32f, 2.95f, -8.75f);
    static readonly Vector3 HeliDoor = new(-1.0f, 0.62f, -0.3f);   // the gunman's feet, on the door sill
    const float MuzzleAhead = 0.62f, BoreUp = 0.06f;              // rpg.glb: the bore over the grip, the muzzle ahead of it
    const float HeliStandOff = 24f;   // the muzzle this far from the rocket's impact (its rotor clears the front by ~8 m)
    const float HeliArrive = 2.4f, HeliLeaveAfter = 1.0f, HeliLeave = 7f;

    enum HeliPhase { None, Arriving, Aiming, Fired, Leaving, Gone, Hunting, Lost }
    HeliPhase heli;

    // The hunt (after the fall: matthew, "the alley is to hide from the helicopter"). Once he has landed (zone Pro_Landed)
    // and it has gone, it comes back over the street and sweeps a searchlight through the tower's front (the shop's
    // shutters on the ground floor) at his storey, closing in on where he is; out in the open the beam sits on him.
    // Under the alley's iron roof it loses him: the beam runs along the roof a few seconds, then it leaves for good.
    // Pressure only: no damage, no fail (a story game). Lost is decided by the alley's box, never a ray: the roof
    // sheets don't collide and the shop front's collider is a blank wall, so a ray would see through the one and
    // never through the other.
    const float StreetX = 2.5f, PerchY = 22f, FrontX = -7.3f;   // over the street's middle, clear of the facades; the front wall
    const float AlleyX0 = -27.6f, AlleyX1 = -7.9f, AlleyZ0 = 81.9f, AlleyZ1 = 85.5f, RoofY = 3.2f;   // port_prologue_edits.py alley()
    static readonly Vector3 HeliLamp = new(0f, 0.45f, 2.5f);   // under the nose
    bool huntCalled, huntDone, spotted, huntOnRestart;
    float searchZ, searchY;
    Vector3 beamAt, heliVel;
    /// <summary>For scenarios: where the searchlight's beam ends (on him, or sweeping the front at his storey).</summary>
    public Vector3 HeliBeam => beamAt;
    /// <summary>For scenarios: is the beam on him (out in the open, hunting)?</summary>
    public bool HeliSeesHim { get; private set; }

    bool InAlley(Vector3 p) => p.X > AlleyX0 && p.X < AlleyX1 && p.Z > AlleyZ0 && p.Z < AlleyZ1 && p.Y < RoofY;

    void HeliHuntBegin()
    {
        heli = HeliPhase.Hunting; heliT = 0f;
        searchZ = Math.Clamp(player.Position.Z, 66f, 81f); searchY = player.Position.Y;
        // it comes back in from up the street, high
        heliPos = new Vector3(StreetX + 10f, PerchY + 12f, searchZ + 70f); heliVel = Vector3.Zero;
        heliYaw = MathF.PI;
        EventLog.Add("Helicopter", "hunting", "");
    }

    /// <summary>The hunt's tick: where it wants to be, where the beam goes, and whether he's got away.</summary>
    void HeliHunt(float dt)
    {
        var p = player.Position;
        if (heli == HeliPhase.Hunting && InAlley(p))
        {
            heli = HeliPhase.Lost; heliT = 0f; HeliSeesHim = false;
            EventLog.Add("Helicopter", "lost", "");
        }
        Vector3 target;
        if (heli == HeliPhase.Lost)
        {   // it runs the beam along the roof he went under, then gives up
            float k = Math.Clamp(heliT / 3.5f, 0f, 1f);
            target = new Vector3(AlleyX1 - 1f - k * 16f, RoofY + 0.2f, (AlleyZ0 + AlleyZ1) / 2f);
            if (heliT >= 3.5f)
            {
                heli = HeliPhase.Leaving; heliT = 0f; heliLeaveVel = Vector3.Zero; huntDone = true;
                heliAway = Vector3.UnitX; HeliSeesHim = false;
                EventLog.Add("Helicopter", "leaving", "lost him");
                return;
            }
        }
        else
        {
            // it closes in on him slowly (it can't see in, it guesses): the sweep's middle drifts after him
            searchZ += (Math.Clamp(p.Z, 66f, 81f) - searchZ) * (1f - MathF.Exp(-dt * 0.35f));
            searchY += (p.Y - searchY) * (1f - MathF.Exp(-dt * 1.5f));
            HeliSeesHim = p.X > FrontX + 0.3f;   // out of the building, not under the roof: in the open
            target = HeliSeesHim
                ? p
                : new Vector3(FrontX - 1.5f + 1.1f * MathF.Sin(heliClock * 0.53f), searchY, searchZ + 4.5f * MathF.Sin(heliClock * 0.8f));
            if (HeliSeesHim && !spotted) EventLog.Add("Helicopter", "spotted", "");
            spotted = HeliSeesHim;
        }
        // the beam swings onto its target (a searchlight has weight), never jumps
        beamAt = heliT < dt * 1.5f && heli == HeliPhase.Hunting ? target : beamAt + (target - beamAt) * (1f - MathF.Exp(-dt * 3f));

        // where it holds: over the street, a little up from the beam, high enough to clear the facades with its rotor
        var want = new Vector3(StreetX, PerchY, Math.Clamp(beamAt.Z + 6f, 62f, 94f));
        var acc = (want - heliPos) * 1.2f - heliVel * 1.6f;   // a damped spring: it drifts in, never snaps
        heliVel += acc * dt;
        if (heliVel.Length() > 22f) heliVel = Vector3.Normalize(heliVel) * 22f;
        heliPos += heliVel * dt;
        // the nose (its lamp) toward the beam
        Vector3 d = beamAt - heliPos;
        float yawTo = MathF.Atan2(d.X, d.Z), dy = MathF.IEEERemainder(yawTo - heliYaw, MathF.Tau);
        heliYaw += dy * (1f - MathF.Exp(-dt * 1.5f));
    }

    /// <summary>The lamp under its nose (world).</summary>
    Vector3 HeliLampAt() => heliPos + Vector3.Transform(HeliLamp, heliRot);
    float heliT, heliClock, heliYaw, rotorAngle, tailAngle;
    Vector3 heliHover, heliAim, heliAway;   // where it hovers, the gunman's aim (the rocket's line), the way it leaves
    Vector3 heliPos, heliLeaveVel; Quaternion heliRot = Quaternion.Identity;
    float aimUp;
    FullBody? gunman;
    Vector3? launchedFrom;

    /// <summary>For scenarios: the helicopter's part in the event (none, arriving, aiming, fired, leaving, gone).</summary>
    public string Heli => heli.ToString().ToLowerInvariant();
    /// <summary>For scenarios: how far the rocket started from the launcher's muzzle (m; -1 before it fires).</summary>
    public float RocketFromMuzzle { get; private set; } = -1f;
    /// <summary>0..1: how loud its rotor is (GameAudio's rotor loop).</summary>
    public float HeliLoudness { get; private set; }
    /// <summary>While it comes in and fires: where the view turns to (GameScene steers the camera there).</summary>
    public Vector3? HeliLook => heli is HeliPhase.Arriving or HeliPhase.Aiming or HeliPhase.Fired ? heliPos + Vector3.UnitY * 1.6f : null;

    /// <summary>Put it below the window, out over the street, set to rise so that at the hover its muzzle is at `muzzle`
    /// pointing at `target`.</summary>
    void HeliBegin(Vector3 muzzle, Vector3 target)
    {
        heliAim = Vector3.Normalize(target - muzzle);
        var flat = new Vector3(heliAim.X, 0f, heliAim.Z);
        flat = flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : Vector3.UnitX;
        heliAway = -flat;
        heliYaw = MathF.Atan2(flat.Z, -flat.X);   // its door side (model -x) faces the building
        // The hover: from the muzzle back along the launcher to the gunman's feet, then to the helicopter's origin.
        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitY, heliYaw);
        Vector3 feet = muzzle - GripOffset(flat) - heliAim * MuzzleAhead;
        heliHover = feet - Vector3.Transform(HeliDoor, q);
        heli = HeliPhase.Arriving; heliT = 0f; heliClock = 0f; aimUp = 0f; RocketFromMuzzle = -1f; launchedFrom = null;
        PlaceHeli(0f);
        EventLog.Add("Helicopter", "arriving", $"{heliHover.X:0.0} {heliHover.Y:0.0} {heliHover.Z:0.0}");
    }

    /// <summary>From his feet to the launcher's bore at the grip: on his right shoulder.</summary>
    static Vector3 GripOffset(Vector3 facing)
    {
        Vector3 right = Vector3.Normalize(Vector3.Cross(facing, Vector3.UnitY));
        return Vector3.UnitY * 1.5f + right * 0.17f + facing * 0.05f;
    }

    /// <summary>Where the launcher's muzzle is right now (the gunman aims along heliAim).</summary>
    Vector3 HeliMuzzle()
    {
        Vector3 facing = Vector3.Transform(-Vector3.UnitX, heliRot);
        facing.Y = 0f; facing = Vector3.Normalize(facing);
        Vector3 feet = heliPos + Vector3.Transform(HeliDoor, heliRot);
        return feet + GripOffset(facing) + heliAim * MuzzleAhead;
    }

    void HeliFire()
    {
        var m = HeliMuzzle();
        launchedFrom = m;
        heli = HeliPhase.Fired; heliT = 0f;
        // the backblast out of the tube's back, the flash at the muzzle
        LightEngine.AddFlash(m, new Vector3(1f, 0.7f, 0.35f), 4f, 10f, 0.35f);
        var r = new Random(41);
        float R(float a, float b) => a + (float)r.NextDouble() * (b - a);
        Vector3 back = m - heliAim * (MuzzleAhead + 0.45f);
        for (int i = 0; i < 18; i++)
            Puff(back + new Vector3(R(-0.2f, 0.2f), R(-0.2f, 0.2f), R(-0.2f, 0.2f)), -heliAim * R(4f, 9f) + new Vector3(R(-1f, 1f), R(-0.5f, 1f), R(-1f, 1f)),
                 R(0.3f, 0.7f), R(0.8f, 1.6f), i % 3 == 0 ? new Color((byte)255, (byte)170, (byte)70, (byte)255) : new Color((byte)170, (byte)165, (byte)155, (byte)255),
                 0.5f, 170, glow: i % 3 == 0);
        for (int i = 0; i < 6; i++)
            Puff(m + heliAim * 0.2f, heliAim * R(1f, 3f) + new Vector3(R(-0.5f, 0.5f), R(0f, 0.5f), R(-0.5f, 0.5f)), R(0.2f, 0.4f), R(0.5f, 1f),
                 new Color((byte)200, (byte)195, (byte)185, (byte)255), 0.4f, 150);
        EventLog.Add("Helicopter", "fired", $"{m.X:0.00} {m.Y:0.00} {m.Z:0.00}");
    }

    void UpdateHeli(float dt)
    {
        if (heli == HeliPhase.None && huntOnRestart && !huntDone)
        {   // a restart or Continue after the rocket: if he's still in the tower, it comes back for him; past it, never
            var p = player.Position;
            bool inTower = p.X < FrontX && p.X > AlleyX0 && p.Z > 64f && p.Z < AlleyZ0 && p.Y < 12f;
            if (!inTower) huntDone = true;
            else if ((heliT += dt) > 1.5f) { huntCalled = true; HeliHuntBegin(); }
        }
        if (heli != HeliPhase.None && !huntCalled && PlayerInside("Pro_Landed")) huntCalled = true;
        // never on the frame it went (rpg_helicopter: gone and silent); not if he's already under the roof
        if (heli == HeliPhase.Gone && huntCalled && !huntDone && heliT > 0.5f)
        {
            if (InAlley(player.Position)) huntDone = true; else HeliHuntBegin();
        }
        if (heli == HeliPhase.Gone) heliT += dt;
        if (heli is HeliPhase.None or HeliPhase.Gone) { HeliLoudness = 0f; return; }
        heliT += dt; heliClock += dt;
        rotorAngle = (rotorAngle + dt * 5.2f * MathF.Tau) % MathF.Tau;   // ~310 rpm
        tailAngle = (tailAngle + dt * 26f * MathF.Tau) % MathF.Tau;
        if (heli == HeliPhase.Arriving)
        {
            aimUp = Math.Clamp((heliT - 1.3f) / 0.7f, 0f, 1f);
            if (heliT >= HeliArrive - 0.5f) { heli = HeliPhase.Aiming; EventLog.Add("Helicopter", "aiming", ""); }
        }
        else if (heli == HeliPhase.Aiming) aimUp = 1f;
        else if (heli == HeliPhase.Fired && heliT >= HeliLeaveAfter)
        {
            heli = HeliPhase.Leaving; heliT = 0f; heliLeaveVel = Vector3.Zero;
            EventLog.Add("Helicopter", "leaving", "");
        }
        else if (heli == HeliPhase.Leaving && heliT >= HeliLeave)
        {
            heli = HeliPhase.Gone; HeliLoudness = 0f; heliT = 0f;
            EventLog.Add("Helicopter", "gone", "");
            return;
        }
        if (heli is HeliPhase.Hunting or HeliPhase.Lost) HeliHunt(dt);
        if (heli == HeliPhase.Leaving) aimUp = MathF.Max(0f, aimUp - dt * 1.5f);
        PlaceHeli(dt);
        // the downwash: dust kicked up off whatever is under it (the street), while it's low enough to reach
        if (Clock.Frame % 6 == 0 && heli != HeliPhase.Leaving
            && world.Raycast(heliPos + Vector3.UnitY * 0.2f, -Vector3.UnitY, 40f, out float d, out _, c => c.Solid))
        {
            Vector3 g = heliPos - Vector3.UnitY * (d - 0.2f);
            float a = (float)(Clock.Cosmetic.NextDouble() * MathF.Tau), reach = 1f - d / 40f;
            var out_ = new Vector3(MathF.Cos(a), 0f, MathF.Sin(a));
            Puff(g + out_ * 2f + Vector3.UnitY * 0.3f, out_ * (4f + 4f * reach) + Vector3.UnitY * 0.6f, 0.8f, 1.6f,
                 new Color((byte)150, (byte)135, (byte)110, (byte)255), 0.3f, (byte)(40 + 90 * reach));
        }
    }

    /// <summary>Where it is this tick: rising into the hover, holding it (swaying), then banking away and climbing off.</summary>
    void PlaceHeli(float dt)
    {
        float t = heliT, bank = 0f, pitch = 0f, yaw = heliYaw;
        float hoverT = heliClock;
        Vector3 sway = new(0.18f * MathF.Sin(hoverT * 1.1f), 0.1f * MathF.Sin(hoverT * 1.7f + 1f), 0.18f * MathF.Cos(hoverT * 0.8f));
        switch (heli)
        {
            case HeliPhase.Arriving:
            {
                float k = Math.Clamp(t / HeliArrive, 0f, 1f), e = 1f - MathF.Pow(1f - k, 3f);
                heliPos = heliHover + (heliAway * 8f - Vector3.UnitY * 10f) * (1f - e) + sway * e;
                yaw = heliYaw + 0.6f * (1f - e);
                bank = -0.25f * (1f - e); pitch = -0.12f * (1f - e);   // tipped into its climb, levelling as it arrives
                break;
            }
            case HeliPhase.Aiming:
            case HeliPhase.Fired:
                heliPos = heliHover + sway;
                bank = 0.03f * MathF.Sin(hoverT * 0.9f);
                break;
            case HeliPhase.Leaving:
            {
                float k = Math.Clamp(t / 2f, 0f, 1f), e = k * k * (3f - 2f * k);
                yaw = heliYaw - 1.6f * e;                          // turns its tail to the building...
                bank = 0.45f * MathF.Sin(MathF.PI * Math.Clamp(t / 3f, 0f, 1f));   // ...banking into the turn
                pitch = 0.18f * Math.Clamp(t / 1.5f, 0f, 1f);      // nose down to pick up speed
                Vector3 nose = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw));
                heliLeaveVel += (nose * 9f + heliAway * 3f + Vector3.UnitY * 2.5f) * dt;
                heliPos += heliLeaveVel * dt;
                break;
            }
            case HeliPhase.Hunting:
            case HeliPhase.Lost:
            {   // HeliHunt moved it: lean into its drift (nose down going forward, rolled into a sideways one)
                var yq = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
                Vector3 nose = Vector3.Transform(Vector3.UnitZ, yq), right = Vector3.Transform(-Vector3.UnitX, yq);
                pitch = Math.Clamp(Vector3.Dot(heliVel, nose) * 0.02f, -0.2f, 0.2f);
                bank = Math.Clamp(Vector3.Dot(heliVel, right) * 0.025f, -0.3f, 0.3f) + 0.03f * MathF.Sin(hoverT * 0.9f);
                heliPos += sway * dt;
                break;
            }
        }
        heliRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch)
                * Quaternion.CreateFromAxisAngle(Vector3.UnitZ, bank);
        float near = Vector3.Distance(heliPos, player.Position);
        float fade = heli switch
        {
            HeliPhase.Arriving => Math.Clamp(t / 1.2f, 0f, 1f),
            HeliPhase.Leaving => 1f - Math.Clamp(t / HeliLeave, 0f, 1f),
            _ => 1f,
        };
        HeliLoudness = fade * Math.Clamp(60f / MathF.Max(near, 1f), 0f, 1f);
        if (heli is HeliPhase.Hunting or HeliPhase.Lost)
            // the beam's pool, lit where it falls (re-lit each tick, living two: it never stacks up and pushes muzzle flashes out)
            LightEngine.AddFlash(beamAt + Vector3.UnitY * 0.6f, new Vector3(1f, 0.96f, 0.86f), 0.9f, 4.5f, MathF.Max(dt, 1f / 60f) * 2f);
    }

    static Matrix4x4 ModelMatrix(Quaternion q, Vector3 at)
        => Raymath.MatrixMultiply(Raymath.QuaternionToMatrix(q), Raymath.MatrixTranslate(at.X, at.Y, at.Z));

    // Body and blades only: their shadow sweeps the ground (the gunman's is lost in the body's).
    void DrawHeliShadow()
    {
        if (heli is HeliPhase.None or HeliPhase.Gone) return;
        var q = heliRot;
        ModelLibrary.DrawMatrix("heli_body", ModelMatrix(q, heliPos));
        ModelLibrary.DrawMatrix("heli_rotor", ModelMatrix(q * Quaternion.CreateFromAxisAngle(Vector3.UnitY, rotorAngle), heliPos + Vector3.Transform(HeliHub, q)), doubleSided: true);
        ModelLibrary.DrawMatrix("heli_tail_rotor", ModelMatrix(q * Quaternion.CreateFromAxisAngle(Vector3.UnitX, tailAngle), heliPos + Vector3.Transform(HeliTail, q)), doubleSided: true);
    }

    /// <summary>The searchlight: a faint additive cone from the lamp to where it falls (walls hide what's behind them, so
    /// inside the shop you see it come through the front), a hot spot on the lamp, a pool where it ends.</summary>
    void DrawBeam()
    {
        Vector3 lamp = HeliLampAt(), end = beamAt;
        Rlgl.DrawRenderBatchActive(); Rlgl.DisableDepthMask();
        BeginBlendMode(BlendMode.Additive);
        DrawCylinderEx(lamp, end, 0.25f, 1.5f, 24, new Color((byte)11, (byte)11, (byte)9, (byte)255));
        DrawCylinderEx(lamp, end, 0.12f, 0.7f, 16, new Color((byte)9, (byte)9, (byte)8, (byte)255));
        DrawSphere(lamp, 0.22f, new Color((byte)255, (byte)250, (byte)230, (byte)255));
        DrawCylinderEx(end + Vector3.UnitY * 0.03f, end + Vector3.UnitY * 0.05f, 1.6f, 1.6f, 24, new Color((byte)45, (byte)43, (byte)36, (byte)255));
        EndBlendMode();
        Rlgl.DrawRenderBatchActive(); Rlgl.EnableDepthMask();
    }

    void DrawHeli()
    {
        if (heli is HeliPhase.None or HeliPhase.Gone) return;
        var q = heliRot;
        DrawHeliShadow();
        // the rotor's blur: a faint disc where the blades sweep
        Vector3 hub = heliPos + Vector3.Transform(HeliHub, q), up = Vector3.Transform(Vector3.UnitY, q);
        Rlgl.DrawRenderBatchActive(); Rlgl.DisableDepthMask();
        DrawCylinderEx(hub - up * 0.12f, hub - up * 0.1f, 7.1f, 7.1f, 32, new Color((byte)20, (byte)20, (byte)22, (byte)40));
        Rlgl.DrawRenderBatchActive(); Rlgl.EnableDepthMask();
        if (heli is HeliPhase.Hunting or HeliPhase.Lost) DrawBeam();

        // The gunman in the door, the launcher on his shoulder: raised from the clip's carry as he takes aim.
        Vector3 facing = Vector3.Transform(-Vector3.UnitX, q); facing.Y = 0f; facing = Vector3.Normalize(facing);
        Vector3 feet = heliPos + Vector3.Transform(HeliDoor, q);
        gunman ??= FullBody.For("crew_full");
        float dt = Clock.Delta * Juice.TimeScale;
        Vector3 aim = Vector3.Normalize(Vector3.Lerp(facing - Vector3.UnitY * 0.25f, heliAim, aimUp));
        gunman?.DrawClip(feet, MathF.Atan2(facing.X, facing.Z), "rifle_idle", FullBody.CrewGait, 0f, dt,
                         new Color((byte)70, (byte)72, (byte)60, (byte)255), GameSettings.CharacterRim, aim, MathF.Max(aimUp, 0.35f));
        Vector3 bore = feet + GripOffset(facing) - Vector3.UnitY * 0.35f * (1f - aimUp);   // carried lower until he aims
        float yaw = MathF.Atan2(aim.X, aim.Z), pitch = -MathF.Asin(Math.Clamp(aim.Y, -1f, 1f));
        var lq = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw) * Quaternion.CreateFromAxisAngle(Vector3.UnitX, pitch);
        ModelLibrary.DrawMatrix("rpg", ModelMatrix(lq, bore - Vector3.Transform(Vector3.UnitY * BoreUp, lq)));
        if (launchedFrom == null)
        {   // the rocket, loaded, sticking out of the muzzle
            Vector3 m = bore + aim * MuzzleAhead;
            var warhead = new Color((byte)95, (byte)100, (byte)70, (byte)255);
            DrawCylinderEx(m - aim * 0.05f, m + aim * 0.2f, 0.035f, 0.035f, 8, warhead);
            DrawCylinderEx(m + aim * 0.2f, m + aim * 0.38f, 0.035f, 0.075f, 8, warhead);
            DrawCylinderEx(m + aim * 0.38f, m + aim * 0.55f, 0.075f, 0.012f, 8, warhead);
        }
    }
}
