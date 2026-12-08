using ClickStat.Presentation.Model;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests;

public sealed class TypingTrainingSessionTests
{
    private static TypingTrainingSession StartedSession(string text, ManualTimeProvider? time = null)
    {
        var session = new TypingTrainingSession(time) { SourceText = text };
        session.Start();
        return session;
    }

    [Fact]
    public void Accept_CorrectCharacter_MovesCursor_WrongCharacter_CountsErrorWithoutMoving()
    {
        var session = StartedSession("ab");

        Assert.Equal(TypingTrainingInputResult.Incorrect, session.Accept('x', out var expected));
        Assert.Equal('a', expected);
        Assert.Equal(0, session.Position);
        Assert.Equal(1, session.Errors);

        Assert.Equal(TypingTrainingInputResult.Correct, session.Accept('a', out _));
        Assert.Equal(1, session.Position);
        Assert.Equal(1, session.CorrectChars);
        Assert.Equal(1, session.RemainingCharacters);
        Assert.Equal(50, session.ProgressPercent);
        Assert.Equal(50, session.Accuracy);
    }

    [Fact]
    public void Accept_IsIgnored_BeforeStart_WhilePaused_AndAfterTheLastCharacter()
    {
        var session = new TypingTrainingSession { SourceText = "a" };
        Assert.Equal(TypingTrainingInputResult.Ignored, session.Accept('a', out _));

        session.Start();
        session.Pause();
        Assert.Equal(TypingTrainingInputResult.Ignored, session.Accept('a', out _));

        session.Resume();
        Assert.Equal(TypingTrainingInputResult.Correct, session.Accept('a', out _));
        Assert.True(session.IsComplete);
        Assert.Equal(TypingTrainingInputResult.Ignored, session.Accept('a', out _));
        Assert.Equal(1, session.CorrectChars);
        Assert.Equal(0, session.Errors);
    }

    [Fact]
    public void SourceText_NormalizesLineBreaks_SoEnterMatchesEveryNewline()
    {
        var session = StartedSession("a\r\nb\rc");

        Assert.Equal("a\nb\nc", session.SourceText);
        foreach (var ch in "a\nb\nc")
            Assert.Equal(TypingTrainingInputResult.Correct, session.Accept(ch, out _));
        Assert.True(session.IsComplete);
    }

    [Theory]
    [InlineData(' ', "Space")]
    [InlineData('\t', "Tab")]
    [InlineData('\n', "Enter")]
    [InlineData('ж', "ж")]
    public void DisplayChar_NamesWhitespaceKeys(char ch, string expected) =>
        Assert.Equal(expected, TypingTrainingSession.DisplayChar(ch));

    [Fact]
    public void Elapsed_DoesNotCountPauses()
    {
        var time = new ManualTimeProvider();
        var session = StartedSession("abc", time);

        time.Advance(TimeSpan.FromSeconds(10));
        session.Pause();
        time.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(10, session.ElapsedSeconds);

        session.Resume();
        time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(15, session.ElapsedSeconds);

        session.Stop();
        time.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(15, session.ElapsedSeconds);
    }

    [Fact]
    public void Start_AfterAnAttempt_ClearsProgressErrorsAndTime()
    {
        var time = new ManualTimeProvider();
        var session = StartedSession("ab", time);
        session.Accept('a', out _);
        session.Accept('x', out _);
        time.Advance(TimeSpan.FromSeconds(30));
        session.Stop();

        session.Start();

        Assert.Equal(0, session.Position);
        Assert.Equal(0, session.CorrectChars);
        Assert.Equal(0, session.Errors);
        Assert.Equal(0, session.ElapsedSeconds);
        Assert.Equal(100, session.Accuracy);
        Assert.True(session.IsRunning);
    }

    [Theory]
    [InlineData(300, 60, 300, 60)]  // 300 characters in one minute
    [InlineData(50, 30, 100, 20)]   // half a minute doubles the rate
    [InlineData(5, 0, 300, 60)]     // under one second counts as one second
    [InlineData(0, 10, 0, 0)]
    public void CalculateSpeed_UsesFiveCharactersPerWord(int correct, int seconds, double cpm, double wpm)
    {
        var speed = TypingTrainingSession.CalculateSpeed(correct, seconds);

        Assert.Equal(cpm, speed.Cpm);
        Assert.Equal(wpm, speed.Wpm);
    }

    [Theory]
    [InlineData("привет", "Russian")]
    [InlineData("hello", "English")]
    [InlineData("hello мир", "Mixed")]
    [InlineData("123 !?", "Other")]
    public void DetectedLanguage_FollowsTheAlphabetOfTheText(string text, string expected) =>
        Assert.Equal(expected, new TypingTrainingSession { SourceText = text }.DetectedLanguage);

    [Fact]
    public void GetPreview_ShowsThePageAroundTheCursor_AndKeepsTheLastPageAtTheEnd()
    {
        var session = StartedSession("abcd ef");

        var first = session.GetPreview(pageLength: 4);
        Assert.Equal("", first.TypedPrefix);
        Assert.Equal("a", first.CurrentCharacter);
        Assert.Equal("bcd", first.UpcomingText);

        foreach (var ch in "abcd")
            session.Accept(ch, out _);
        var secondPage = session.GetPreview(pageLength: 4);
        Assert.Equal("", secondPage.TypedPrefix);
        Assert.Equal("", secondPage.CurrentCharacter);
        Assert.Equal(" ", secondPage.CurrentSpace);
        Assert.Equal("ef", secondPage.UpcomingText);

        foreach (var ch in " ef")
            session.Accept(ch, out _);
        var end = session.GetPreview(pageLength: 4);
        Assert.Equal(" ef", end.TypedPrefix);
        Assert.Equal("", end.CurrentCharacter);
        Assert.Equal("", end.UpcomingText);
    }

    [Fact]
    public void EmptyText_IsNotComplete_AndHasFullAccuracy()
    {
        var session = new TypingTrainingSession();

        Assert.False(session.IsComplete);
        Assert.Equal(0, session.ProgressPercent);
        Assert.Equal(100, session.Accuracy);
    }
}
