using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace SoundLab;

/// <summary>
/// Our own VST3 host, offline only: loads a plugin's module, makes its processor and controller, sets parameters
/// (sent to the processor as sample-accurate parameter changes, the way a DAW automates), plays notes into
/// instruments and runs audio through in blocks. Never opens an audio device. The VST3 ABI is COM-like: every
/// interface is a pointer to a vtable, and we provide the host-side objects (stream, events, parameter queues,
/// messages) the same way, with [UnmanagedCallersOnly] functions.
/// </summary>
static unsafe class V3
{
    public const int Ok = 0, False = 1;
    public static readonly int NoInterface = unchecked((int)0x80004002), NotImpl = unchecked((int)0x80004001);

    public static readonly Guid FUnknown = new("00000000-0000-0000-C000-000000000046");
    public static readonly Guid PluginFactory2 = new("0007B650-F24B-4C0B-A464-EDB9F00B2ABB");
    public static readonly Guid PluginFactory3 = new("4555A2AB-C123-4E57-9B12-291036878931");
    public static readonly Guid Component = new("E831FF31-F2D5-4301-928E-BBEE25697802");
    public static readonly Guid AudioProcessor = new("42043F99-B7DA-453C-A569-E79D9AAEC33D");
    public static readonly Guid EditController = new("DCD7BBE3-7742-448D-A874-AACC979C759E");
    public static readonly Guid ConnectionPoint = new("70A4156F-6E6E-4026-9891-48BFAA60D8D1");
    public static readonly Guid HostApplication = new("58E595CC-DB2D-4969-8B6A-AF8C36A664E5");
    public static readonly Guid ComponentHandler = new("93A0BEA3-0BD0-45B7-AD7A-41CAE07D2EC0");
    public static readonly Guid BStream = new("C3BF6EA2-3099-4752-9B6B-F9901EE33E9B");
    public static readonly Guid ParameterChanges = new("A4779663-0BB6-4A56-B443-84A8466FEB9D");
    public static readonly Guid ParamValueQueue = new("01263A18-ED07-4F6F-98C9-D3564686F9BA");
    public static readonly Guid EventList = new("3A2C4214-3463-49FE-B2C4-F397B9695A44");
    public static readonly Guid Message = new("936F033B-C6C0-47DB-BB08-82F813C1E613");
    public static readonly Guid AttributeList = new("1E5F0AEB-CC7F-4533-A254-401138AD5EE4");

    static readonly Dictionary<Guid, IntPtr> pinned = new();
    /// <summary>A TUID (16 bytes, COM layout on Windows) that stays put in native memory.</summary>
    public static byte* Id(Guid g)
    {
        if (!pinned.TryGetValue(g, out var p)) { p = Marshal.AllocHGlobal(16); g.ToByteArray().CopyTo(new Span<byte>((void*)p, 16)); pinned[g] = p; }
        return (byte*)p;
    }
    public static Guid Read(byte* p) => new(new ReadOnlySpan<byte>(p, 16));

    public static void** Vt(IntPtr o) => *(void***)o;

    public static IntPtr Query(IntPtr o, Guid iid)
    {
        if (o == IntPtr.Zero) return IntPtr.Zero;
        IntPtr r = IntPtr.Zero;
        int res = ((delegate* unmanaged<IntPtr, byte*, IntPtr*, int>)Vt(o)[0])(o, Id(iid), &r);
        return res == Ok ? r : IntPtr.Zero;
    }
    public static void Release(IntPtr o) { if (o != IntPtr.Zero) ((delegate* unmanaged<IntPtr, uint>)Vt(o)[2])(o); }

    public static string Ascii(byte* p, int max) { int n = 0; while (n < max && p[n] != 0) n++; return Encoding.UTF8.GetString(p, n); }
    public static string Utf16(char* p, int max) { int n = 0; while (n < max && p[n] != 0) n++; return new string(p, 0, n); }
    public static void Put(char* dst, string s, int max) { int n = Math.Min(s.Length, max - 1); for (int i = 0; i < n; i++) dst[i] = s[i]; dst[n] = '\0'; }

    // Messages a plugin posts to itself (timers, deferred init): handled between blocks, like a host's UI thread.
    [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y, p; }
    [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG m, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG m);
    public static void Pump(int ms = 0)
    {
        var until = Environment.TickCount64 + ms;
        do { while (PeekMessageW(out var m, IntPtr.Zero, 0, 0, 1)) { TranslateMessage(ref m); DispatchMessageW(ref m); } if (ms > 0) Thread.Sleep(5); }
        while (Environment.TickCount64 < until);
    }
}

/// <summary>
/// A host-side COM object: native memory holding [vtable, handle to this]. The plugin calls into the vtable;
/// each function finds the C# object from the handle. shortcut: never freed (Release is a no-op); the lab is a
/// short-lived process, so upgrade to real ref counting only if it becomes long-running.
/// </summary>
unsafe abstract class HostObject
{
    public readonly IntPtr Ptr;
    readonly Guid iid;
    static readonly Dictionary<Type, IntPtr> tables = new();

    protected HostObject(Guid iid, Func<IntPtr[]> methods)
    {
        this.iid = iid;
        if (!tables.TryGetValue(GetType(), out var vt))
        {
            var m = methods();
            vt = Marshal.AllocHGlobal((3 + m.Length) * IntPtr.Size);
            var t = (IntPtr*)vt;
            t[0] = (IntPtr)(delegate* unmanaged<IntPtr, byte*, IntPtr*, int>)&QueryInterface;
            t[1] = (IntPtr)(delegate* unmanaged<IntPtr, uint>)&AddRef;
            t[2] = (IntPtr)(delegate* unmanaged<IntPtr, uint>)&Release;
            for (int i = 0; i < m.Length; i++) t[3 + i] = m[i];
            tables[GetType()] = vt;
        }
        Ptr = Marshal.AllocHGlobal(2 * IntPtr.Size);
        ((IntPtr*)Ptr)[0] = vt;
        ((IntPtr*)Ptr)[1] = GCHandle.ToIntPtr(GCHandle.Alloc(this));
    }

    public static T Of<T>(IntPtr self) where T : HostObject => (T)GCHandle.FromIntPtr(((IntPtr*)self)[1]).Target!;

    [UnmanagedCallersOnly] static int QueryInterface(IntPtr self, byte* id, IntPtr* obj)
    {
        var g = V3.Read(id);
        if (g == V3.FUnknown || g == Of<HostObject>(self).iid) { *obj = self; return V3.Ok; }
        *obj = IntPtr.Zero;
        return V3.NoInterface;
    }
    [UnmanagedCallersOnly] static uint AddRef(IntPtr self) => 1;
    [UnmanagedCallersOnly] static uint Release(IntPtr self) => 1;
}

/// <summary>IHostApplication: our name, and the messages and attribute lists plugins ask the host to make.</summary>
unsafe sealed class HostApp : HostObject
{
    public static readonly HostApp Instance = new();
    HostApp() : base(V3.HostApplication, () => new[]
    {
        (IntPtr)(delegate* unmanaged<IntPtr, char*, int>)&GetName,
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, byte*, IntPtr*, int>)&CreateInstance,
    }) { }
    [UnmanagedCallersOnly] static int GetName(IntPtr self, char* name) { V3.Put(name, "Relic SoundLab", 128); return V3.Ok; }
    [UnmanagedCallersOnly] static int CreateInstance(IntPtr self, byte* cid, byte* iid, IntPtr* obj)
    {
        var c = V3.Read(cid); var i = V3.Read(iid);
        if (c == V3.Message || i == V3.Message) { *obj = new HostMessage().Ptr; return V3.Ok; }
        if (c == V3.AttributeList || i == V3.AttributeList) { *obj = new Attributes().Ptr; return V3.Ok; }
        *obj = IntPtr.Zero;
        return V3.NoInterface;
    }
}

unsafe sealed class HostMessage : HostObject
{
    IntPtr id = IntPtr.Zero;
    readonly Attributes attrs = new();
    public HostMessage() : base(V3.Message, () => new[]
    {
        (IntPtr)(delegate* unmanaged<IntPtr, IntPtr>)&GetId,
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, void>)&SetId,
        (IntPtr)(delegate* unmanaged<IntPtr, IntPtr>)&GetAttributes,
    }) { }
    [UnmanagedCallersOnly] static IntPtr GetId(IntPtr self) => Of<HostMessage>(self).id;
    [UnmanagedCallersOnly] static void SetId(IntPtr self, byte* s) { Of<HostMessage>(self).id = Marshal.StringToHGlobalAnsi(s == null ? "" : V3.Ascii(s, 1024)); }
    [UnmanagedCallersOnly] static IntPtr GetAttributes(IntPtr self) => Of<HostMessage>(self).attrs.Ptr;
}

unsafe sealed class Attributes : HostObject
{
    readonly Dictionary<string, object> v = new();
    public Attributes() : base(V3.AttributeList, () => new[]
    {
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, long, int>)&SetInt,
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, long*, int>)&GetInt,
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, double, int>)&SetFloat,
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, double*, int>)&GetFloat,
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, char*, int>)&SetString,
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, char*, uint, int>)&GetString,
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, void*, uint, int>)&SetBinary,
        (IntPtr)(delegate* unmanaged<IntPtr, byte*, void**, uint*, int>)&GetBinary,
    }) { }
    static string K(byte* id) => V3.Ascii(id, 256);
    [UnmanagedCallersOnly] static int SetInt(IntPtr s, byte* id, long x) { Of<Attributes>(s).v[K(id)] = x; return V3.Ok; }
    [UnmanagedCallersOnly] static int GetInt(IntPtr s, byte* id, long* x) { if (Of<Attributes>(s).v.TryGetValue(K(id), out var o) && o is long l) { *x = l; return V3.Ok; } return V3.False; }
    [UnmanagedCallersOnly] static int SetFloat(IntPtr s, byte* id, double x) { Of<Attributes>(s).v[K(id)] = x; return V3.Ok; }
    [UnmanagedCallersOnly] static int GetFloat(IntPtr s, byte* id, double* x) { if (Of<Attributes>(s).v.TryGetValue(K(id), out var o) && o is double d) { *x = d; return V3.Ok; } return V3.False; }
    [UnmanagedCallersOnly] static int SetString(IntPtr s, byte* id, char* x) { Of<Attributes>(s).v[K(id)] = V3.Utf16(x, 1 << 20); return V3.Ok; }
    [UnmanagedCallersOnly] static int GetString(IntPtr s, byte* id, char* x, uint bytes)
    {
        if (!(Of<Attributes>(s).v.TryGetValue(K(id), out var o) && o is string str) || bytes < 2) return V3.False;
        V3.Put(x, str, (int)(bytes / 2)); return V3.Ok;
    }
    [UnmanagedCallersOnly] static int SetBinary(IntPtr s, byte* id, void* data, uint size)
    {
        var p = Marshal.AllocHGlobal((int)Math.Max(1, size)); Buffer.MemoryCopy(data, (void*)p, size, size);
        Of<Attributes>(s).v[K(id)] = (p, size); return V3.Ok;
    }
    [UnmanagedCallersOnly] static int GetBinary(IntPtr s, byte* id, void** data, uint* size)
    {
        if (!(Of<Attributes>(s).v.TryGetValue(K(id), out var o) && o is ValueTuple<IntPtr, uint> b)) return V3.False;
        *data = (void*)b.Item1; *size = b.Item2; return V3.Ok;
    }
}

/// <summary>IComponentHandler: the controller tells us about edits; offline we just say yes.</summary>
unsafe sealed class Handler : HostObject
{
    public static readonly Handler Instance = new();
    Handler() : base(V3.ComponentHandler, () => new[]
    {
        (IntPtr)(delegate* unmanaged<IntPtr, uint, int>)&Edit,
        (IntPtr)(delegate* unmanaged<IntPtr, uint, double, int>)&Perform,
        (IntPtr)(delegate* unmanaged<IntPtr, uint, int>)&Edit,
        (IntPtr)(delegate* unmanaged<IntPtr, int, int>)&Restart,
    }) { }
    [UnmanagedCallersOnly] static int Edit(IntPtr s, uint id) => V3.Ok;
    [UnmanagedCallersOnly] static int Perform(IntPtr s, uint id, double v) => V3.Ok;
    [UnmanagedCallersOnly] static int Restart(IntPtr s, int flags) => V3.Ok;
}

/// <summary>IBStream over memory: plugin states (presets) go through these.</summary>
unsafe sealed class MemStream : HostObject
{
    public readonly MemoryStream Data;
    public MemStream(byte[]? data = null) : base(V3.BStream, () => new[]
    {
        (IntPtr)(delegate* unmanaged<IntPtr, void*, int, int*, int>)&ReadFn,
        (IntPtr)(delegate* unmanaged<IntPtr, void*, int, int*, int>)&WriteFn,
        (IntPtr)(delegate* unmanaged<IntPtr, long, int, long*, int>)&SeekFn,
        (IntPtr)(delegate* unmanaged<IntPtr, long*, int>)&TellFn,
    }) { Data = new MemoryStream(); if (data != null) { Data.Write(data); Data.Position = 0; } }
    [UnmanagedCallersOnly] static int ReadFn(IntPtr s, void* buf, int n, int* read)
    { int r = Of<MemStream>(s).Data.Read(new Span<byte>(buf, n)); if (read != null) *read = r; return V3.Ok; }
    [UnmanagedCallersOnly] static int WriteFn(IntPtr s, void* buf, int n, int* written)
    { Of<MemStream>(s).Data.Write(new ReadOnlySpan<byte>(buf, n)); if (written != null) *written = n; return V3.Ok; }
    [UnmanagedCallersOnly] static int SeekFn(IntPtr s, long pos, int mode, long* result)
    { var d = Of<MemStream>(s).Data; long p = d.Seek(pos, (SeekOrigin)mode); if (result != null) *result = p; return V3.Ok; }
    [UnmanagedCallersOnly] static int TellFn(IntPtr s, long* pos) { if (pos != null) *pos = Of<MemStream>(s).Data.Position; return V3.Ok; }
}

unsafe sealed class ParamQueue : HostObject
{
    public uint Id;
    public readonly List<(int Offset, double Value)> Points = new();
    public ParamQueue() : base(V3.ParamValueQueue, () => new[]
    {
        (IntPtr)(delegate* unmanaged<IntPtr, uint>)&GetId,
        (IntPtr)(delegate* unmanaged<IntPtr, int>)&Count,
        (IntPtr)(delegate* unmanaged<IntPtr, int, int*, double*, int>)&GetPoint,
        (IntPtr)(delegate* unmanaged<IntPtr, int, double, int*, int>)&AddPoint,
    }) { }
    [UnmanagedCallersOnly] static uint GetId(IntPtr s) => Of<ParamQueue>(s).Id;
    [UnmanagedCallersOnly] static int Count(IntPtr s) => Of<ParamQueue>(s).Points.Count;
    [UnmanagedCallersOnly] static int GetPoint(IntPtr s, int i, int* off, double* v)
    {
        var q = Of<ParamQueue>(s); if (i < 0 || i >= q.Points.Count) return V3.False;
        *off = q.Points[i].Offset; *v = q.Points[i].Value; return V3.Ok;
    }
    [UnmanagedCallersOnly] static int AddPoint(IntPtr s, int off, double v, int* i)
    { var q = Of<ParamQueue>(s); q.Points.Add((off, v)); if (i != null) *i = q.Points.Count - 1; return V3.Ok; }
}

unsafe sealed class ParamChanges : HostObject
{
    readonly List<ParamQueue> all = new();   // reused block to block, so the plugin's pointers stay valid
    int used;
    public ParamChanges() : base(V3.ParameterChanges, () => new[]
    {
        (IntPtr)(delegate* unmanaged<IntPtr, int>)&Count,
        (IntPtr)(delegate* unmanaged<IntPtr, int, IntPtr>)&Get,
        (IntPtr)(delegate* unmanaged<IntPtr, uint*, int*, IntPtr>)&Add,
    }) { }
    public void Clear() { for (int i = 0; i < used; i++) all[i].Points.Clear(); used = 0; }
    public ParamQueue For(uint id)
    {
        for (int i = 0; i < used; i++) if (all[i].Id == id) return all[i];
        if (used == all.Count) all.Add(new ParamQueue());
        var q = all[used++]; q.Id = id; q.Points.Clear(); return q;
    }
    [UnmanagedCallersOnly] static int Count(IntPtr s) => Of<ParamChanges>(s).used;
    [UnmanagedCallersOnly] static IntPtr Get(IntPtr s, int i) { var c = Of<ParamChanges>(s); return i >= 0 && i < c.used ? c.all[i].Ptr : IntPtr.Zero; }
    [UnmanagedCallersOnly] static IntPtr Add(IntPtr s, uint* id, int* index)
    {
        var c = Of<ParamChanges>(s); var q = c.For(*id);
        if (index != null) *index = c.all.IndexOf(q);
        return q.Ptr;
    }
}

/// <summary>One VST3 Event (48 bytes on 64-bit Windows): note on (type 0) or note off (type 1).</summary>
[StructLayout(LayoutKind.Explicit, Size = 48)]
struct V3Event
{
    [FieldOffset(0)] public int Bus;
    [FieldOffset(4)] public int SampleOffset;
    [FieldOffset(8)] public double Ppq;
    [FieldOffset(16)] public ushort Flags;
    [FieldOffset(18)] public ushort Type;
    [FieldOffset(24)] public short Channel;
    [FieldOffset(26)] public short Pitch;
    [FieldOffset(28)] public float A;   // note on: tuning; note off: velocity
    [FieldOffset(32)] public float B;   // note on: velocity; note off: noteId (as int, see NoteOff)
    [FieldOffset(36)] public int C;     // note on: length; note off: tuning (float bits)
    [FieldOffset(40)] public int D;     // note on: noteId

    public static V3Event NoteOn(int offset, int pitch, float velocity, int id) => new() { SampleOffset = offset, Type = 0, Pitch = (short)pitch, A = 0, B = velocity, C = 0, D = id };
    public static V3Event NoteOff(int offset, int pitch, float velocity, int id) => new() { SampleOffset = offset, Type = 1, Pitch = (short)pitch, A = velocity, B = BitConverter.Int32BitsToSingle(id), C = 0 };
}

unsafe sealed class Events : HostObject
{
    public readonly List<V3Event> List = new();
    public Events() : base(V3.EventList, () => new[]
    {
        (IntPtr)(delegate* unmanaged<IntPtr, int>)&Count,
        (IntPtr)(delegate* unmanaged<IntPtr, int, V3Event*, int>)&Get,
        (IntPtr)(delegate* unmanaged<IntPtr, V3Event*, int>)&Add,
    }) { }
    [UnmanagedCallersOnly] static int Count(IntPtr s) => Of<Events>(s).List.Count;
    [UnmanagedCallersOnly] static int Get(IntPtr s, int i, V3Event* e) { var l = Of<Events>(s).List; if (i < 0 || i >= l.Count) return V3.False; *e = l[i]; return V3.Ok; }
    [UnmanagedCallersOnly] static int Add(IntPtr s, V3Event* e) { Of<Events>(s).List.Add(*e); return V3.Ok; }
}

[StructLayout(LayoutKind.Sequential)] struct ProcessSetup { public int Mode, SampleSize, MaxBlock; public double Rate; }
[StructLayout(LayoutKind.Sequential)] unsafe struct BusBuffers { public int Channels; public ulong Silence; public float** Buffers; }
[StructLayout(LayoutKind.Sequential)]
unsafe struct ProcessData
{
    public int Mode, SampleSize, Samples, Inputs, Outputs;
    public BusBuffers* In, Out;
    public IntPtr InParams, OutParams, InEvents, OutEvents;
    public ProcessContext* Context;
}
[StructLayout(LayoutKind.Sequential)]
struct ProcessContext
{
    public uint State; public double Rate; public long ProjectSamples, SystemTime, ContinuousSamples;
    public double ProjectMusic, BarPosition, CycleStart, CycleEnd, Tempo;
    public int SigNum, SigDen; public int Chord; public int SmpteSub; public uint Fps, FpsFlags; public int ToNextClock;
}

public sealed record ParamInfo(uint Id, string Title, string Units, int Steps, double Default, int Flags)
{
    public bool Hidden => (Flags & 16) != 0;
    public bool ReadOnly => (Flags & 2) != 0;
    public bool Bypass => (Flags & 0x10000) != 0;
}

public sealed record ClassInfo(string Cid, string Name, string Category, string SubCategories, string Vendor, string Version)
{
    public bool Instrument => SubCategories.Contains("Instrument", StringComparison.OrdinalIgnoreCase);
}

/// <summary>One loaded plugin, ready to process.</summary>
public sealed unsafe class Plugin : IDisposable
{
    public string File = "", Name = "", Vendor = "", SubCategories = "";
    public bool IsInstrument => SubCategories.Contains("Instrument", StringComparison.OrdinalIgnoreCase) || (inBuses == 0 && evBuses > 0);
    public readonly List<ParamInfo> Params = new();
    public readonly List<string> Notes = new();   // what happened while setting it up, for the report
    public int Latency, Tail;
    public int InChannels => inArr.Length > 0 ? Count(inArr[0]) : 0;

    IntPtr lib, factory, comp, proc, ctrl;
    bool ctrlSeparate, active;
    int inBuses, outBuses, evBuses;
    ulong[] inArr = Array.Empty<ulong>(), outArr = Array.Empty<ulong>();
    int rate, block;

    static int Count(ulong arr) => System.Numerics.BitOperations.PopCount(arr);

    // ------------------------------------------------------------ finding plugins

    public static readonly string[] Roots =
    {
        @"C:\Program Files\Common Files\VST3",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Common", "VST3"),
    };

    /// <summary>Every .vst3 (file or bundle folder) under the standard folders; bundles aren't searched inside.</summary>
    public static IEnumerable<string> All()
    {
        var stack = new Stack<string>(Roots.Where(Directory.Exists));
        while (stack.Count > 0)
        {
            string d = stack.Pop();
            IEnumerable<string> entries;
            try { entries = Directory.EnumerateFileSystemEntries(d).ToList(); } catch { continue; }
            foreach (var e in entries)
            {
                if (e.EndsWith(".vst3", StringComparison.OrdinalIgnoreCase)) yield return e;
                else if (Directory.Exists(e)) stack.Push(e);
            }
        }
    }

    /// <summary>A plugin by path, file name or part of it ("ValhallaRoom", "kHs Reverb").</summary>
    public static string Find(string name)
    {
        if (System.IO.File.Exists(name) || Directory.Exists(name)) return name;
        var all = All().ToList();
        string Base(string p) => Path.GetFileNameWithoutExtension(p);
        return all.FirstOrDefault(p => Base(p).Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? all.FirstOrDefault(p => Base(p).Replace(" ", "").Equals(name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            ?? all.Where(p => Base(p).Contains(name, StringComparison.OrdinalIgnoreCase)).OrderBy(p => Base(p).Length).FirstOrDefault()
            ?? throw new FileNotFoundException($"no VST3 plugin called '{name}' in {string.Join(" or ", Roots)}");
    }

    public static string Binary(string vst3)
    {
        if (!Directory.Exists(vst3)) return vst3;
        string dir = Path.Combine(vst3, "Contents", "x86_64-win");
        return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*.vst3").FirstOrDefault() ?? throw new FileNotFoundException($"{vst3}: no x86_64-win binary")
                                     : throw new FileNotFoundException($"{vst3}: no 64-bit Windows binary in the bundle");
    }

    // ------------------------------------------------------------ the module and its classes

    IntPtr OpenFactory(string vst3)
    {
        Licence.CheckFile(vst3);   // the only way into a plugin's code: refused unless you've listed it as licensed
        lib = NativeLibrary.Load(Binary(vst3));
        if (NativeLibrary.TryGetExport(lib, "InitDll", out var init)) ((delegate* unmanaged<byte>)init)();
        if (!NativeLibrary.TryGetExport(lib, "GetPluginFactory", out var get)) throw new InvalidOperationException($"{vst3}: not a VST3 module (no GetPluginFactory)");
        factory = ((delegate* unmanaged<IntPtr>)get)();
        if (factory == IntPtr.Zero) throw new InvalidOperationException($"{vst3}: GetPluginFactory returned nothing");
        var f3 = V3.Query(factory, V3.PluginFactory3);
        if (f3 != IntPtr.Zero) ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(f3)[9])(f3, HostApp.Instance.Ptr);
        return factory;
    }

    /// <summary>The classes a module offers, without making any of them (what a scan needs).</summary>
    public static List<ClassInfo> Classes(string vst3)
    {
        var p = new Plugin();
        p.OpenFactory(vst3);
        return p.ReadClasses(out _);
    }

    List<ClassInfo> ReadClasses(out string factoryVendor)
    {
        var info = stackalloc byte[452];
        ((delegate* unmanaged<IntPtr, byte*, int>)V3.Vt(factory)[3])(factory, info);
        factoryVendor = V3.Ascii(info, 64);
        int n = ((delegate* unmanaged<IntPtr, int>)V3.Vt(factory)[4])(factory);
        var f2 = V3.Query(factory, V3.PluginFactory2);
        var list = new List<ClassInfo>();
        var b = stackalloc byte[440];
        for (int i = 0; i < n; i++)
        {
            new Span<byte>(b, 440).Clear();
            bool two = f2 != IntPtr.Zero && ((delegate* unmanaged<IntPtr, int, byte*, int>)V3.Vt(f2)[7])(f2, i, b) == V3.Ok;
            if (!two) ((delegate* unmanaged<IntPtr, int, byte*, int>)V3.Vt(factory)[5])(factory, i, b);
            list.Add(new ClassInfo(Convert.ToHexString(new ReadOnlySpan<byte>(b, 16)), V3.Ascii(b + 52, 64), V3.Ascii(b + 20, 32),
                two ? V3.Ascii(b + 120, 128) : "", two ? V3.Ascii(b + 248, 64) : factoryVendor, two ? V3.Ascii(b + 312, 64) : ""));
        }
        return list;
    }

    // ------------------------------------------------------------ making one

    public static Plugin Load(string name, string? className, int rate, int block, bool offline = true)
    {
        var p = new Plugin { File = Find(name), rate = rate, block = block };
        p.OpenFactory(p.File);
        var classes = p.ReadClasses(out var vendor);
        var audio = classes.Where(c => c.Category == "Audio Module Class").ToList();
        var pick = className == null ? audio.FirstOrDefault()
            : audio.FirstOrDefault(c => c.Name.Equals(className, StringComparison.OrdinalIgnoreCase)) ?? audio.FirstOrDefault(c => c.Name.Contains(className, StringComparison.OrdinalIgnoreCase));
        if (pick == null) throw new InvalidOperationException($"{p.File}: no audio class{(className != null ? $" called '{className}'" : "")}; it has: {string.Join(", ", audio.Select(c => c.Name))}");
        Licence.CheckClass(p.File, pick.Name, audio.Count);   // a shell's plugins are licensed one by one
        p.Name = pick.Name; p.Vendor = pick.Vendor; p.SubCategories = pick.SubCategories; p.CidHex = pick.Cid;
        p.Create(pick, offline);
        return p;
    }

    void Create(ClassInfo c, bool offline)
    {
        var cid = Marshal.AllocHGlobal(16);
        Convert.FromHexString(c.Cid).CopyTo(new Span<byte>((void*)cid, 16));
        IntPtr obj = IntPtr.Zero;
        int r = ((delegate* unmanaged<IntPtr, byte*, byte*, IntPtr*, int>)V3.Vt(factory)[6])(factory, (byte*)cid, V3.Id(V3.Component), &obj);
        if (r != V3.Ok || obj == IntPtr.Zero) throw new InvalidOperationException($"{Name}: the plugin wouldn't make its processor (error {r:X}) - it may need a licence or authorisation");
        comp = obj;
        r = ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(comp)[3])(comp, HostApp.Instance.Ptr);
        if (r != V3.Ok) throw new InvalidOperationException($"{Name}: initialize failed (error {r:X}) - it may need a licence or authorisation");
        V3.Pump(50);

        ctrl = V3.Query(comp, V3.EditController);
        if (ctrl == IntPtr.Zero)
        {
            var ccid = stackalloc byte[16];
            if (((delegate* unmanaged<IntPtr, byte*, int>)V3.Vt(comp)[5])(comp, ccid) == V3.Ok)
            {
                IntPtr co = IntPtr.Zero;
                if (((delegate* unmanaged<IntPtr, byte*, byte*, IntPtr*, int>)V3.Vt(factory)[6])(factory, ccid, V3.Id(V3.EditController), &co) == V3.Ok && co != IntPtr.Zero)
                {
                    ctrl = co; ctrlSeparate = true;
                    if (((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(ctrl)[3])(ctrl, HostApp.Instance.Ptr) != V3.Ok) Notes.Add("controller initialize failed");
                }
            }
        }
        if (ctrl != IntPtr.Zero)
        {
            ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(ctrl)[16])(ctrl, Handler.Instance.Ptr);
            if (ctrlSeparate)
            {
                var a = V3.Query(comp, V3.ConnectionPoint); var b = V3.Query(ctrl, V3.ConnectionPoint);
                if (a != IntPtr.Zero && b != IntPtr.Zero)
                {
                    ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(a)[3])(a, b);
                    ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(b)[3])(b, a);
                }
            }
            SyncController();
            ReadParams();
        }
        else Notes.Add("no edit controller: parameters can't be named or set");

        proc = V3.Query(comp, V3.AudioProcessor);
        if (proc == IntPtr.Zero) throw new InvalidOperationException($"{Name}: no audio processor");
        if (((delegate* unmanaged<IntPtr, int, int>)V3.Vt(proc)[5])(proc, 0) != V3.Ok) throw new InvalidOperationException($"{Name}: can't process 32-bit float");

        inBuses = BusCount(0, 0); outBuses = BusCount(0, 1); evBuses = BusCount(1, 0);
        inArr = new ulong[inBuses]; outArr = new ulong[outBuses];
        for (int i = 0; i < inBuses; i++) inArr[i] = 3;   // stereo
        for (int i = 0; i < outBuses; i++) outArr[i] = 3;
        fixed (ulong* ia = inArr) fixed (ulong* oa = outArr)
            if (((delegate* unmanaged<IntPtr, ulong*, int, ulong*, int, int>)V3.Vt(proc)[3])(proc, ia, inBuses, oa, outBuses) != V3.Ok)
            {
                for (int i = 0; i < inBuses; i++) { ulong x; ((delegate* unmanaged<IntPtr, int, int, ulong*, int>)V3.Vt(proc)[4])(proc, 0, i, &x); inArr[i] = x; }
                for (int i = 0; i < outBuses; i++) { ulong x; ((delegate* unmanaged<IntPtr, int, int, ulong*, int>)V3.Vt(proc)[4])(proc, 1, i, &x); outArr[i] = x; }
                Notes.Add($"plugin kept its own channel layout: in {string.Join("/", inArr.Select(Count))}, out {string.Join("/", outArr.Select(Count))}");
            }
        if (inBuses > 0) ActivateBus(0, 0, 0);
        if (outBuses > 0) ActivateBus(0, 1, 0);
        if (evBuses > 0) ActivateBus(1, 0, 0);

        var setup = new ProcessSetup { Mode = offline ? 2 : 0, SampleSize = 0, MaxBlock = block, Rate = rate };
        int sr = ((delegate* unmanaged<IntPtr, ProcessSetup*, int>)V3.Vt(proc)[7])(proc, &setup);
        if (sr != V3.Ok) Notes.Add($"setupProcessing said {sr:X}");
        ((delegate* unmanaged<IntPtr, byte, int>)V3.Vt(comp)[11])(comp, 1);
        ((delegate* unmanaged<IntPtr, byte, int>)V3.Vt(proc)[8])(proc, 1);
        active = true;
        Latency = (int)((delegate* unmanaged<IntPtr, uint>)V3.Vt(proc)[6])(proc);
        Tail = (int)((delegate* unmanaged<IntPtr, uint>)V3.Vt(proc)[10])(proc);
        V3.Pump(30);
    }

    int BusCount(int media, int dir) => ((delegate* unmanaged<IntPtr, int, int, int>)V3.Vt(comp)[7])(comp, media, dir);
    void ActivateBus(int media, int dir, int i) => ((delegate* unmanaged<IntPtr, int, int, int, byte, int>)V3.Vt(comp)[10])(comp, media, dir, i, 1);

    /// <summary>Gives the controller the processor's state, so the two agree (what a DAW does on load).</summary>
    void SyncController()
    {
        if (ctrl == IntPtr.Zero || !ctrlSeparate) return;
        var s = new MemStream();
        if (((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(comp)[13])(comp, s.Ptr) != V3.Ok) return;
        s.Data.Position = 0;
        ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(ctrl)[5])(ctrl, s.Ptr);
    }

    void ReadParams()
    {
        Params.Clear();
        int n = ((delegate* unmanaged<IntPtr, int>)V3.Vt(ctrl)[8])(ctrl);
        var b = stackalloc byte[792];
        for (int i = 0; i < n; i++)
        {
            new Span<byte>(b, 792).Clear();
            if (((delegate* unmanaged<IntPtr, int, byte*, int>)V3.Vt(ctrl)[9])(ctrl, i, b) != V3.Ok) continue;
            Params.Add(new ParamInfo(*(uint*)b, V3.Utf16((char*)(b + 4), 128), V3.Utf16((char*)(b + 516), 128), *(int*)(b + 772), *(double*)(b + 776), *(int*)(b + 788)));
        }
    }

    // ------------------------------------------------------------ parameters

    public ParamInfo FindParam(string name)
    {
        if (uint.TryParse(name.TrimStart('#'), out uint id) && name.StartsWith('#')) return Params.FirstOrDefault(p => p.Id == id) ?? throw new KeyNotFoundException($"{Name}: no parameter id {id}");
        return Params.FirstOrDefault(p => p.Title.Equals(name, StringComparison.OrdinalIgnoreCase))
            ?? Params.FirstOrDefault(p => p.Title.Replace(" ", "").Equals(name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            ?? Params.Where(p => p.Title.Contains(name, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Title.Length).FirstOrDefault()
            ?? throw new KeyNotFoundException($"{Name}: no parameter '{name}'. Some it has: {string.Join(", ", Params.Where(p => !p.Hidden).Take(40).Select(p => p.Title))}");
    }

    public double Get(uint id) => ctrl == IntPtr.Zero ? 0 : ((delegate* unmanaged<IntPtr, uint, double>)V3.Vt(ctrl)[14])(ctrl, id);

    public string Display(uint id, double? value = null)
    {
        if (ctrl == IntPtr.Zero) return "";
        var s = stackalloc char[128]; s[0] = '\0';
        ((delegate* unmanaged<IntPtr, uint, double, char*, int>)V3.Vt(ctrl)[10])(ctrl, id, value ?? Get(id), s);
        return V3.Utf16(s, 128).Trim();
    }

    /// <summary>
    /// A value for a parameter: a number is the normalized 0..1 value; text ("2.5 s", "On", "-6 dB") is read by
    /// the plugin itself, as if typed into it; "plain:440" is in the parameter's own units.
    /// </summary>
    public double Normalized(ParamInfo p, string text, bool isNumber)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        if (isNumber) return Math.Clamp(double.Parse(text, inv), 0, 1);
        if (text.StartsWith("plain:")) return ((delegate* unmanaged<IntPtr, uint, double, double>)V3.Vt(ctrl)[13])(ctrl, p.Id, double.Parse(text[6..], inv));
        double v = 0;
        fixed (char* t = text + "\0")
            if (((delegate* unmanaged<IntPtr, uint, char*, double*, int>)V3.Vt(ctrl)[11])(ctrl, p.Id, t, &v) == V3.Ok && Close(Display(p.Id, v), text)) return Math.Clamp(v, 0, 1);
        // The plugin can't read text (many can't): find the value it would show as this, by its own display.
        if (p.Steps > 0)
            for (int s = 0; s <= p.Steps; s++)
                if (Display(p.Id, s / (double)p.Steps).Equals(text.Trim(), StringComparison.OrdinalIgnoreCase)) return s / (double)p.Steps;
        if (Lead(text) is double want && Lead(Display(p.Id, 0)) is double lo && Lead(Display(p.Id, 1)) is double hi)
        {
            bool up = hi >= lo;
            if (want >= Math.Min(lo, hi) - 1e-9 && want <= Math.Max(lo, hi) + 1e-9)
            {
                double a = 0, b = 1;
                for (int i = 0; i < 40; i++) { double m = (a + b) / 2; double shown = Lead(Display(p.Id, m)) ?? 0; if ((shown < want) == up) a = m; else b = m; }
                return (a + b) / 2;
            }
            throw new ArgumentException($"{Name}: '{p.Title}' goes from {Display(p.Id, 0)} to {Display(p.Id, 1)}; '{text}' is outside that");
        }
        if (p.Steps > 0)
            throw new ArgumentException($"{Name}: '{p.Title}' is a choice: {string.Join(", ", Enumerable.Range(0, Math.Min(p.Steps, 64) + 1).Select(s => Display(p.Id, s / (double)p.Steps)))}");
        throw new ArgumentException($"{Name}: '{p.Title}' didn't understand '{text}' (give a 0..1 number, text the plugin shows like '{Display(p.Id)}', or plain:<number>)");
    }

    static double? Lead(string s)
    {
        var m = System.Text.RegularExpressions.Regex.Match(s, @"[-+]?\d*\.?\d+(?:[eE][-+]?\d+)?");
        if (!m.Success) return null;
        double v = double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture);
        if (s.Contains('k') && System.Text.RegularExpressions.Regex.IsMatch(s, @"\d\s*k", System.Text.RegularExpressions.RegexOptions.IgnoreCase)) v *= 1000;   // "2.4 kHz"
        if (s.Contains("-inf", StringComparison.OrdinalIgnoreCase)) return double.NegativeInfinity;
        return v;
    }

    static bool Close(string shown, string asked) => Lead(shown) is double a && Lead(asked) is double b ? Math.Abs(a - b) <= Math.Max(0.02 * Math.Abs(b), 1e-6) : shown.Trim().Equals(asked.Trim(), StringComparison.OrdinalIgnoreCase);

    public void SetNow(uint id, double v) { if (ctrl != IntPtr.Zero) ((delegate* unmanaged<IntPtr, uint, double, int>)V3.Vt(ctrl)[15])(ctrl, id, v); }

    // ------------------------------------------------------------ presets (.vstpreset: 'Comp' and 'Cont' chunks)

    public void LoadPreset(string path)
    {
        var bytes = System.IO.File.ReadAllBytes(path);
        if (bytes.Length < 48 || Encoding.ASCII.GetString(bytes, 0, 4) != "VST3") throw new InvalidDataException($"{path}: not a .vstpreset");
        long list = BitConverter.ToInt64(bytes, 40);
        int n = BitConverter.ToInt32(bytes, (int)list + 4);
        byte[]? compState = null, ctrlState = null;
        for (int i = 0; i < n; i++)
        {
            int e = (int)list + 8 + i * 20;
            string id = Encoding.ASCII.GetString(bytes, e, 4);
            long off = BitConverter.ToInt64(bytes, e + 4), size = BitConverter.ToInt64(bytes, e + 12);
            var chunk = bytes.AsSpan((int)off, (int)size).ToArray();
            if (id == "Comp") compState = chunk; else if (id == "Cont") ctrlState = chunk;
        }
        if (compState != null)
        {
            ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(comp)[12])(comp, new MemStream(compState).Ptr);
            if (ctrl != IntPtr.Zero) ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(ctrl)[5])(ctrl, new MemStream(compState).Ptr);
        }
        if (ctrlState != null && ctrl != IntPtr.Zero) ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(ctrl)[6])(ctrl, new MemStream(ctrlState).Ptr);
        V3.Pump(30);
    }

    public void SavePreset(string path, string cid)
    {
        byte[] State(IntPtr o, int slot) { var s = new MemStream(); return o != IntPtr.Zero && ((delegate* unmanaged<IntPtr, IntPtr, int>)V3.Vt(o)[slot])(o, s.Ptr) == V3.Ok ? s.Data.ToArray() : Array.Empty<byte>(); }
        byte[] c = State(comp, 13), k = ctrlSeparate ? State(ctrl, 7) : Array.Empty<byte>();
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var w = new BinaryWriter(System.IO.File.Create(path));
        w.Write(Encoding.ASCII.GetBytes("VST3")); w.Write(1); w.Write(Encoding.ASCII.GetBytes(cid.PadRight(32)[..32]));
        long listAt = 48 + c.Length + k.Length;
        w.Write(listAt); w.Write(c); w.Write(k);
        w.Write(Encoding.ASCII.GetBytes("List")); w.Write(2);
        w.Write(Encoding.ASCII.GetBytes("Comp")); w.Write(48L); w.Write((long)c.Length);
        w.Write(Encoding.ASCII.GetBytes("Cont")); w.Write(48L + c.Length); w.Write((long)k.Length);
    }

    public string CidHex = "";   // the class's 16 bytes as hex (as the factory gave them)

    // ------------------------------------------------------------ processing

    /// <summary>
    /// Runs audio through it: input (null for an instrument), notes into its event input, parameter automation
    /// (normalized points per parameter id, in samples), for total samples. Latency is trimmed off the front.
    /// </summary>
    public Audio Process(Audio? input, IReadOnlyList<(int Start, int End, int Pitch, float Velocity)> notes,
                         Dictionary<uint, List<(int At, double Value)>> automation, int total)
    {
        int outCh = outBuses > 0 ? Math.Max(1, Count(outArr[0])) : 2;
        int n = total + Latency;
        var result = new Audio(rate, outCh, n);
        var inPtrs = AllocBuses(inArr, out var inBufs);
        var outPtrs = AllocBuses(outArr, out var outBufs);
        var pin = new ParamChanges(); var pout = new ParamChanges();
        var ein = new Events(); var eout = new Events();
        var ctx = (ProcessContext*)Marshal.AllocHGlobal(sizeof(ProcessContext));
        int id = 0, badBlocks = 0;
        var noteIds = notes.Select(_ => id++).ToArray();
        try
        {
            for (int pos = 0; pos < n; pos += block)
            {
                int len = Math.Min(block, n - pos);
                // input: main bus gets the sound, the rest silence
                for (int b = 0; b < inBuses; b++)
                    for (int c = 0; c < Count(inArr[b]); c++)
                    {
                        var buf = inBufs[b][c];
                        for (int i = 0; i < len; i++)
                            buf[i] = b == 0 && input != null && pos + i < input.Length ? input.Ch[Math.Min(c, input.Ch.Length - 1)][pos + i] : 0f;
                    }
                pin.Clear(); pout.Clear(); ein.List.Clear(); eout.List.Clear();
                foreach (var (pid, pts) in automation)
                {
                    ParamQueue? q = null;
                    for (int k = 0; k < pts.Count; k++)
                    {
                        // points inside this block, plus the first block always carries the starting value
                        if (pts[k].At >= pos && pts[k].At < pos + len || (pos == 0 && k == 0))
                        {
                            q ??= pin.For(pid);
                            q.Points.Add((Math.Clamp(pts[k].At - pos, 0, len - 1), pts[k].Value));
                        }
                    }
                    // a ramp between two points: a point at the block's end, so the plugin glides instead of stepping
                    int end = pos + len - 1;
                    int j = pts.FindIndex(p => p.At > end);
                    if (j > 0 && pts[j - 1].At < end)
                    {
                        var (a, b) = (pts[j - 1], pts[j]);
                        q ??= pin.For(pid);
                        q.Points.Add((len - 1, a.Value + (b.Value - a.Value) * (end - a.At) / (double)(b.At - a.At)));
                    }
                }
                for (int k = 0; k < notes.Count; k++)
                {
                    var nt = notes[k];
                    if (nt.Start >= pos && nt.Start < pos + len) ein.List.Add(V3Event.NoteOn(nt.Start - pos, nt.Pitch, nt.Velocity, noteIds[k]));
                    if (nt.End >= pos && nt.End < pos + len) ein.List.Add(V3Event.NoteOff(nt.End - pos, nt.Pitch, 0.5f, noteIds[k]));
                }
                ein.List.Sort((a, b) => a.SampleOffset.CompareTo(b.SampleOffset));
                *ctx = new ProcessContext
                {
                    State = 2 | 1 << 8 | 1 << 9 | 1 << 10 | 1 << 11 | 1 << 13 | 1 << 17, Rate = rate, ProjectSamples = pos, ContinuousSamples = pos,
                    ProjectMusic = pos / (double)rate * 2.0, BarPosition = Math.Floor(pos / (double)rate * 2.0 / 4) * 4, Tempo = 120, SigNum = 4, SigDen = 4,
                    SystemTime = pos * 1_000_000_000L / rate,
                };
                var data = new ProcessData
                {
                    Mode = 2, SampleSize = 0, Samples = len, Inputs = inBuses, Outputs = outBuses, In = inPtrs, Out = outPtrs,
                    InParams = pin.Ptr, OutParams = pout.Ptr, InEvents = evBuses > 0 ? ein.Ptr : IntPtr.Zero, OutEvents = eout.Ptr, Context = ctx,
                };
                for (int b = 0; b < outBuses; b++) outPtrs[b].Silence = 0;
                int r = ((delegate* unmanaged<IntPtr, ProcessData*, int>)V3.Vt(proc)[9])(proc, &data);
                if (r != V3.Ok) { if (badBlocks++ == 0) Notes.Add($"process said {r:X} at {pos / (double)rate:0.000}s"); }
                if (outBuses > 0)
                    for (int c = 0; c < outCh; c++)
                        new Span<float>(outBufs[0][c], len).CopyTo(result.Ch[c].AsSpan(pos, len));
                if ((pos / block) % 64 == 0) V3.Pump();
            }
        }
        finally
        {
            if (badBlocks > 1) Notes.Add($"process failed on {badBlocks} blocks in all");
            Marshal.FreeHGlobal((IntPtr)ctx);
            FreeBuses(inPtrs, inBufs); FreeBuses(outPtrs, outBufs);
        }
        if (Latency > 0) foreach (ref var c in result.Ch.AsSpan()) c = c[Latency..];
        return result;
    }

    BusBuffers* AllocBuses(ulong[] arr, out float*[][] bufs)
    {
        var p = (BusBuffers*)Marshal.AllocHGlobal(Math.Max(1, arr.Length) * sizeof(BusBuffers));
        bufs = new float*[arr.Length][];
        for (int b = 0; b < arr.Length; b++)
        {
            int ch = Count(arr[b]);
            bufs[b] = new float*[ch];
            var list = (float**)Marshal.AllocHGlobal(Math.Max(1, ch) * sizeof(IntPtr));
            for (int c = 0; c < ch; c++) { bufs[b][c] = (float*)NativeMemory.AllocZeroed((nuint)(block * sizeof(float))); list[c] = bufs[b][c]; }
            p[b] = new BusBuffers { Channels = ch, Silence = 0, Buffers = list };
        }
        return p;
    }

    static void FreeBuses(BusBuffers* p, float*[][] bufs)
    {
        for (int b = 0; b < bufs.Length; b++) { foreach (var f in bufs[b]) NativeMemory.Free(f); Marshal.FreeHGlobal((IntPtr)p[b].Buffers); }
        Marshal.FreeHGlobal((IntPtr)p);
    }

    public void Dispose()
    {
        if (active && proc != IntPtr.Zero) { ((delegate* unmanaged<IntPtr, byte, int>)V3.Vt(proc)[8])(proc, 0); ((delegate* unmanaged<IntPtr, byte, int>)V3.Vt(comp)[11])(comp, 0); }
        active = false;
        if (ctrlSeparate && ctrl != IntPtr.Zero) ((delegate* unmanaged<IntPtr, int>)V3.Vt(ctrl)[4])(ctrl);
        if (comp != IntPtr.Zero) ((delegate* unmanaged<IntPtr, int>)V3.Vt(comp)[4])(comp);
        // The module stays loaded: unloading plugin DLLs while their threads wind down crashes some of them.
    }
}
