using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>A gun lying in the level, found rather than owned from the start: placing one makes the level start
/// without the last gun of the loadout (the pistol is always carried). Walk over it to take it, with the ammo it came
/// with, and it goes straight into the hand.</summary>
public sealed class GunPickup : Entity
{
    static readonly Color Metal = new((byte)46, (byte)46, (byte)50, (byte)255);
    static readonly Color Wood = new((byte)120, (byte)72, (byte)40, (byte)255);

    readonly Vector3 position;
    readonly Player player;
    readonly PlayerShooting shooting;
    readonly int slot;
    float time;

    public GunPickup(Vector3 position, Player player, PlayerShooting shooting)
    {
        this.position = position;
        this.player = player;
        this.shooting = shooting;
        slot = shooting.HoldBackGun();
        if (slot < 0) Destroy();   // more pickups than guns to find: the extras aren't there
    }

    public override void Update(float dt)
    {
        time += dt;
        if (shooting.Owns(slot)) { Destroy(); return; }   // found before a death: the restart gave it back (PlayerShooting.Restore)
        if (player.IsDead || Vector3.Distance(player.Position, position) >= GameSettings.AmmoPickupRadius) return;
        shooting.GiveGun(slot);
        EventLog.Add("Gun", "picked up", $"{shooting.CurrentWeapon.Name} {shooting.Magazine}/{shooting.Reserve}");
        Hud.Say($"Found a {shooting.CurrentWeapon.Name.ToLowerInvariant()}", 2f);
        Destroy();
    }

    public override void Draw3D(float alpha)
    {
        // A rifle lying on its side: stock, body, barrel and magazine.
        Vector3 c = position + new Vector3(0f, 0.05f, 0f);
        DrawCube(c + new Vector3(-0.32f, 0f, 0f), 0.3f, 0.09f, 0.05f, Wood);
        DrawCube(c, 0.36f, 0.1f, 0.06f, Metal);
        DrawCube(c + new Vector3(0.36f, 0.02f, 0f), 0.4f, 0.03f, 0.03f, Metal);
        DrawCube(c + new Vector3(0.08f, -0.03f, 0.07f), 0.07f, 0.04f, 0.14f, Metal);
        float pulse = 0.5f + 0.5f * MathF.Sin(time * 3f);
        DrawSphere(c + new Vector3(0f, 0.3f, 0f), 0.025f + 0.01f * pulse, new Color((byte)255, (byte)230, (byte)160, (byte)200));
    }
}
