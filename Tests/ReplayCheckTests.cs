using RelicEngine.Core;
using Xunit;

namespace RelicEngine.Tests;

public class ReplayCheckTests
{
    /// <summary>A scene whose "state" is whatever the test says, so the recorder's checks can be driven exactly.</summary>
    sealed class FakeScene : Scene
    {
        public uint Player, Others;
        public override Raylib_cs.Camera3D Camera => default;
        public override void StateHash(Span<uint> parts) { parts[0] = Player; parts[1] = Others; }
        public override string[] StateHashNames => new[] { "player", "others" };
    }

    static string Record(FakeScene s, int frames)
    {
        Recorder.Stop();
        Input.Headless = true;
        Recorder.Start(new() { ["level"] = "test.json" }, 640, 360);
        for (int i = 0; i < frames; i++)
        {
            Input.BeginFrame();
            s.Player = (uint)(i * 7); s.Others = 5;
            Recorder.Checkpoint(0, s);
            s.Player = (uint)(i * 7 + 1);
            Recorder.Checkpoint(1, s);
        }
        string path = Recorder.Save("test", Path.Combine(Path.GetTempPath(), "relic_tests"), "checks.relicrec")!;
        Recorder.Stop();
        return path;
    }

    static void Play(string path, FakeScene s, int frames, int? breakAt = null)
    {
        Recorder.Play(path);
        for (int i = 0; i < frames; i++)
        {
            Assert.True(Clock.Tick());
            Input.BeginFrame();
            s.Player = (uint)(i * 7); s.Others = 5;
            Recorder.Checkpoint(0, s);
            s.Player = (uint)(i * 7 + 1);
            if (i == breakAt) s.Player = 999;   // play goes differently here, in the physics step
            Recorder.Checkpoint(1, s);
        }
    }

    [Fact]
    public void A_replay_that_plays_the_same_is_checked_exact()
    {
        var s = new FakeScene();
        string path = Record(s, 200);
        Play(path, s, 200);
        Assert.True(Recorder.Checkable);
        Assert.Null(Recorder.Divergence);
        Assert.Equal(200, Recorder.CheckedFrames);
        Recorder.Stop();
    }

    [Fact]
    public void A_replay_that_goes_differently_names_the_frame_the_step_and_the_part()
    {
        var s = new FakeScene();
        string path = Record(s, 200);
        Play(path, s, 200, breakAt: 120);
        var d = Recorder.Divergence;
        Assert.NotNull(d);
        Assert.Equal(120, d!.Value.Frame);
        Assert.Equal("physics", d.Value.Step);
        Assert.Equal(new[] { "player" }, d.Value.Differ);
        Assert.Equal(new[] { "others" }, d.Value.Same);
        Assert.Equal(120, Recorder.CheckedFrames);   // everything before it matched
        Recorder.Stop();
    }

    /// <summary>Hashes the event log the way GameScene does: the events since the recording began.</summary>
    sealed class EventScene : Scene
    {
        public override Raylib_cs.Camera3D Camera => default;
        public override void StateHash(Span<uint> parts) { parts[0] = (uint)(EventLog.Total - Recorder.EventBase); }
        public override string[] StateHashNames => new[] { "event log" };
    }

    [Fact]
    public void A_recording_started_mid_session_checks_out_in_a_fresh_replay()
    {
        // A learning bot's second episode: the log already holds the first episode's events when recording starts.
        var s = new EventScene();
        Recorder.Stop();
        Input.Headless = true;
        EventLog.Clear();
        for (int i = 0; i < 30; i++) EventLog.Add("Earlier", "episode", i.ToString());
        Recorder.Start(new() { ["level"] = "test.json" }, 640, 360);
        for (int i = 0; i < 60; i++)
        {
            Input.BeginFrame();
            if (i % 10 == 0) EventLog.Add("Player#1", "state", "Grounded -> Airborne");
            Recorder.Checkpoint(0, s); Recorder.Checkpoint(1, s);
        }
        string path = Recorder.Save("test", Path.Combine(Path.GetTempPath(), "relic_tests"), "midsession.relicrec")!;
        Recorder.Stop();

        EventLog.Clear();   // the replay runs in a fresh game: nothing logged before it
        Recorder.Play(path);
        for (int i = 0; i < 60; i++)
        {
            Assert.True(Clock.Tick());
            Input.BeginFrame();
            if (i % 10 == 0) EventLog.Add("Player#1", "state", "Grounded -> Airborne");
            Recorder.Checkpoint(0, s); Recorder.Checkpoint(1, s);
        }
        Assert.Null(Recorder.Divergence);
        Assert.Equal(60, Recorder.CheckedFrames);
        Recorder.Stop();
    }

    [Fact]
    public void Old_recordings_without_checks_still_play()
    {
        // version 1: header + frames, nothing after
        Recorder.Stop();
        Input.Headless = true;
        Recorder.Start(new() { ["level"] = "test.json" }, 640, 360);
        for (int i = 0; i < 50; i++) Input.BeginFrame();
        string path = Recorder.Save("test", Path.Combine(Path.GetTempPath(), "relic_tests"), "old.relicrec")!;
        Recorder.Stop();
        var bytes = File.ReadAllBytes(path);
        int len = BitConverter.ToInt32(bytes, 8);
        var header = System.Text.Json.JsonSerializer.Deserialize<Recorder.Header>(bytes.AsSpan(12, len))!;
        header.Version = 1; header.HashCount = 0;
        var h1 = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(header);
        using (var f = File.Create(path))
        {
            f.Write(bytes, 0, 8); f.Write(BitConverter.GetBytes(h1.Length)); f.Write(h1);
            f.Write(bytes, 12 + len, (int)header.DataBytes);   // the frames only, as a version 1 file has
        }
        var played = Recorder.Play(path);
        Assert.False(Recorder.Checkable);
        int n = 0;
        while (Clock.Tick()) { Input.BeginFrame(); n++; }
        Assert.Equal(50, n);
        Recorder.Stop();
    }
}
