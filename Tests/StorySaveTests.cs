using RelicEngine.Game;
using Xunit;

namespace RelicEngine.Tests;

/// <summary>The story's save file on disk (background runs use memory, so only this proves the file works).</summary>
public class StorySaveTests
{
    [Fact]
    public void The_save_file_is_written_read_back_and_a_broken_one_is_never_overwritten()
    {
        string dir = Path.Combine(Path.GetTempPath(), "relic_save_test_" + Guid.NewGuid().ToString("N"));
        string oldPath = StoryState.SavePath;
        StoryState.UseFile = true;
        StoryState.SavePath = Path.Combine(dir, "story_save.json");
        try
        {
            StoryState.Reload();
            Assert.False(StoryState.Save.HasSave);   // no file yet: a fresh save
            StoryState.Save.Checkpoint = 702;
            StoryState.Save.Unlocked = 2;
            StoryState.Save.Done["1"] = true;
            StoryState.Save.Finished = true;
            Assert.True(StoryState.Write());
            Assert.True(File.Exists(StoryState.SavePath));
            Assert.False(File.Exists(StoryState.SavePath + ".tmp"));

            StoryState.Reload();   // quit and start again
            Assert.Equal(702, StoryState.Save.Checkpoint);
            Assert.Equal(2, StoryState.Save.Unlocked);
            Assert.True(StoryState.Save.Done.ContainsKey("1"));
            Assert.True(StoryState.Save.Finished);   // the launcher hides Continue after the story's end

            File.WriteAllText(StoryState.SavePath, "{ not a save");
            StoryState.Reload();
            Assert.Equal(0, StoryState.Save.Checkpoint);   // plays on from a fresh save...
            StoryState.Save.Checkpoint = 703;
            Assert.False(StoryState.Write());               // ...but never writes over the file it couldn't read
            Assert.Equal("{ not a save", File.ReadAllText(StoryState.SavePath));
        }
        finally
        {
            StoryState.UseFile = null;
            StoryState.SavePath = oldPath;
            StoryState.Reload();
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
