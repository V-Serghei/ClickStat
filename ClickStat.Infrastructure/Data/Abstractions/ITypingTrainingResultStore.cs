namespace ClickStat.Infrastructure.Data.Abstractions;

/// <summary>Saves the summary of a finished typing exercise.</summary>
public interface ITypingTrainingResultStore
{
    Task SaveResultAsync(
        string language,
        int textLength,
        int correctChars,
        int errors,
        double accuracy,
        double cpm,
        double wpm,
        int durationSeconds);
}
