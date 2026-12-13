using Raylib_cs;
using static Raylib_cs.Raylib;

namespace RelicEngine.Game;

/// <summary>
/// Shared on-screen story text: one subtitle line at a time (dialogue, warnings) and the
/// "Press E to ..." interaction prompt. Everything that talks or can be interacted with uses this,
/// so subtitles never overlap and all prompts look the same.
/// </summary>
public static class Hud
{
    /// <summary>Grenades carried, shown with the ammo; -1 = this game has none (nothing shown). Set by whatever throws them.</summary>
    public static int Grenades = -1;

    static string subtitle = "";
    static float subtitleTimer;
    static readonly Queue<string> nextLines = new();

    /// <summary>Show a subtitle line (replaces whatever is showing).</summary>
    public static void Say(string text, float? seconds = null)
    {
        nextLines.Clear();
        Show(text, seconds ?? Math.Max(GameSettings.SubtitleTime, LineTime(text)));   // long lines stay up long enough to read
        conversationLine = false;
        notice = seconds != null;
    }
    static bool notice;   // a short notice with its own time ("Picked up ammo"): a story line doesn't wait for it

    // A found note (level thing "note"): a page of text over the frozen game (GameScene) until Interact, Confirm or Esc.
    static string? note;
    static float noteAge;
    public static bool NoteOpen => note != null;
    public static string Note => note ?? "";
    public static void OpenNote(string text) { note = text; noteAge = 0f; NoteOpened?.Invoke(); }
    /// <summary>GameAudio's paper rustle: the open note freezes the game, so its event reading waits until it's put down.</summary>
    public static event Action? NoteOpened;
    public static void CloseNote() => note = null;

    /// <summary>The note page: serif text on a dark sheet in the middle, paragraphs at each newline, how to close it under.</summary>
    public static void DrawNote()
    {
        if (note == null) return;
        noteAge += RelicEngine.Core.Clock.Delta;
        float a = Math.Clamp(noteAge / 0.15f, 0f, 1f);
        const float size = 26f;
        int w = GetScreenWidth(), h = GetScreenHeight();
        float width = MathF.Min(w * 0.6f, HudStyle.Px(760)), lineH = HudStyle.Px(size) * 1.45f;
        var lines = new List<string>();
        foreach (string para in note.Split('\n'))
        {
            if (lines.Count > 0) lines.Add("");
            lines.AddRange(para.Trim().Length == 0 ? new List<string>() : HudStyle.Wrap(para.Trim(), width, size, serif: true));
        }
        DrawRectangle(0, 0, w, h, HudStyle.Fade(Color.Black, a * 0.6f));
        float x = (w - width) / 2f, y = (h - lines.Count * lineH) / 2f;
        var sheet = new Rectangle(x - HudStyle.Px(40), y - HudStyle.Px(36), width + HudStyle.Px(80), lines.Count * lineH + HudStyle.Px(96));
        HudStyle.Panel(sheet, a, 14f);
        HudStyle.Panel(sheet, a, 14f);   // twice: a page to read needs a darker backing than a subtitle's
        for (int i = 0; i < lines.Count; i++) HudStyle.Text(lines[i], x, y + i * lineH, size, HudStyle.Fade(HudStyle.Ink, a), serif: true);
        string close = "E  /  Esc   Close";
        HudStyle.Text(close, x + width - HudStyle.Measure(close, 20), y + lines.Count * lineH + HudStyle.Px(22), 20, HudStyle.Fade(HudStyle.Dim, a));
    }

    static float subtitleAge;

    static void Show(string text, float seconds)
    {
        StoryLog.Add($"Subtitle: \"{text}\"");
        subtitle = text;
        subtitleTimer = seconds;
        subtitleAge = 0f;
    }

    /// <summary>A conversation is playing (more than one line): the game shows cinema bars.</summary>
    public static bool InConversation => SubtitleShowing && (nextLines.Count > 0 || conversationLine);
    static bool conversationLine;

    /// <summary>
    /// A conversation: one line per row of the text, shown one after another. A line that starts with a
    /// name and a colon ("Sully: Kid, look at this.") shows who's talking. One row is just a subtitle.
    /// </summary>
    public static void SayLines(string text)
    {
        var lines = Lines(text);
        if (lines.Count == 0) return;
        if (lines.Count == 1) { Say(lines[0]); return; }
        nextLines.Clear();
        foreach (var l in lines.Skip(1)) nextLines.Enqueue(l);
        Show(lines[0], LineTime(lines[0]));
        conversationLine = true;
        notice = false;
    }

    /// <summary>
    /// A story line that waits its turn: shown once the line up now has been on long enough to read (and its
    /// conversation is over), so walking into a story zone never cuts off a line the player is still reading.
    /// </summary>
    public static void SayWhenFree(string text)
    {
        if (waitingTurn.Count == 0 && Free) SayLines(text); else waitingTurn.Enqueue(text);
    }
    static readonly Queue<string> waitingTurn = new();

    /// <summary>A line that only makes sense right now (an enemy's shout): said if nothing is waiting or still being read, else dropped.</summary>
    public static bool SayIfFree(string text)
    {
        if (waitingTurn.Count > 0 || !Free) return false;
        SayLines(text);
        return true;
    }
    static bool Free => !SubtitleShowing || notice || (nextLines.Count == 0 && subtitleAge >= LineTime(subtitle));

    /// <summary>The rows of a message (blank rows dropped).</summary>
    public static List<string> Lines(string? text) =>
        (text ?? "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    /// <summary>How long a line of a conversation stays up: long enough to read it.</summary>
    public static float LineTime(string line) => Math.Clamp(1.4f + line.Length * 0.06f, 2.2f, GameSettings.SubtitleTime + 1f);

    /// <summary>Lines of the current conversation still to come.</summary>
    public static int LinesWaiting => nextLines.Count;

    /// <summary>A line's speaker ("Sully" in "Sully: Kid, look.") and words, or no speaker.</summary>
    public static (string? Speaker, string Words) Split(string line)
    {
        int colon = line.IndexOf(':');
        if (colon > 0 && colon <= 24 && colon < line.Length - 1 && !line[..colon].Any(char.IsDigit) && line[..colon].Split(' ').Length <= 3)
            return (line[..colon].Trim(), line[(colon + 1)..].Trim());
        return (null, line);
    }

    public static void Clear()
    {
        subtitle = "";
        subtitleTimer = 0f;
        note = null;
        nextLines.Clear();
        waitingTurn.Clear();
    }

    public static void Update(float dt)
    {
        subtitleTimer -= dt;
        subtitleAge += dt;
        promptAlpha = MathF.Max(0f, promptAlpha - dt * 6f);
        if (subtitleTimer <= 0f && nextLines.Count > 0)
        {
            string line = nextLines.Dequeue();
            Show(line, LineTime(line));
        }
        else if (waitingTurn.Count > 0 && Free) SayLines(waitingTurn.Dequeue());
    }

    /// <summary>The current (or last) subtitle line.</summary>
    public static string Subtitle => subtitle;

    public static bool SubtitleShowing => subtitleTimer > 0f && subtitle.Length > 0;

    /// <summary>Seconds since the last subtitle disappeared (0 while one is showing).</summary>
    public static float SinceSubtitleEnded => MathF.Max(0f, -subtitleTimer);

    /// <summary>
    /// The subtitle: centered near the bottom on a soft dark band, who's talking in gold, the words in warm
    /// white, wrapped to two or three lines. Fades in and out instead of popping.
    /// </summary>
    public static void DrawSubtitle()
    {
        if (subtitle.Length == 0 || !GameSettings.Subtitles) return;
        float a = Math.Clamp(subtitleAge / 0.18f, 0f, 1f) * Math.Clamp(subtitleTimer / 0.3f, 0f, 1f);
        if (a <= 0.01f) return;
        var (speaker, words) = Split(subtitle);
        float size = 30f * GameSettings.SubtitleScale;
        int w = GetScreenWidth(), h = GetScreenHeight();
        string name = speaker != null ? speaker + ":  " : "";
        float nameW = name.Length > 0 ? HudStyle.Measure(name, size, bold: true) : 0f;
        var lines = HudStyle.Wrap(words, w * 0.62f - nameW, size);
        float lineH = HudStyle.Px(size) * 1.32f;
        float widest = lines.Max(l => HudStyle.Measure(l, size)) + nameW;
        float y = h * 0.84f - (lines.Count - 1) * lineH + (1f - a) * HudStyle.Px(6);
        float x = (w - widest) / 2;
        HudStyle.Panel(new Rectangle(x - HudStyle.Px(22), y - HudStyle.Px(10), widest + HudStyle.Px(44), lines.Count * lineH + HudStyle.Px(14)), a * GameSettings.SubtitleBackdrop);
        if (name.Length > 0) HudStyle.Text(name, x, y, size, HudStyle.Fade(HudStyle.Gold, a), bold: true);
        for (int i = 0; i < lines.Count; i++)
            HudStyle.Text(lines[i], x + nameW, y + i * lineH, size, HudStyle.Fade(HudStyle.Ink, a));
    }

    static float promptAlpha;

    /// <summary>"Press E to pick up": a key cap and the words, fading in under the middle of the screen. fill (0..1, a
    /// "Hold E" prompt's held share) fills a thin bar along the panel's foot.</summary>
    public static void DrawPrompt(string text, float fill = -1f)
    {
        if (RelicEngine.Core.Input.Blocked != null) return;   // a cutscene has the controls: no "Press E" over it
        promptAlpha = MathF.Min(1f, promptAlpha + RelicEngine.Core.Clock.Delta * 14f);   // (Update fades it out when it stops being drawn)
        float a = promptAlpha;
        const float size = 24f;
        // "Press E to pick up" -> [E] Pick up, "Hold F to look" -> [F] Hold to look
        string key = "E", words = text;
        int sp = text.IndexOf(' ');
        if ((text.StartsWith("Press ") || text.StartsWith("Hold ")) && text.Length > sp + 3 && text[sp + 2] == ' ')
        {
            key = text.Substring(sp + 1, 1);
            words = text[(sp + 3)..];
            if (words.StartsWith("to ")) words = words[3..];
            if (text.StartsWith("Hold ")) words = "Hold to " + words;
        }
        words = char.ToUpperInvariant(words[0]) + words[1..];
        int w = GetScreenWidth(), h = GetScreenHeight();
        float tw = HudStyle.Measure(words, size, bold: true);
        float capW = HudStyle.Px(size) * 1.45f + HudStyle.Px(6);
        float total = capW + HudStyle.Px(12) + tw;
        float x = (w - total) / 2, cy = h * 0.66f + (1f - a) * HudStyle.Px(8);
        HudStyle.Panel(new Rectangle(x - HudStyle.Px(14), cy - HudStyle.Px(26), total + HudStyle.Px(28), HudStyle.Px(52)), a * 0.7f, 26f);
        float kw = HudStyle.KeyCap(key, x, cy, size * 0.8f, a);
        HudStyle.Text(words, x + kw + HudStyle.Px(12), cy - HudStyle.Px(size) * 0.62f, size, HudStyle.Fade(HudStyle.Ink, a), bold: true);
        if (fill > 0f)
            DrawRectangleRec(new Rectangle(x - HudStyle.Px(8), cy + HudStyle.Px(20), (total + HudStyle.Px(16)) * MathF.Min(fill, 1f), HudStyle.Px(3)),
                             HudStyle.Fade(HudStyle.Ink, a * 0.9f));
    }
}
