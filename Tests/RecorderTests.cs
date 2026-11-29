using System.Numerics;
using RelicEngine.Core;
using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

public class RecorderTests
{
    /// <summary>Whatever goes into a recording comes back out the same, frame by frame.</summary>
    [Fact]
    public void A_saved_recording_plays_back_the_same_input()
    {
        Recorder.Stop();
        Input.Headless = true;
        Input.FakeDown.Clear();
        Recorder.Start(new() { ["level"] = "test.json" }, 640, 360);
        var expected = new List<(bool Fwd, bool Jump, Vector2 Mouse)>();
        var rng = new Random(3);
        for (int i = 0; i < 300; i++)
        {
            Input.FakeDown.Clear();
            bool fwd = rng.Next(2) == 0, jump = rng.Next(5) == 0;
            if (fwd) Input.FakeDown.Add(GameActions.MoveForward);
            if (jump) Input.FakePress(GameActions.Jump);
            Input.FakeMouseDelta = new Vector2(rng.Next(-5, 6), 0);
            Input.BeginFrame();
            expected.Add((fwd, jump, Input.RawMouseDelta));
        }
        Input.FakeDown.Clear();
        Input.FakeMouseDelta = Vector2.Zero;
        string dir = Path.Combine(Path.GetTempPath(), "relic_tests");
        string path = Recorder.Save("test", dir, "roundtrip.relicrec")!;
        Recorder.Stop();

        var header = Recorder.Play(path);
        Assert.Equal(300, header.Frames);
        Assert.Equal("test.json", header.Start["level"]);
        for (int i = 0; i < 300; i++)
        {
            Assert.True(Clock.Tick());
            Input.BeginFrame();
            Assert.Equal(expected[i].Fwd, Input.IsDown(GameActions.MoveForward));
            Assert.Equal(expected[i].Jump, Input.IsPressed(GameActions.Jump));
            Assert.Equal(expected[i].Mouse, Input.RawMouseDelta);
        }
        Assert.False(Clock.Tick());   // and then it ends
        Assert.True(Recorder.Finished);
        Recorder.Stop();
    }

    /// <summary>The same seed and the same input give the same play, to the last bit: what replays depend on.</summary>
    [Fact]
    public void The_same_input_plays_out_the_same_twice()
    {
        string Run()
        {
            Clock.Reseed(7);
            var t = new TestWorld().Floor().Box(new Vector3(-2, 0, -6), new Vector3(2, 1f, -5)).Spawn(new Vector3(0, 0.05f, 0));
            var rng = new Random(11);
            for (int i = 0; i < 600; i++)
            {
                if (i % 20 == 0) t.Hold(rng.Next(2) == 0 ? GameActions.MoveForward : GameActions.MoveLeft, GameActions.Run);
                if (rng.Next(30) == 0) TestWorld.Press(GameActions.Jump);
                t.Frame();
            }
            Input.FakeDown.Clear();
            var p = t.Player;
            return $"{BitConverter.SingleToInt32Bits(p.Position.X)} {BitConverter.SingleToInt32Bits(p.Position.Y)} {BitConverter.SingleToInt32Bits(p.Position.Z)} {p.State}";
        }
        Assert.Equal(Run(), Run());
    }
}
