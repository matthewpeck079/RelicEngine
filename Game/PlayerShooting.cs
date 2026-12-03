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
    public WeaponDefinition CurrentWeapon => slots[current].Definition;
    public int Magazine => slots[current].Magazine;
    public int Reserve => slots[current].Reserve;
    public bool IsReloading => reloadTimer > 0f;
    public float ReloadProgress => IsReloading ? 1f - reloadTimer / reloadLength : 0f;

    /// <summary>Current spread in degrees, for sizing the crosshair.</summary>
    public float CurrentSpreadDegrees
        => MathUtil.Lerp(CurrentWeapon.HipSpreadDegrees + bloom * 1.25f, CurrentWeapon.AimSpreadDegrees, aimBlend);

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

        cooldown = MathF.Max(0f, cooldown - dt);
        grenadeCooldown = MathF.Max(0f, grenadeCooldown - dt);
        bloom = MathF.Max(0f, bloom - BloomRecover * dt);
        HitMarkerTimer -= dt;
        gunVisibleTimer -= dt;
        player.GunOut = aimBlend >= 0.3f || gunVisibleTimer > 0f;
        player.GunLength = CurrentWeapon.Automatic ? 0.6f : 0.3f;
        player.AimDir = IsAiming ? camera.Forward : player.Facing;   // only aiming locks the camera behind; else it roams
        player.GunCycle += dt;
        player.GunEmpty = slots[current].Magazine == 0;

        if (slots.Count == 0) return;

        if (Input.IsPressed(GameActions.Weapon1)) SwitchTo(0);
        if (Input.IsPressed(GameActions.Weapon2)) SwitchTo(1);
        if (Input.IsPressed(GameActions.NextWeapon)) SwitchTo((current + 1) % slots.Count);
        if (canUse && Input.IsPressed(GameActions.Grenade)) ThrowGrenade();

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

        if (trigger && cooldown <= 0f)
        {
            if (slot.Magazine > 0)
            {
                Fire(slot);
                cooldown = 1f / slot.Definition.FireRate;
            }
            else
            {
                StartReload(); // auto-reload on empty
            }
        }
    }

    void SwitchTo(int index)
    {
        if (index == current || index < 0 || index >= slots.Count) return;
        current = index;
        reloadTimer = 0f; // switching cancels a reload
        cooldown = GameSettings.WeaponSwitchDelay;
    }

    void StartReload()
    {
        var slot = slots[current];
        if (slot.Magazine > slot.Definition.MagazineSize || slot.Reserve <= 0) return;   // full and one chambered
        reloadFromEmpty = slot.Magazine == 0;
        reloadTimer = reloadLength = reloadFromEmpty && slot.Definition.ReloadEmptyTime > 0f ? slot.Definition.ReloadEmptyTime : slot.Definition.ReloadTime;
    }

    void FinishReload()
    {
        var slot = slots[current];
        int needed = slot.Definition.MagazineSize + (reloadFromEmpty ? 0 : 1) - slot.Magazine;   // a round still chambered stays: +1
        int taken = Math.Min(needed, slot.Reserve);
        slot.Magazine += taken;
        slot.Reserve -= taken;
        reloadTimer = 0f;
    }

    /// <summary>Give ammo to every weapon (for future ammo pickups).</summary>
    public void AddAmmo(int amount)
    {
        foreach (var s in slots) s.Reserve += amount;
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

        // 1) What's under the crosshair? Start the ray level with the player so
        //    we can't hit things between the camera and the character.
        Vector3 camPos = camera.Camera.Position;
        Vector3 dir = ApplySpread(camera.Forward, CurrentSpreadDegrees * MathF.PI / 180f);
        bloom = MathF.Min(bloom + BloomPerShot, BloomMax);
        float skip = MathF.Max(0f, Vector3.Dot(player.Center - camPos, dir));
        Vector3 rayStart = camPos + dir * skip;
        Vector3 aimPoint = world.Raycast(rayStart, dir, def.Range, out float aimDist, out _)
            ? rayStart + dir * aimDist
            : rayStart + dir * def.Range;

        // 2) Fire from the barrel toward that point; walls in between block the shot.
        Vector3 muzzle = player.MuzzlePosition(player.Position);
        Vector3 toAim = aimPoint - muzzle;
        float distance = toAim.Length();
        if (distance < 0.01f) return;
        Vector3 shotDir = toAim / distance;

        Vector3 end = aimPoint;
        Collider? hit = world.ColliderAt(muzzle); // barrel poking into a wall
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
        effects.Fire(def.Fx ?? GunFx.Pistol, Vector3.Dot(end - tip, shotDir) > 0f ? tip : muzzle, aim, end, slot.TracerColor, hit, port, right);

        if (hit?.Owner is IDamageable target)
        {
            target.TakeDamage(headshot ? def.HeadDamage : def.Damage, end);
            HitMarkerTimer = GameSettings.HitMarkerTime;
        }
        else if (hit?.Owner is RigidBody body) PhysicsProps.Shot(body, shotDir, end);   // a crate jumps when you shoot it

        float recoil = def.RecoilDegrees * MathF.PI / 180f;
        if (IsAiming) recoil *= GameSettings.AimRecoilMultiplier;
        camera.AddRecoil(recoil * (0.7f + Clock.Random.NextSingle() * 0.6f));
        if (def.RecoilSideDegrees > 0f) camera.Yaw += (Clock.Random.NextSingle() * 2f - 1f) * def.RecoilSideDegrees * MathF.PI / 180f;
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
        // Show the gun while aiming or just after firing.
        if (aimBlend < 0.3f && gunVisibleTimer <= 0f) return;
        if (!player.CanUseWeapons) return;

        Vector3 feet = player.RenderPosition(alpha);
        var (back, aim) = player.DrawnGun(feet);
        if (player.GunLength > 0.45f) GunModels.DrawRifle(back, aim, player.SlideBack, player.TriggerPull, player.GunUp);
        else GunModels.DrawPistol(back, aim, player.SlideBack, player.TriggerPull, player.GunUp);
    }
}
