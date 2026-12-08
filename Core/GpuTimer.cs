using System.Runtime.InteropServices;

namespace RelicEngine.Core;

/// <summary>
/// The GPU's own time for each part of a frame, for the profiler ("gpu: world", "gpu: post-process"...): OpenGL
/// timestamp queries placed between the parts with Mark, read back three frames later so the CPU never waits for the
/// GPU. The CPU times beside them say what the code costs; these say what the pictures cost, which is what decides
/// the frame rate on a weak graphics card. Only while the profiler is on.
/// shortcut: Windows only (wglGetProcAddress), as is ShadowMap; elsewhere it records nothing.
/// </summary>
public static unsafe class GpuTimer
{
    const uint GlTimestamp = 0x8E28, GlQueryResult = 0x8866, GlQueryResultAvailable = 0x8867;
    const int Frames = 4, Marks = 32;

    [DllImport("opengl32.dll", CharSet = CharSet.Ansi)] static extern IntPtr wglGetProcAddress(string name);
    static delegate* unmanaged<int, uint*, void> genQueries;
    static delegate* unmanaged<uint, uint, void> queryCounter;
    static delegate* unmanaged<uint, uint, int*, void> getQueryObjectiv;
    static delegate* unmanaged<uint, uint, ulong*, void> getQueryObjectui64v;

    static uint[]? ids;
    static readonly string[] names = new string[Frames * Marks];
    static readonly int[] counts = new int[Frames];
    static int slot;
    static bool failed;

    /// <summary>The GPU time since the last mark (this frame) goes to "gpu: name". The first mark of a frame starts it.</summary>
    public static void Mark(string name)
    {
        if (!Profiler.On || failed || !Ready() || counts[slot] >= Marks) return;
        Raylib_cs.Rlgl.DrawRenderBatchActive();   // queued shapes count toward the part that made them
        int k = slot * Marks + counts[slot]++;
        names[k] = name;
        queryCounter(ids![k], GlTimestamp);
    }

    static bool Ready()
    {
        if (ids != null) return true;
        if (!OperatingSystem.IsWindows()) { failed = true; return false; }
        genQueries = (delegate* unmanaged<int, uint*, void>)wglGetProcAddress("glGenQueries");
        queryCounter = (delegate* unmanaged<uint, uint, void>)wglGetProcAddress("glQueryCounter");
        getQueryObjectiv = (delegate* unmanaged<uint, uint, int*, void>)wglGetProcAddress("glGetQueryObjectiv");
        getQueryObjectui64v = (delegate* unmanaged<uint, uint, ulong*, void>)wglGetProcAddress("glGetQueryObjectui64v");
        if (genQueries == null || queryCounter == null || getQueryObjectiv == null || getQueryObjectui64v == null) { failed = true; return false; }
        ids = new uint[Frames * Marks];
        fixed (uint* p = ids) genQueries(ids.Length, p);
        return true;
    }

    /// <summary>By the profiler at the end of a frame: the oldest frame's times (if the GPU has finished it), then its
    /// queries are free for the next frame.</summary>
    internal static void EndFrame(Action<string, double> add)
    {
        if (ids == null) return;
        int old = (slot + 1) % Frames, n = counts[old], first = old * Marks;
        if (n > 1)
        {
            int ready = 0;
            getQueryObjectiv(ids[first + n - 1], GlQueryResultAvailable, &ready);
            if (ready != 0)
            {
                ulong was = 0, now = 0;
                getQueryObjectui64v(ids[first], GlQueryResult, &was);
                for (int k = 1; k < n; k++)
                {
                    getQueryObjectui64v(ids[first + k], GlQueryResult, &now);
                    add(names[first + k], (now - was) / 1e6);
                    was = now;
                }
            }
        }
        counts[old] = 0;
        slot = old;
    }
}
