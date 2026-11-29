using RelicEngine.Game;

namespace RelicEngine.Editor;

/// <summary>
/// Where the player is, how fast and in what state, every frame of play, folded into one number (FNV-1a).
/// Two runs that print the same number played out the same way; any difference anywhere changes it.
/// </summary>
public sealed class Fingerprint
{
    ulong hash = 14695981039346656037UL;
    public int Frames { get; private set; }

    void Fold(float v) => hash = (hash ^ (uint)BitConverter.SingleToInt32Bits(v)) * 1099511628211UL;

    public void Add(Player p)
    {
        Fold(p.Position.X); Fold(p.Position.Y); Fold(p.Position.Z);
        Fold(p.Velocity.X); Fold(p.Velocity.Y); Fold(p.Velocity.Z); Fold((int)p.State);
        Frames++;
    }

    public override string ToString() => hash.ToString("X16");
}
