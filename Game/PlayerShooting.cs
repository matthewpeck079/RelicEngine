using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Aiming, firing, reloading and weapon switching for the player.
/// Shots are hitscan: a ray from the camera finds what's under the crosshair,
/// then a second ray from the gun barrel checks nothing is in the way.
/// </summary>
public sealed class PlayerShooting : Entity
{
    sealed class WeaponSlot
    {
        public readonly WeaponDefinition Definition;
        public readonly Color TracerColor;
        public int Magazine;
        public int Reserve;
        public bool Owned = true;   // false while a GunPickup in the level still holds it (a found gun is a story beat)

        public WeaponSlot(WeaponDefinition definition)
        {
            Definition = definition;
            TracerColor = MathUtil.ParseHexColor(definition.TracerColor, Color.Yellow);
            Magazine = definition.MagazineSize + 1;   // a full magazine and one in the chamber
            Reserve = definition.StartingReserve;
        }
    }

    readonly Player player;
    readonly ThirdPersonCamera camera;
    readonly PhysicsWorld world;
    readonly ShotEffects effects;
    readonly List<WeaponSlot> slots = new();

    int current;
    float cooldown;
    float reloadTimer, reloadLength;
    bool reloadFromEmpty;
    float bloom;               // extra hip-fire spread from shots in a row (degrees)
    float grenadeCooldown;

    // Shared by every gun (the Roblox game's Weapons/Config.lua): each shot opens the hip-fire cone, which settles back.
    const float BloomPerShot = 0.55f * 1.15f, BloomMax = 3.5f, BloomRecover = 5f;

    /// <summary>Grenades left this life (a death restarts the level, and with it the count).</summary>
    public int GrenadesLeft { get; private set; } = Grenade.PerLife;
    float aimBlend;
    float gunVisibleTimer;

    public bool IsAiming { get; private set; }
    public float AimBlend => aimBlend;
    public float HitMarkerTimer { get; private set; }
    /// <summary>What the last shot that landed did, so the marker and sound can say which (a takedown, a headshot, a hit).</summary>
    public HitKind LastHit { get; private set; }
    /// <summary>Aiming, and the barrel would hit something well before what the crosshair is on (a cover lip the camera
    /// sees over). BlockedPoint is where the shot would really stop; the crosshair draws an X there.</summary>
    public bool AimBlocked { get; private set; }
    public Vector3 BlockedPoint { get; private set; }
    /// <summary>Aiming, and a shot now would land on a living enemy in range (the crosshair tints).</summary>
    public bool TargetUnderCrosshair { get; private set; }
    public WeaponDefinition CurrentWeapon => slots[current].Definition;
    public int Magazine => slots[current].Magazine;
    public int Reserve => slots[current].Reserve;
    public bool IsReloading => reloadTimer > 0f;
    public float ReloadProgress => IsReloading ? 1f - reloadTimer / reloadLength : 0f;

    float swaySteady = GameSettings.AimSwayStill;   // share of the gun's AimSwayDegrees right now: small standing still, 1 at a run
    /// <summary>Aimed-in drift (radians): the reticle wanders this far off the view's middle, right and up. Shots go there.</summary>
    public float SwayYaw { get; private set; }
    public float SwayPitch { get; private set; }
    /// <summary>How far the reticle can wander now (degrees): 0 not aiming, small held still, the gun's whole sway moving.</summary>
    public float SwayDegrees => CurrentWeapon.AimSwayDegrees * swaySteady * aimBlend;

    /// <summary>Where a shot goes before spread: the camera's forward turned by the sway (the crosshair draws there).</summary>
    public Vector3 AimForward
    {
        get
        {
            Vector3 f = camera.Forward;
            Vector3 right = Vector3.Cross(f, Vector3.UnitY);
            if (right.LengthSquared() < 1e-6f) return f;
            right = Vector3.Normalize(right);
            return Vector3.Normalize(f + right * MathF.Tan(SwayYaw) + Vector3.Cross(right, f) * MathF.Tan(SwayPitch));
        }
    }

    /// <summary>Current spread in degrees, for sizing the crosshair: hip or aimed, the bloom, and how fast he's moving.</summary>
    public float CurrentSpreadDegrees
        => MathUtil.Lerp(CurrentWeapon.HipSpreadDegrees + bloom * 1.25f, CurrentWeapon.AimSpreadDegrees, aimBlend)
           + GameSettings.MoveSpreadDegrees * Math.Clamp(new Vector2(player.Velocity.X, player.Velocity.Z).Length() / MathF.Max(0.01f, GameSettings.WalkSpeed), 0f, 1f);

    public PlayerShooting(Player player, ThirdPersonCamera camera, PhysicsWorld world, ShotEffects effects)
    {
        this.player = player;
        this.camera = camera;
        this.world = world;
        this.effects = effects;
        effects.World = world;   // brass and chips bounce on the level
        foreach (var def in Weapons.Loadout) slots.Add(new WeaponSlot(def));
    }

    public override void Update(float dt)
    {
        bool canUse = Input.CursorLocked && player.CanUseWeapons;

        IsAiming = canUse && Input.IsDown(GameActions.Aim);
        player.IsAiming = IsAiming;
        aimBlend = MathUtil.Lerp(aimBlend, IsAiming ? 1f : 0f, MathUtil.Damp(GameSettings.AimBlendSharpness, dt));
        camera.AimBlend = aimBlend;

        // Aim sway: a slow figure-of-eight on the clock (replays match), wide on the move, settling when he stands still.
        float speed = new Vector2(player.Velocity.X, player.Velocity.Z).Length();
        float steady = MathUtil.Lerp(GameSettings.AimSwayStill, 1f, Math.Clamp(speed / MathF.Max(0.01f, GameSettings.AimSwayFullSpeed), 0f, 1f));
        swaySteady = MathUtil.Lerp(swaySteady, steady, MathUtil.Damp(3f / MathF.Max(0.01f, GameSettings.AimSwaySettleTime), dt));
        float t = (float)Clock.Now, sway = SwayDegrees * MathF.PI / 180f;
        SwayYaw = sway * (0.6f * MathF.Sin(t * 1.1f) + 0.4f * MathF.Sin(t * 2.3f + 1.7f));
        SwayPitch = sway * (0.6f * MathF.Sin(t * 1.7f + 0.5f) + 0.4f * MathF.Sin(t * 0.8f + 2.9f));

        cooldown = MathF.Max(0f, cooldown - dt);
        grenadeCooldown = MathF.Max(0f, grenadeCooldown - dt);
        bloom = MathF.Max(0f, bloom - BloomRecover * dt);
        HitMarkerTimer -= dt;
        gunVisibleTimer -= dt;
        player.GunOut = aimBlend >= 0.3f || gunVisibleTimer > 0f || IsReloading && !CurrentWeapon.Automatic;   // (the rifle has no reload clip)
        player.ReloadShare = IsReloading ? ReloadProgress : -1f;   // the reload clip, timed to it (FullBody)
        player.GunLength = CurrentWeapon.Automatic ? 0.6f : 0.3f;
        player.AimDir = IsAiming ? camera.Forward : player.Facing;   // only aiming locks the camera behind; else it roams
        player.GunCycle += dt;
        player.GunEmpty = slots[current].Magazine == 0;

        if (slots.Count == 0) return;

        // What a shot would do right now, for the crosshair: blocked by cover, or on an enemy. No spread: where it points.
        AimBlocked = TargetUnderCrosshair = false;
        if (IsAiming && Trace(AimForward, CurrentWeapon.Range, out _, out Vector3 aimAt, out _, out _, out Vector3 stopAt, out Collider? under))
        {
            TargetUnderCrosshair = under?.Owner is Enemy { IsDefeated: false };
            AimBlocked = !TargetUnderCrosshair && Vector3.Distance(stopAt, aimAt) > GameSettings.AimBlockedMargin;
            BlockedPoint = stopAt;
        }

        if (Input.IsPressed(GameActions.Weapon1)) SwitchTo(0);
        if (Input.IsPressed(GameActions.Weapon2)) SwitchTo(1);
        if (Input.IsPressed(GameActions.NextWeapon))
        {
            int next = current;
            do next = (next + 1) % slots.Count; while (!slots[next].Owned);   // slot 0 is always owned
            SwitchTo(next);
        }
        if (canUse && Input.IsPressed(GameActions.Grenade)) ThrowGrenade();

        // Bail out of a reload to run, climb or shoot (Uncharted): sprinting, leaving the ground's stances, or pressing
        // Fire with rounds still in the magazine cuts it; that Fire press then shoots this same frame.
        if (IsReloading && (player.Sprinting || !player.CanUseWeapons || Input.IsPressed(GameActions.Fire) && slots[current].Magazine > 0))
            CutReload();

        if (IsReloading)
        {
            reloadTimer -= dt;
            if (reloadTimer <= 0f) FinishReload();
            return;
        }

        if (!canUse) return;

        if (Input.IsPressed(GameActions.Reload))
        {
            StartReload();
            return;
        }

        var slot = slots[current];
        bool trigger = slot.Definition.Automatic
            ? Input.IsDown(GameActions.Fire)
            : Input.IsPressed(GameActions.Fire);

        // Nothing left: the click (the same moment GameAudio plays "dryfire"). Checked before firing, so the press
        // that fires the last round doesn't also click.
        if (Input.IsPressed(GameActions.Fire) && slot.Magazine == 0 && slot.Reserve == 0)
        {
            EventLog.Add(player.Name, "dryfire", slot.Definition.Name);
            // Uncharted: a dry gun falls back to one that still has rounds (the switch delay keeps this press from firing it).
            int spare = slots.FindIndex(s => s.Owned && (s.Magazine > 0 || s.Reserve > 0));
            if (spare >= 0)
            {
                EventLog.Add(player.Name, "autoswitch", slots[spare].Definition.Name);
                SwitchTo(spare);
                return;
            }
        }

        if (trigger && cooldown <= 0f)
        {
            if (slot.Magazine > 0)
            {
                Fire(slot);
                cooldown = 1f / slot.Definition.FireRate;
            }
            else StartReload(); // auto-reload on empty
        }
    }

    void SwitchTo(int index)
    {
        if (index == current || index < 0 || index >= slots.Count || !slots[index].Owned) return;
        CutReload(); // switching cancels a reload
        current = index;
        cooldown = GameSettings.WeaponSwitchDelay;
        EventLog.Add(player.Name, "switched", slots[current].Definition.Name);
    }

    void CutReload()
    {
        if (IsReloading) EventLog.Add(player.Name, "reloadcut", slots[current].Definition.Name);
        reloadTimer = 0f;
    }

    /// <summary>A GunPickup placed in the level holds the last gun still owned (never the first): the level starts
    /// without it. Returns that gun's slot, or -1 when only the first gun is left.</summary>
    public int HoldBackGun()
    {
        int i = slots.FindLastIndex(s => s.Owned);
        if (i <= 0) return -1;
        slots[i].Owned = false;
        if (current == i) current = 0;
        return i;
    }

    public bool Owns(int index) => index >= 0 && index < slots.Count && slots[index].Owned;

    /// <summary>The guns, rounds and grenades at a checkpoint: a restart there gives them back (StoryState.KitFor),
    /// so a found rifle isn't lost to a death.</summary>
    public sealed record Kit(bool[] Owned, int[] Magazine, int[] Reserve, int Current, int Grenades);

    public Kit Snapshot() => new(slots.Select(s => s.Owned).ToArray(), slots.Select(s => s.Magazine).ToArray(),
                                 slots.Select(s => s.Reserve).ToArray(), current, GrenadesLeft);

    public void Restore(Kit kit)
    {
        if (kit.Owned.Length != slots.Count) return;   // the loadout changed since (a hot reload): start fresh
        for (int i = 0; i < slots.Count; i++) (slots[i].Owned, slots[i].Magazine, slots[i].Reserve) = (kit.Owned[i], kit.Magazine[i], kit.Reserve[i]);
        current = slots[kit.Current].Owned ? kit.Current : 0;
        GrenadesLeft = kit.Grenades;
        EventLog.Add(player.Name, "kit restored", $"{CurrentWeapon.Name} {Magazine}/{Reserve}, {slots.Count(s => s.Owned)} guns");
    }

    /// <summary>The gun a GunPickup held: owned again, with the ammo it came with, and in hand.</summary>
    public void GiveGun(int index)
    {
        slots[index].Owned = true;
        SwitchTo(index);
    }

    void StartReload()
    {
        var slot = slots[current];
        if (slot.Magazine > slot.Definition.MagazineSize || slot.Reserve <= 0) return;   // full and one chambered
        reloadFromEmpty = slot.Magazine == 0;
        reloadTimer = reloadLength = reloadFromEmpty && slot.Definition.ReloadEmptyTime > 0f ? slot.Definition.ReloadEmptyTime : slot.Definition.ReloadTime;
        EventLog.Add(player.Name, "reload", $"{slot.Definition.Name}{(reloadFromEmpty ? " from empty" : "")}, {slot.Magazine} in, {slot.Reserve} spare");
    }

    void FinishReload()
    {
        var slot = slots[current];
        int needed = slot.Definition.MagazineSize + (reloadFromEmpty ? 0 : 1) - slot.Magazine;   // a round still chambered stays: +1
        int taken = Math.Min(needed, slot.Reserve);
        slot.Magazine += taken;
        slot.Reserve -= taken;
        reloadTimer = 0f;
        EventLog.Add(player.Name, "reloaded", $"{slot.Definition.Name}, {slot.Magazine} in, {slot.Reserve} spare");
    }

    /// <summary>Every gun's magazine full and its reserve back to at least what it starts with, and the grenades
    /// (the F3 menu's weapons test, like the Roblox dev panel's ammo refill).</summary>
    public void Refill()
    {
        foreach (var s in slots)
        {
            s.Magazine = s.Definition.MagazineSize + 1;
            s.Reserve = Math.Max(s.Reserve, s.Definition.StartingReserve);
        }
        GrenadesLeft = Grenade.PerLife;
        reloadTimer = 0f;
    }

    /// <summary>An ammo pickup: every gun gets this many of its own magazines, up to its MaxReserve.
    /// False when every gun was already full (nothing taken, so the box can stay where it is).</summary>
    public bool AddAmmo(int magazines)
    {
        bool took = false;
        foreach (var s in slots.Where(s => s.Owned))   // a gun still lying in the level comes with its own ammo
        {
            int cap = s.Definition.MaxReserve > 0 ? s.Definition.MaxReserve : int.MaxValue;
            int before = s.Reserve;
            s.Reserve = Math.Max(before, (int)Math.Min(cap, (long)before + (long)magazines * s.Definition.MagazineSize));   // never takes any away
            if (s.Reserve > before) took = true;
        }
        return took;
    }

    void Fire(WeaponSlot slot)
    {
        var def = slot.Definition;
        slot.Magazine--;
        gunVisibleTimer = GameSettings.GunVisibleAfterShot;
        player.GunCycle = 0f;   // the slide / bolt slams back (Player.SlideBack)

        // Hip-firing snaps the body toward where you're shooting.
        var (camForward, _) = camera.FlatBasis();
        player.FaceDirection(camForward);

        Vector3 dir = ApplySpread(AimForward, CurrentSpreadDegrees * MathF.PI / 180f);
        bloom = MathF.Min(bloom + BloomPerShot, BloomMax);
        if (!Trace(dir, def.Range, out Vector3 rayStart, out Vector3 aimPoint, out Vector3 muzzle, out Vector3 shotDir, out Vector3 end, out Collider? hit)) return;

        bool hitTarget = hit?.Owner is IDamageable;
        bool headshot = hitTarget && def.HeadDamage > 0f && end.Y > hit!.Bounds.Max.Y - 0.25f;   // the top 25 cm of the box
        EventLog.Add(player.Name, "fired", hitTarget ? $"hit {(hit!.Owner as Entity)?.Name ?? "a target"}{(headshot ? " in the head" : "")}" : hit != null ? "hit the level" : "hit nothing");
        DebugDraw.Line(muzzle, end, hitTarget ? DebugDraw.Good : DebugDraw.Note, 0.5f);
        DebugDraw.Line(rayStart, aimPoint, DebugDraw.Info, 0.5f);   // what the crosshair was over
        // The flash and tracer come out of the drawn barrel's end (the shot itself started at the muzzle point, inside it).
        var (back, aim) = player.DrawnGun(player.Position);
        bool rifle = player.GunLength > 0.45f;
        Vector3 tip = back + aim * (rifle ? GunModels.RifleLength : GunModels.PistolLength);
        Vector3 right = Vector3.Cross(aim, Vector3.UnitY);
        right = right.LengthSquared() > 1e-6f ? Vector3.Normalize(right) : player.Right;
        Vector3 port = back + aim * (rifle ? 0.45f : 0.07f) + Vector3.Cross(right, aim) * 0.015f;   // the ejection port, on top of the receiver / slide
        effects.Fire(def.Fx ?? GunFx.Pistol, Vector3.Dot(end - tip, shotDir) > 0f ? tip : muzzle, aim, end, slot.TracerColor, hit, port, right, headshot);

        if (hit?.Owner is IDamageable target)
        {
            bool wasAlive = target is not Enemy { IsDefeated: true };
            target.TakeDamage(headshot ? def.HeadDamage : def.Damage, end);
            if (wasAlive)   // a body takes the knock but gets no marker: it would read as a hit that mattered
            {
                LastHit = target is Enemy { IsDefeated: true } ? HitKind.Kill : headshot ? HitKind.Head : HitKind.Body;
                HitMarkerTimer = LastHit == HitKind.Kill ? GameSettings.KillMarkerTime : GameSettings.HitMarkerTime;
            }
        }
        else if (hit?.Owner is RigidBody body) PhysicsProps.Shot(body, shotDir, end);   // a crate jumps when you shoot it

        float recoil = def.RecoilDegrees * MathF.PI / 180f;
        if (IsAiming) recoil *= GameSettings.AimRecoilMultiplier;
        camera.AddRecoil(recoil * (0.7f + Clock.Random.NextSingle() * 0.6f));
        Juice.Shake(def.ShakePerShot * (IsAiming ? GameSettings.AimRecoilMultiplier : 1f));   // the shot has a body, even on a miss
        if (def.RecoilSideDegrees > 0f) camera.Yaw += (Clock.Random.NextSingle() * 2f - 1f) * def.RecoilSideDegrees * MathF.PI / 180f;
    }

    /// <summary>The two rays every shot uses, also run each aimed frame for the crosshair (no dice, so replays match).
    /// 1) The camera ray finds what's under the crosshair (aimPoint), starting level with the player so nothing between
    /// the camera and him counts. 2) The barrel ray goes from the muzzle to that point; walls in between stop it (end, hit).
    /// False when the muzzle is on the aim point (nothing to fire along).</summary>
    bool Trace(Vector3 dir, float range, out Vector3 rayStart, out Vector3 aimPoint, out Vector3 muzzle, out Vector3 shotDir, out Vector3 end, out Collider? hit)
    {
        Vector3 camPos = camera.PlayPosition;
        float skip = MathF.Max(0f, Vector3.Dot(player.Center - camPos, dir));
        rayStart = camPos + dir * skip;
        aimPoint = world.Raycast(rayStart, dir, range, out float aimDist, out _)
            ? rayStart + dir * aimDist
            : rayStart + dir * range;

        muzzle = player.MuzzlePosition(player.Position);
        end = aimPoint;
        hit = null;
        Vector3 toAim = aimPoint - muzzle;
        float distance = toAim.Length();
        shotDir = dir;
        if (distance < 0.01f) return false;
        shotDir = toAim / distance;

        hit = world.ColliderAt(muzzle); // barrel poking into a wall
        if (hit != null)
        {
            end = muzzle;
        }
        else if (world.Raycast(muzzle, shotDir, distance + 0.05f, out float hitDist, out Collider? h))
        {
            end = muzzle + shotDir * hitDist;
            hit = h;
        }

        // Generous hitboxes (Inbound Shovel): a shot that just grazes an enemy still counts,
        // as long as it passes within ShotForgiveness of them before hitting anything else.
        if (hit?.Owner is not IDamageable)
        {
            float best = Vector3.Distance(muzzle, end);
            Vector3 e = new(GameSettings.ShotForgiveness);
            foreach (var c in world.Colliders)
            {
                if (c.Owner is not IDamageable) continue;
                var grown = new Aabb(c.Bounds.Min - e, c.Bounds.Max + e);
                if (grown.Raycast(muzzle, shotDir, out float t) && t < best)
                {
                    best = t;
                    hit = c;
                    end = muzzle + shotDir * t;
                }
            }
        }
        return true;
    }

    /// <summary>G: lob a grenade along the camera from just in front of the head (the Roblox game's GrenadeClient).</summary>
    void ThrowGrenade()
    {
        if (grenadeCooldown > 0f || GrenadesLeft <= 0 || Scene == null) return;
        grenadeCooldown = Grenade.Cooldown;
        GrenadesLeft--;
        Vector3 look = camera.Forward;
        Vector3 head = player.Position + new Vector3(0f, GameSettings.PlayerHeight - 0.15f, 0f);
        var grenade = Scene.Add(new Grenade(world, effects, player, head + look * 1.2f * 0.357f, Vector3.Normalize(look + new Vector3(0f, 0.28f, 0f))));
        EventLog.Add(player.Name, "threw a grenade", $"{grenade.Name}, {GrenadesLeft} left");
    }

    static Vector3 ApplySpread(Vector3 dir, float radians)
    {
        if (radians <= 0f) return dir;
        Vector3 helper = MathF.Abs(dir.Y) < 0.99f ? Vector3.UnitY : Vector3.UnitX;
        Vector3 u = Vector3.Normalize(Vector3.Cross(dir, helper));
        Vector3 v = Vector3.Cross(dir, u);
        float angle = Clock.Random.NextSingle() * MathF.Tau;
        float radius = MathF.Sqrt(Clock.Random.NextSingle()) * MathF.Tan(radians);
        return Vector3.Normalize(dir + (u * MathF.Cos(angle) + v * MathF.Sin(angle)) * radius);
    }

    public override void Draw3D(float alpha)
    {
        // Show the gun while aiming, just after firing or reloading.
        if (!player.GunOut) return;
        if (!player.CanUseWeapons) return;

        Vector3 feet = player.RenderPosition(alpha);
        var (back, aim) = player.DrawnGun(feet);
        if (player.GunLength > 0.45f) GunModels.DrawRifle(back, aim, player.SlideBack, player.TriggerPull, player.GunUp);
        else GunModels.DrawPistol(back, aim, player.SlideBack, player.TriggerPull, player.GunUp);
    }
}

/// <summary>What a shot that landed did (PlayerShooting.LastHit).</summary>
public enum HitKind { None, Body, Head, Kill }