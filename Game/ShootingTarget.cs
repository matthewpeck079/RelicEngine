using System.Numerics;
using Raylib_cs;
using RelicEngine.Core;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>A practice dummy. Solid, takes damage, flashes when hit, breaks at 0 health.</summary>
public sealed class ShootingTarget : Entity, IDamageable
{
    static readonly Color BodyColor = new((byte)180, (byte)60, (byte)50, (byte)255);
    static readonly Color RingColor = new((byte)240, (byte)230, (byte)210, (byte)255);
    static readonly Color PostColor = new((byte)90, (byte)70, (byte)55, (byte)255);

    readonly PhysicsWorld world;
    readonly Collider collider;
    readonly Vector3 feet;
    readonly float maxHealth;
    readonly Action onDestroyed;
    float health;
    float flash;

    public ShootingTarget(PhysicsWorld world, Vector3 feet, float health, Action onDestroyed)
    {
        this.world = world;
        this.feet = feet;
        this.onDestroyed = onDestroyed;
        maxHealth = this.health = health;

        collider = world.Add(new Collider
        {
            Bounds = Aabb.FromFeet(feet, GameSettings.TargetRadius, GameSettings.TargetHeight),
            Color = BodyColor,
            Tag = "target",
            Owner = this,
        });
    }

    public void TakeDamage(float amount, Vector3 hitPoint)
    {
        if (!IsAlive) return;
        health -= amount;
        flash = 0.08f;
        if (health <= 0f)
        {
            world.Remove(collider);
            Destroy();
            onDestroyed();
        }
    }

    public override void Update(float dt) => flash -= dt;

    public override void Draw3D(float alpha)
    {
        bool flashing = flash > 0f;
        Color body = flashing ? Color.White : BodyColor;

        // Post
        DrawCube(feet + new Vector3(0f, 0.45f, 0f), 0.12f, 0.9f, 0.12f, PostColor);
        // Torso + head
        DrawCube(feet + new Vector3(0f, 1.2f, 0f), 0.7f, 0.65f, 0.25f, body);
        DrawCubeWires(feet + new Vector3(0f, 1.2f, 0f), 0.7f, 0.65f, 0.25f, MathUtil.Shade(BodyColor, 0.6f));
        DrawSphere(feet + new Vector3(0f, 1.7f, 0f), 0.2f, flashing ? Color.White : RingColor);
        // Base
        DrawCube(feet + new Vector3(0f, 0.03f, 0f), 0.6f, 0.06f, 0.6f, PostColor);
    }

    public override void DrawUi()
    {
        if (health >= maxHealth || Scene == null) return;

        Camera3D cam = Scene.Camera;
        Vector3 top = feet + new Vector3(0f, GameSettings.TargetHeight + 0.25f, 0f);
        if (Vector3.Dot(cam.Target - cam.Position, top - cam.Position) <= 0f) return; // behind the camera

        Vector2 screen = GetWorldToScreen(top, cam);
        const int w = 50, h = 6;
        int x = (int)screen.X - w / 2;
        int y = (int)screen.Y;
        DrawRectangle(x - 1, y - 1, w + 2, h + 2, new Color((byte)0, (byte)0, (byte)0, (byte)170));
        DrawRectangle(x, y, (int)(w * Math.Clamp(health / maxHealth, 0f, 1f)), h, Color.Red);
    }
}
