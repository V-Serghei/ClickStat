namespace ClickStat.Presentation.Services.Abstractions;

public interface IAchievementService
{
    Task<IReadOnlyList<AchievementProgress>> RefreshAsync();
}
