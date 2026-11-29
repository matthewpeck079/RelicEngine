using System.Globalization;

namespace RelicEngine.Core;

/// <summary>
/// Everything that happens, in order, with the frame it happened on: entities arriving and leaving, the player's and
/// enemies' state changes, damage, deaths, respawns, and every story log line. For debugging any system the way the
/// player trace debugs movement. Scenario "events name" writes it to a file; replays and the fuzz bot put the last
/// events in their reports. Add one with EventLog.Add("Enemy#4", "state", "Alert -> Shooting").
/// </summary>
public static class EventLog
{
    public readonly record struct Event(int Frame, double Time, string Source, string Kind, string Detail);

    const int Max = 20000;
    static readonly Queue<Event> events = new();

    /// <summary>How many have been added since the start (not just kept): a scenario can take "everything since".</summary>
    public static long Total { get; private set; }

    public static void Add(string source, string kind, string detail = "")
    {
        events.Enqueue(new Event(Clock.Frame, Clock.Now, source, kind, detail));
        Total++;
        if (events.Count > Max) events.Dequeue();
    }

    /// <summary>The events added after the given Total (the oldest may have been dropped if there were very many).</summary>
    public static IEnumerable<Event> Since(long total) => events.Skip((int)Math.Max(0, events.Count - (Total - total)));

    public static IEnumerable<Event> Last(int n) => events.Skip(Math.Max(0, events.Count - n));

    public static string Line(Event e) => string.Format(CultureInfo.InvariantCulture, "{0,6} {1,8:0.000}s  {2,-18} {3,-10} {4}", e.Frame, e.Time, e.Source, e.Kind, e.Detail);

    public static string Csv(Event e) => string.Format(CultureInfo.InvariantCulture, "{0},{1:0.000},{2},{3},\"{4}\"", e.Frame, e.Time, e.Source, e.Kind, e.Detail.Replace("\"", "'"));

    /// <summary>"12 spawned, 3 state, 1 died..." for a set of events.</summary>
    public static string Counts(IEnumerable<Event> list)
        => string.Join(", ", list.GroupBy(e => e.Kind).OrderByDescending(g => g.Count()).Select(g => $"{g.Count()} {g.Key}"));

    public static void Clear() { events.Clear(); Total = 0; }
}
