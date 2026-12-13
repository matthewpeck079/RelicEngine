using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>A small ammo box lying around. Walk over it to pick it up: every gun gets a magazine of its own, up to
/// what it can carry. With every gun full it stays where it is.</summary>
public sealed class AmmoPickup : Entity
{
    static readonly Color Box = new((byte)74, (byte)82, (byte)52, (byte)255);
    static readonly Color Lid = new((byte)92, (byte)101, (byte)64, (byte)255);
    static readonly Color Stripe = new((byte)214, (byte)178, (byte)72, (byte)255);

    readonly Vector3 position;
    readonly Player player;
    readonly PlayerShooting shooting;
    float time;
    bool saidFull;   // "Ammo full" once per visit, not every frame

    public AmmoPickup(Vector3 position, Player player, PlayerShooting shooting)
    {
        this.position = position;
        this.player = player;
        this.shooting = shooting;
    }

    public override void Update(float dt)
    {
        time += dt;
        if (player.IsDead) return;
        bool near = Vector3.Distance(player.Position, position) < GameSettings.AmmoPickupRadius;
        if (near && shooting.AddAmmo(GameSettings.AmmoPickupAmount))
        {
            EventLog.Add("Ammo", "picked up", $"{shooting.CurrentWeapon.Name} {shooting.Magazine}/{shooting.Reserve}");
            Hud.Say("Picked up ammo", 1.5f);
            Destroy();
        }
        else if (near && !saidFull)
        {
            Hud.Say("Ammo full", 1.5f);   // every gun is full: the box stays for later
            saidFull = true;
        }
        else if (!near) saidFull = false;
    }

    public override void Draw3D(float alpha)
    {
        Vector3 c = position + new Vector3(0f, 0.11f, 0f);
        DrawCube(c, 0.5f, 0.22f, 0.3f, Box);
        DrawCube(c + new Vector3(0f, 0.12f, 0f), 0.52f, 0.03f, 0.32f, Lid);
        DrawCube(c + new Vector3(0f, 0.02f, 0.151f), 0.42f, 0.04f, 0.005f, Stripe);
        DrawCubeWires(c, 0.5f, 0.22f, 0.3f, new Color((byte)40, (byte)44, (byte)28, (byte)255));
        // A faint glint so it can be spotted.
        float pulse = 0.5f + 0.5f * MathF.Sin(time * 3f);
        DrawSphere(c + new Vector3(0f, 0.3f, 0f), 0.025f + 0.01f * pulse, new Color((byte)255, (byte)230, (byte)160, (byte)200));
    }
}
