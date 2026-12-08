namespace ClickStat.Presentation.Services;

/// <summary>Opens the single typing trainer window of the application.</summary>
public interface ITypingTrainerWindowService
{
    /// <summary>Raised after the trainer window has closed, so views can reload saved results.</summary>
    event EventHandler? TrainerClosed;

    /// <summary>Shows the trainer window, or activates it if it is already open.</summary>
    void Show();
}
