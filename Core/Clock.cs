using static Raylib_cs.Raylib;

namespace RelicEngine.Core;

/// <summary>
/// The one clock everything reads: how long this frame is (Delta), how long the game has run (Now),
/// and the game's dice (Random). Nothing else should ask raylib for the time or use Random.Shared.
///
/// Normally it follows the real clock. In a fixed-time run (background runs: self-test, screenshots, scenarios,
/// fuzzing) every frame is exactly 1/60 s however long it really took. Playing back a recording, every frame is
/// as long as it was when it was recorded. Either way the dice start from a known seed, so a run plays out the
/// same way every time, on a fast machine or a slow one.
/// </summary>
public static class Clock
{
    /// <summary>A fixed-time frame: two physics steps (GameSettings.FixedTimestep is 1/120), with nothing left over.</summary>
    public const float ReplayStep = 1f / 60f;

    /// <summary>True in a fixed-time run.</summary>
    public static bool Deterministic { get; private set; }

    /// <summary>Seconds this frame lasts, before the game's slow motion (never more than 0.25: window drags, breakpoints).</summary>
    public static float Delta { get; private set; }

    /// <summary>Seconds of game time since the start (the sum of every frame's Delta).</summary>
    public static double Now { get; private set; }

    /// <summary>Frames since the game started.</summary>
    public static int Frame { get; private set; }

    /// <summary>Chance that changes what happens (enemy hits, gun spread).</summary>
    public static Random Random { get; private set; } = new(Environment.TickCount);

    /// <summary>Chance that only changes how things look (sparks, film grain, gusts). Kept apart so a graphics
    /// setting that rolls more or fewer of these never shifts what Random gives the game.</summary>
    public static Random Cosmetic { get; private set; } = new(Environment.TickCount + 1);

    /// <summary>Fixed time and seeded chance from here on. Call before the engine starts.</summary>
    public static void StartReplay(int seed = 1)
    {
        Deterministic = true;
        Reseed(seed);
    }

    /// <summary>Start the dice from this seed (recordings do this when they start and when they're played back).</summary>
    public static void Reseed(int seed)
    {
        Random = new Random(seed);
        Cosmetic = new Random(seed + 1);
    }

    /// <summary>Once a frame, by the engine, before anything updates. False when a recording being played back has ended.</summary>
    internal static bool Tick()
    {
        if (Recorder.State == Recorder.Mode.Playing)
        {
            bool atMoment = Recorder.HandOver && Recorder.HandOverAt is int at && Recorder.FrameIndex >= at;
            if (!atMoment && Recorder.ReadDelta(out float dt))
            {
                Delta = dt;
                Now += Delta;
                Frame++;
                return true;
            }
            if (!Recorder.HandOver) { Delta = 0f; return false; }
            Recorder.TakeOver();      // the moment's reached: carry on from exactly here, on fixed time
            Deterministic = true;
        }
        Delta = Deterministic ? ReplayStep : MathF.Min(GetFrameTime(), 0.25f);
        Now += Delta;
        Frame++;
        return true;
    }
}
