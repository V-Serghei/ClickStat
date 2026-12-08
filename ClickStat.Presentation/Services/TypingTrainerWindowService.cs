using System.Windows;
using ClickStat.Infrastructure.Data;
using ClickStat.Presentation.ViewModels;
using ClickStat.Presentation.Views;

namespace ClickStat.Presentation.Services;

/// <summary>
/// Owns the typing trainer window. The Keyboard tab and the Training page share it,
/// so only one trainer can be open at a time.
/// </summary>
public sealed class TypingTrainerWindowService : ITypingTrainerWindowService
{
    private readonly LiveEventBus _liveBus;
    private readonly TypingTrainingProcessor _processor;
    private TypingTrainerWindow? _window;

    public TypingTrainerWindowService(LiveEventBus liveBus, TypingTrainingProcessor processor)
    {
        _liveBus = liveBus;
        _processor = processor;
    }

    public event EventHandler? TrainerClosed;

    public void Show()
    {
        if (_window is { IsVisible: true })
        {
            _window.Activate();
            return;
        }

        var window = new TypingTrainerWindow
        {
            Owner = Application.Current.MainWindow,
            DataContext = new TypingTrainerViewModel(_liveBus, _processor)
        };

        // The window disposes its view model when it closes.
        window.Closed += (_, _) =>
        {
            _window = null;
            TrainerClosed?.Invoke(this, EventArgs.Empty);
        };

        _window = window;
        window.Show();
    }
}
