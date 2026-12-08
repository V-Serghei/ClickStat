namespace ClickStat.Infrastructure.Data.Entities;

public sealed class TypingTrainingEntry
{
    public int Id { get; set; }
    public string Language { get; set; } = "";
    public int TextLength { get; set; }
    public int CorrectChars { get; set; }
    public int Errors { get; set; }
    public double Accuracy { get; set; }
    public double Cpm { get; set; }
    public double Wpm { get; set; }
    public int DurationSeconds { get; set; }
    public string CompletedAt { get; set; } = "";
}