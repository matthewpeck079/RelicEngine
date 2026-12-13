using System.Numerics;
using RelicEngine.Core;

namespace RelicEngine.Game;

/// <summary>
/// Vaulting and clambering on foot (the Roblox game's Vault.lua): something low ahead is gone over in one move
/// instead of stopping dead at it.
///   VAULT    thin (VaultMaxDepth or less) with room behind: a hand on the top, over, and down the far side still
///            running at the speed you came in (or over and into a fall, if there's nothing to land on in reach).
///   CLAMBER  deeper, with room to stand on it: up onto the top.
/// Only on purpose: Space pressed while moving at one up to ClamberHeight does it instead of the jump; running into
/// one without Space stops you at it (it used to go over on its own). Any solid level box counts. The body follows a
/// keyed path (the speeds and timings are Vault.lua's): the run-up runs on the ground clips, then the move plays the
/// clamber_up mocap (a run-up hop: hands on the top, knees tucked over, landing running) along the path
/// (PlayerClimbBody.cs DrawClimb). The numbers are in GameSettings ("Vaulting").
/// </summary>
public sealed partial class Player
{
    // ClimbConfig numbers that aren't settings (studs / 2.8). Its VaultBodyHalf and ClamberBodyHalf are Relic's body
    // radius R, and "the body's middle" (Roblox's root part, which the Lua's heights are for) is Center, H/2 up.
    static readonly float[] KneeProbes = { 0.25f, 0.54f };   // VaultKneeProbes 0.7, 1.5: looked along for a face ahead
    const float VaultMinHeight = 0.73f;                       // VaultMinHeight 2.05: the clamber time's low end
    const float VaultSpeedMemory = 10.7f;                     // VaultSpeedMemory 30 studs/s²: how fast the run's speed is forgotten
    const float ClamberPullBelow = 0.27f;                     // ClamberPullBelow 0.75: chest high, the hop gets the middle this far under the top
    const float ClamberHipsOver = 0.5f;                       // ClamberHipsOver 1.4: then the middle this far over it
    const float ClamberKneeIn = 0.18f, ClamberKneel = 0.62f;  // ClamberKneeIn 0.5, ClamberKneel 0.62: kneeling on the top

    float vaultTimer, vaultDuration;
    Vector3 vaultStart, vaultDir, vaultPlant, vaultExit;
    bool vaultFall;                 // over and into a fall: comes out of it in the air
    Key[] vaultX = [], vaultY = []; // along vaultDir from vaultStart, and the feet's height, against time
    float vaultRecent;              // how fast you've been going just now (fades)
    float vaultRunUp, vaultOverAt, vaultOverEnd;   // the path's times: the run-up ends (feet still down), the hands are on the top, past it
    float vaultTop, vaultEndY;                     // the top gone over, and the feet's height at the end

    /// <summary>How many vaults and clambers have been made (for scenarios and the self-test).</summary>
    public int Vaults { get; private set; }

    /// <summary>The last one was a clamber (up onto it) rather than a vault over it (for scenarios).</summary>
    public bool VaultWasClamber { get; private set; }

    record struct Plan(bool Over, float Fd, float Top, float Depth, float LandX, float? LandY, float StandX);

    /// <summary>
    /// Every on-foot movement step, before the jump: a jump pressed at something low ahead goes over or onto it
    /// instead. Nothing else starts one. True when it started (this step is over).
    /// </summary>
    bool TryVault(Vector3 wishDir, float wishAmount, float dt)
    {
        float speed = new Vector2(Velocity.X, Velocity.Z).Length();
        vaultRecent = MathF.Max(speed, vaultRecent - VaultSpeedMemory * dt);
        if (State != PlayerState.Grounded || IsAiming || IsDead || landingTimer > 0f || jumpBufferTimer <= 0f) return false;

        Vector3 dir = wishAmount > 0.2f ? wishDir : Facing;
        if (!Scan(dir, speed, GameSettings.ClamberHeight, GameSettings.VaultReach + speed * GameSettings.VaultReachPerSpeed, out var jp)) return false;
        jumpBufferTimer = 0f;   // the press became this move, not a jump
        BeginVault(jp, dir, wishAmount > 0.3f);
        return true;
    }

    /// <summary>What's ahead along flat unit `dir` within `reach` of the body's middle, up to `maxH` high: a vault or a clamber.</summary>
    bool Scan(Vector3 dir, float speed, float maxH, float reach, out Plan plan)
    {
        plan = default;
        float feet = Position.Y;
        // 1. a face in front, at knee height, fairly head-on
        float fd = float.MaxValue;
        Collider? front = null;
        Vector3 probe = default;
        foreach (float k in KneeProbes)
        {
            Vector3 o = new(Position.X, feet + k, Position.Z);
            if (world.Raycast(o, dir, reach, out float d, out Collider? c, static c => c.Solid && c.Owner == null && !c.Fallen) && d < fd)
                (fd, front, probe) = (d, c, o);
        }
        if (front == null) return false;
        Vector3 n = front.Bounds.SideFaceNormal(probe);
        if (n == Vector3.Zero || Vector3.Dot(dir, -n) < GameSettings.VaultFaceDot) return false;   // glancing along it

        // 2. its top: above a step, no higher than this move goes
        var b = front.Bounds;
        float top = b.Max.Y, h = top - feet;
        if (h <= GameSettings.StepHeight || h > maxH + 0.02f) return false;

        // 3. how deep it is along the way you're going, from the face
        Vector3 flat = new(Position.X, 0f, Position.Z), fp = flat + dir * fd;
        float depth = float.MaxValue;
        if (MathF.Abs(dir.X) > 1e-3f) depth = MathF.Min(depth, ((dir.X > 0 ? b.Max.X : b.Min.X) - fp.X) / dir.X);
        if (MathF.Abs(dir.Z) > 1e-3f) depth = MathF.Min(depth, ((dir.Z > 0 ? b.Max.Z : b.Min.Z) - fp.Z) / dir.Z);
        depth = MathF.Max(0f, depth);

        // VAULT: thin, nothing past it at the height you go over, somewhere to come down (or a drop into a fall)
        if (depth <= GameSettings.VaultMaxDepth)
        {
            float landX = fd + depth + R + GameSettings.VaultLandOut + speed * GameSettings.VaultLandOutPerSpeed;
            Vector3 lp = flat + dir * landX;
            Vector3 over = new Vector3(fp.X, top + 0.21f, fp.Z) + dir * 0.02f;
            if (!world.Raycast(over, dir, landX - fd + 0.21f, out _, out _, static c => c.Solid))
            {
                float down = top + 0.21f - (feet - GameSettings.VaultMaxDrop);
                bool hitGround = world.Raycast(new Vector3(lp.X, top + 0.21f, lp.Z), -Vector3.UnitY, down, out float gd, out _, static c => c.Solid);
                float? landY = hitGround ? top + 0.21f - gd : null;
                if ((landY == null || landY < top - 0.36f)
                    && SlabFree(fp, dir, 0.21f, depth + 0.21f, top + 0.07f, top + 1.21f)
                    && (landY == null || world.IsBoxFree(new Vector3(lp.X, landY.Value + PhysicsWorld.Skin, lp.Z), R, H)))
                {
                    plan = new Plan(true, fd, top, depth, landX, landY, 0f);
                    return true;
                }
            }
        }
        // CLAMBER: room to stand on the top
        if (depth < GameSettings.ClamberMinDepth) return false;
        float standX = fd + MathF.Min(GameSettings.ClamberStandIn, depth - 0.16f);
        Vector3 sp = flat + dir * standX;
        if (!world.IsBoxFree(new Vector3(sp.X, top + PhysicsWorld.Skin, sp.Z), R, H) || !SlabFree(fp, dir, 0.21f, standX - fd, top + 0.07f, top + 1.21f))
            return false;
        plan = new Plan(false, fd, top, depth, 0f, null, standX);
        return true;
    }

    /// <summary>Nothing solid in a strip from `back` before to `fwd` past flat point p along dir, from y0 to y1 (a body's width).</summary>
    bool SlabFree(Vector3 p, Vector3 dir, float back, float fwd, float y0, float y1)
    {
        for (float s = -back; ; s = MathF.Min(s + 0.2f, fwd))
        {
            Vector3 q = p + dir * s;
            if (!world.IsBoxFree(new Vector3(q.X, y0, q.Z), 0.29f, y1 - y0)) return false;
            if (s >= fwd) return true;
        }
    }

    void BeginVault(Plan p, Vector3 dir, bool pushing)
    {
        float F = H * 0.5f;   // the Lua's heights are the body's middle; these are the feet
        float G = GameSettings.VaultGravity, T = p.Top, fd = p.Fd, y0 = Position.Y;
        float vAlong = Math.Clamp(Vector3.Dot(Velocity, dir), 0f, GameSettings.VaultMaxSpeed);
        float vh = Math.Clamp(MathF.Max(vAlong, vaultRecent), GameSettings.VaultMinSpeed, GameSettings.VaultMaxSpeed);
        vaultFall = false;
        if (!p.Over && vAlong < GameSettings.ClamberRunSpeed && ClipBody is FullBody fb && fb.Has("ledge_climb_up"))
        {
            // No run-up: clamber_up starts and ends mid-run, so a stand clambers with the end of the pull-up instead.
            Vaults++;
            VaultWasClamber = true;
            StandClamber(fd, T, p.StandX, dir);
            return;
        }
        if (p.Over)
        {
            float x1 = MathF.Max(fd - R, 0f), x2 = fd + p.Depth + R, xL = p.LandX;
            float yc = MathF.Max(T + GameSettings.VaultClear - F, y0 + 0.09f);
            // Run on along the ground until one hop's length from it, then the hop (pressed from further out, the body
            // rose all the way from there: floating a stride up off the ground).
            float rise = MathF.Sqrt(2f * (yc - y0) / G);
            float xa = MathF.Max(x1 - vh * rise, 0f), tA = xa > 0.05f ? xa / MathF.Max((vAlong + vh) * 0.5f, 0.5f) : 0f;
            if (tA == 0f) xa = 0f;
            float t1 = tA + MathF.Max((x1 - xa) / vh, rise);
            float t2 = MathF.Max((x2 - x1) / vh, 0.06f);
            float t3, yE, vyE;
            if (p.LandY is float landY)
            {
                yE = landY + PhysicsWorld.Skin;
                t3 = MathF.Max((xL - x2) / vh, MathF.Sqrt(2f * MathF.Max(yc - yE, 0.018f) / G));
                vyE = 2f * (yE - yc) / t3;
            }
            else
            {
                // nothing to land on in reach: over and down into a fall
                t3 = MathF.Max((xL - x2) / vh, 0.08f);
                yE = yc - 0.5f * G * t3 * t3;
                vyE = -G * t3;
                vaultFall = true;
            }
            float D = t1 + t2 + t3, s1 = (x1 - xa) / (t1 - tA), s2 = (x2 - x1) / t2, s3 = (xL - x2) / t3;
            Key[] hopX = [new(tA, xa, tA > 0f ? vh : vAlong), new(t1, x1, (s1 + s2) * 0.5f), new(t1 + t2, x2, (s2 + s3) * 0.5f), new(D, xL, s3)];
            Key[] hopY = [new(tA, y0, 2f * (yc - y0) / (t1 - tA)), new(t1, yc, 0f), new(t1 + t2, yc, 0f), new(D, yE, vyE)];
            vaultX = Tame(tA > 0f ? [new(0f, 0f, vAlong), .. hopX] : hopX);
            vaultY = Tame(tA > 0f ? [new(0f, y0, 0f), .. hopY] : hopY);
            vaultDuration = D;
            (vaultRunUp, vaultOverAt, vaultOverEnd) = (tA, t1, t1 + t2);
            vaultEndY = yE;
            vaultExit = dir * (pushing ? MathF.Min(vh, vaultRecent + 0.71f) : vh * 0.4f) + (vaultFall ? Vector3.UnitY * vyE : Vector3.Zero);
        }
        else
        {
            float h = T - y0;
            float Tc = MathUtil.Lerp(GameSettings.ClamberTimeLow, GameSettings.ClamberTimeHigh,
                                     Math.Clamp((h - VaultMinHeight) / (GameSettings.ClamberHeight - VaultMinHeight), 0f, 1f));
            float x1 = MathF.Max(fd - R, 0f), tApp = MathF.Max(x1 / vh - 0.08f, 0f);
            float yA = T - ClamberPullBelow - F, yB = MathF.Max(T + ClamberHipsOver - F, y0);
            float x2 = fd + ClamberKneeIn, y2 = MathF.Max(T + F * ClamberKneel - F, yB + 0.036f);
            float x3 = p.StandX, y3 = T + PhysicsWorld.Skin;
            // (slopes in m/s: the Lua's studs/s / 2.8)
            if (yA > y0 + 0.018f)
            {
                // chest high: hands on the top, a hop that pulls the chest up to it, the hips over, knee up, stand
                float tA = tApp + 0.3f * Tc, tB = tA + 0.3f * Tc, t2 = tB + 0.2f * Tc, t3 = t2 + 0.24f * Tc;
                vaultX = Tame(new(0f, 0f, vAlong), new(tA, x1, 0.18f), new(tB, x1 + 0.054f, 0.54f), new(t2, x2, 1.07f), new(t3, x3, 0.18f));
                Key[] up = [new(tA, yA, (yB - y0) / tB), new(tB, yB, (y2 - yA) / (t2 - tA)), new(t2, y2, (y3 - yB) / (t3 - tB)), new(t3, y3, 0f)];
                vaultY = Tame(tApp > 0.05f ? [new(0f, y0, 0f), new(tApp, y0, 0f), .. up] : [new(0f, y0, 0f), .. up]);   // (feet down for the run-up)
                vaultDuration = t3;
            }
            else
            {
                // waist high or lower: a hand on it and step straight up
                float tB = tApp + 0.32f * Tc, t2 = tB + 0.3f * Tc, t3 = t2 + 0.38f * Tc;
                vaultX = Tame(new(0f, 0f, vAlong), new(tB, x1 + 0.054f, 0.71f), new(t2, x2, 1.07f), new(t3, x3, 0.18f));
                Key[] up = [new(tB, yB, (y2 - y0) / t2), new(t2, y2, (y3 - yB) / (t3 - tB)), new(t3, y3, 0f)];
                vaultY = Tame(tApp > 0.05f ? [new(0f, y0, 0f), new(tApp, y0, 1.5f * (yB - y0) / (tB - tApp)), .. up] : [new(0f, y0, 1.5f * (yB - y0) / tB), .. up]);
                vaultDuration = t3;
            }
            vaultExit = dir * (pushing ? MathF.Min(vh, 2.14f) : 0f);   // (6 studs/s)
            (vaultRunUp, vaultOverAt, vaultOverEnd) = (tApp > 0.05f ? tApp : 0f, 0f, 0f);
            vaultEndY = y3;
        }

        Vector3 fpFlat = new Vector3(Position.X, 0f, Position.Z) + dir * fd;
        vaultPlant = new Vector3(fpFlat.X, T, fpFlat.Z) + dir * (p.Over ? MathF.Min(0.16f, p.Depth * 0.4f) : 0.2f);
        vaultStart = Position;
        vaultTop = T;
        vaultDir = dir;
        vaultTimer = 0f;
        VaultWasClamber = !p.Over;
        Velocity = Vector3.Zero;
        facingYaw = MathF.Atan2(dir.X, dir.Z);
        Vaults++;
        State = PlayerState.Vaulting;
    }

    void UpdateVault(float dt)
    {
        vaultTimer = MathF.Min(vaultTimer + dt, vaultDuration);
        var (x, vx) = Sample(vaultX, vaultTimer);
        var (y, vy) = Sample(vaultY, vaultTimer);
        Position = new Vector3(vaultStart.X + vaultDir.X * x, y, vaultStart.Z + vaultDir.Z * x);
        Velocity = vaultDir * vx + Vector3.UnitY * vy;   // for the body's pose and the camera
        if (vaultTimer < vaultDuration) return;

        Velocity = vaultExit;
        if (vaultFall) { State = PlayerState.Airborne; return; }
        Velocity.Y = GameSettings.GroundStickVelocity;
        State = PlayerState.Grounded;
        coyoteTimer = GameSettings.CoyoteTime;
    }

    /// <summary>Still running up to it (the feet on the ground; drawn on the ground clips).</summary>
    public bool VaultRunningUp => State == PlayerState.Vaulting && vaultTimer < vaultRunUp;

    // clamber_up (a run up onto a 0.99 m block, Art/build_roblox_body.py): its left hand comes down on the top at
    // frame 4 and its hips are past that hand by frame 9 (24 fps). The right foot steps onto the top in between.
    const float ClamberPlant = 4f / 24f, ClamberPast = 9f / 24f;

    static float Span(float t, float a, float b) => Math.Clamp((t - a) / MathF.Max(b - a, 1e-3f), 0f, 1f);

    /// <summary>
    /// clamber_up as this move plays it: its time, and its root (where to draw it). It plays as made over the top: its
    /// own rise, its block's top on the top gone over (so the planted hand and the stepping foot are on it, not in the
    /// air or in the wall), eased up off the ground at the hop. Across, the hips stay on the path.
    ///   CLAMBER  played through from the run-up's end.
    ///   VAULT    the hop up to the hand coming down; then while the hand is on the top the clip goes as far as the
    ///            body does (the path is 3x the clip's pace, so a clock would slide the hand along the top); then the
    ///            rest (the knee through, the stride off) on the way down, its root eased down to the far side's ground,
    ///            so he lands mid-stride.
    /// </summary>
    (float T, Vector3 Root) VaultClipPose(FullBody full, Vector3 feet)
    {
        const string clip = "clamber_up";
        float len = full.ClipLength(clip), top = full.Mark(clip, "block_top");
        if (float.IsNaN(top)) top = 0.99f;
        float t;
        if (VaultWasClamber) t = Span(vaultTimer, vaultRunUp, vaultDuration) * len;
        else if (vaultTimer < vaultOverAt) t = MathUtil.Lerp(1f / 24f, ClamberPlant, Span(vaultTimer, vaultRunUp, vaultOverAt));
        else
        {
            // on the hand: the clip's hips as far on from the plant as the body is (clamped at ClamberPast)
            float h0 = full.HipsAt(clip, ClamberPlant).Z, h1 = full.HipsAt(clip, ClamberPast).Z;
            float x1 = Sample(vaultX, vaultOverAt).P, gone = Sample(vaultX, vaultTimer).P - x1;
            if (gone < h1 - h0) t = HipsTime(full, clip, h0 + gone);
            else
            {
                // when the body got there (the path only goes on), then the rest by the clock
                float lo = vaultOverAt, hi = vaultDuration;
                for (int i = 0; i < 20; i++) { float m = (lo + hi) * 0.5f; if (Sample(vaultX, m).P - x1 < h1 - h0) lo = m; else hi = m; }
                t = MathUtil.Lerp(ClamberPast, len, Span(vaultTimer, hi, vaultDuration));
            }
        }
        float y = MathUtil.Lerp(vaultStart.Y, vaultTop - top, MathUtil.SmoothStep(Math.Clamp(t / ClamberPlant, 0f, 1f)));
        if (!VaultWasClamber)
            y = MathUtil.Lerp(y, vaultEndY - top, MathUtil.SmoothStep(Span(t, ClamberPast, len)));
        Vector3 move = full.HipsAt(clip, t) - full.HipsAt(clip, 0f);
        Vector3 across = Vector3.Transform(new Vector3(move.X, 0f, move.Z), Quaternion.CreateFromAxisAngle(Vector3.UnitY, facingYaw));
        return (t, new Vector3(feet.X - across.X, y, feet.Z - across.Z));
    }

    /// <summary>The clip's time (from ClamberPlant to ClamberPast) when its hips are fwd forward (they only go on there).</summary>
    static float HipsTime(FullBody full, string clip, float fwd)
    {
        float lo = ClamberPlant, hi = ClamberPast;
        for (int i = 0; i < 16; i++) { float m = (lo + hi) * 0.5f; if (full.HipsAt(clip, m).Z < fwd) lo = m; else hi = m; }
        return (lo + hi) * 0.5f;
    }

    // ---- a keyed path (Vault.lua's sample / tame): piecewise cubic Hermite through (time, value, slope per second)

    struct Key(float t, float p, float m)
    {
        public float T = t, P = p, M = m;
    }

    static (float P, float D) Sample(Key[] k, float t)
    {
        int n = k.Length;
        if (t <= k[0].T) return (k[0].P, k[0].M);
        if (t >= k[n - 1].T) return (k[n - 1].P, k[n - 1].M);
        int i = 0;
        while (i < n - 2 && k[i + 1].T < t) i++;
        Key a = k[i], b = k[i + 1];
        float h = b.T - a.T, s = (t - a.T) / h, s2 = s * s, s3 = s2 * s;
        float p = (2 * s3 - 3 * s2 + 1) * a.P + (s3 - 2 * s2 + s) * h * a.M + (3 * s2 - 2 * s3) * b.P + (s3 - s2) * h * b.M;
        float d = ((6 * s2 - 6 * s) * a.P + (3 * s2 - 4 * s + 1) * h * a.M + (6 * s - 6 * s2) * b.P + (3 * s2 - 2 * s) * h * b.M) / h;
        return (p, d);
    }

    /// <summary>No overshoot between keys: a slope never points against its segment, or runs past 3x its average.</summary>
    static Key[] Tame(params Key[] k)
    {
        for (int i = 0; i < k.Length - 1; i++)
        {
            float avg = (k[i + 1].P - k[i].P) / (k[i + 1].T - k[i].T);
            for (int j = i; j <= i + 1; j++)
            {
                if (MathF.Abs(avg) < 1e-5f || k[j].M * avg < 0f) k[j].M = 0f;
                else if (MathF.Abs(k[j].M) > 3f * MathF.Abs(avg)) k[j].M = 3f * avg;
            }
        }
        return k;
    }
}
