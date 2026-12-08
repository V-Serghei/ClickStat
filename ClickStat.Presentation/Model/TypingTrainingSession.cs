namespace ClickStat.Presentation.Model;

public enum TypingTrainingInputResult
{
    Correct,
    Incorrect,
    Ignored
}

/// <summary>Text around the cursor, split into pages of a fixed length.</summary>
public sealed record TypingTrainingPreview(
    string TypedPrefix,
    string CurrentCharacter,
    string CurrentSpace,
    string UpcomingText);

/// <summary>
/// Progress, errors, timing and speed of one typing exercise.
/// Holds no WPF, timer or database state, so it can be tested directly.
/// </summary>
public sealed class TypingTrainingSession
{
    private readonly TimeProvider _time;
    private DateTimeOffset _runningSince;
    private TimeSpan _elapsedBeforePause;
    private string _sourceText = "";

    public TypingTrainingSession(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Exercise text with line breaks normalized to '\n'.</summary>
    public string SourceText
    {
        get => _sourceText;
        set => _sourceText = (value ?? "").Replace("\r\n", "\n").Replace('\r', '\n');
    }

    public int Position { get; private set; }
    public int CorrectChars { get; private set; }
    public int Errors { get; private set; }
    public bool IsRunning { get; private set; }
    public bool IsPaused { get; private set; }

    public int TotalCharacters => SourceText.Length;
    public int RemainingCharacters => Math.Max(0, TotalCharacters - Position);
    public bool IsComplete => TotalCharacters > 0 && Position >= TotalCharacters;

    public double ProgressPercent =>
        TotalCharacters == 0 ? 0 : Math.Round(Position * 100.0 / TotalCharacters, 1);

    public double Accuracy =>
        CorrectChars + Errors == 0 ? 100 : Math.Round(CorrectChars * 100.0 / (CorrectChars + Errors), 1);

    public string DetectedLanguage => DetectLanguage(SourceText);

    /// <summary>Starts a new attempt from the beginning of the text.</summary>
    public void Start()
    {
        ResetProgress();
        _elapsedBeforePause = TimeSpan.Zero;
        _runningSince = _time.GetUtcNow();
        IsRunning = true;
        IsPaused = false;
    }

    public void Pause()
    {
        if (!IsRunning) return;
        _elapsedBeforePause += _time.GetUtcNow() - _runningSince;
        IsRunning = false;
        IsPaused = true;
    }

    public void Resume()
    {
        if (!IsPaused) return;
        _runningSince = _time.GetUtcNow();
        IsRunning = true;
        IsPaused = false;
    }

    /// <summary>Stops the clock; the elapsed time and counters stay available.</summary>
    public void Stop()
    {
        if (IsRunning)
            _elapsedBeforePause += _time.GetUtcNow() - _runningSince;
        IsRunning = false;
        IsPaused = false;
    }

    /// <summary>Clears progress and time without changing the text.</summary>
    public void ResetProgress()
    {
        Position = 0;
        CorrectChars = 0;
        Errors = 0;
        IsRunning = false;
        IsPaused = false;
        _elapsedBeforePause = TimeSpan.Zero;
    }

    /// <summary>Active typing time; pauses are not counted.</summary>
    public TimeSpan Elapsed => IsRunning
        ? _elapsedBeforePause + (_time.GetUtcNow() - _runningSince)
        : _elapsedBeforePause;

    public int ElapsedSeconds => Math.Max(0, (int)Math.Round(Elapsed.TotalSeconds));

    /// <summary>
    /// Characters and words (5 characters) per minute for the given time.
    /// Less than one second counts as one second so the first key gives a finite value.
    /// </summary>
    public static (double Cpm, double Wpm) CalculateSpeed(int correctChars, int elapsedSeconds)
    {
        var minutes = Math.Max(elapsedSeconds / 60.0, 1.0 / 60.0);
        return (Math.Round(correctChars / minutes, 1), Math.Round(correctChars / 5.0 / minutes, 1));
    }

    /// <summary>
    /// Checks one typed character. A correct one moves the cursor; a wrong one counts an error.
    /// Input is ignored when the session is not running or the text is complete.
    /// </summary>
    public TypingTrainingInputResult Accept(char actual, out char expected)
    {
        expected = Position < SourceText.Length ? SourceText[Position] : '\0';
        if (!IsRunning || IsComplete)
            return TypingTrainingInputResult.Ignored;

        if (actual == expected)
        {
            CorrectChars++;
            Position++;
            return TypingTrainingInputResult.Correct;
        }

        Errors++;
        return TypingTrainingInputResult.Incorrect;
    }

    /// <summary>
    /// The page of text that contains the cursor. After the last character the last page stays shown.
    /// </summary>
    public TypingTrainingPreview GetPreview(int pageLength)
    {
        if (pageLength <= 0) throw new ArgumentOutOfRangeException(nameof(pageLength));

        var position = Math.Clamp(Position, 0, SourceText.Length);
        var pageStart = position == SourceText.Length && position > 0
            ? (position - 1) / pageLength * pageLength
            : position / pageLength * pageLength;
        var pageEnd = Math.Min(SourceText.Length, pageStart + pageLength);

        var typedPrefix = DisplayPreview(SourceText.Substring(pageStart, position - pageStart));
        var next = position < SourceText.Length ? SourceText[position] : (char?)null;
        var currentCharacter = next is { } character && character != ' '
            ? DisplayPreview(character.ToString())
            : "";
        var currentSpace = next == ' ' ? " " : "";

        var upcomingStart = Math.Min(SourceText.Length, position + 1);
        var upcomingText = upcomingStart < pageEnd
            ? DisplayPreview(SourceText.Substring(upcomingStart, pageEnd - upcomingStart))
            : "";

        return new TypingTrainingPreview(typedPrefix, currentCharacter, currentSpace, upcomingText);
    }

    /// <summary>Readable name of a character for error messages.</summary>
    public static string DisplayChar(char ch) => ch switch
    {
        '\n' => "Enter",
        '\t' => "Tab",
        ' ' => "Space",
        _ => ch.ToString()
    };

    private static string DisplayPreview(string text) => text
        .Replace(' ', ' ').Replace('\n', '↵').Replace('\r', '↵').Replace('\t', '⇥');

    private static string DetectLanguage(string text)
    {
        var cyrillic = text.Count(c => c >= '\u0400' && c <= '\u04FF');
        var latin = text.Count(c => (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'));

        if (cyrillic == 0 && latin == 0) return "Other";
        if (cyrillic > 0 && latin > 0) return "Mixed";
        return cyrillic > latin ? "Russian" : "English";
    }
}
