using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

public class PrefsTests
{
    [Fact]
    public void Saved_options_come_back_clamped_and_unknown_names_are_skipped()
    {
        RelicEngine.Core.Input.Headless = true;   // saves go to memory, never to a file
        try
        {
            int Row(string name) => Array.FindIndex(Prefs.Rows, r => r.Name == name);   // rows get added: find by name
            Prefs.Step(Row(nameof(GameSettings.MouseSensitivity)), +1);   // look sensitivity one step up
            Prefs.Step(Row(nameof(GameSettings.Subtitles)), +1);          // subtitles off
            Prefs.Step(Row(nameof(GameSettings.SubtitleScale)), +1);      // subtitle size 1.2x
            Prefs.Step(Row(nameof(GameSettings.InvertLookY)), +1);        // invert look Y on
            string saved = Prefs.Text();
            Tunables.Reset();
            Prefs.Apply(saved);
            Assert.Equal(0.00275f, GameSettings.MouseSensitivity, 6);
            Assert.False(GameSettings.Subtitles);
            Assert.Equal(1.2f, GameSettings.SubtitleScale, 4);
            Assert.True(GameSettings.InvertLookY);
            Prefs.Apply("{\"CameraFov\":\"500\",\"JumpVelocity\":\"20\"}");
            Assert.Equal(90f, GameSettings.CameraFov);                      // kept within the row's range
            Assert.False(Tunables.Changed().ContainsKey("JumpVelocity"));   // not an option: never loaded
        }
        finally { Tunables.Reset(); }
    }
}
