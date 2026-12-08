using System.Globalization;
using System.Windows.Threading;
using ClickStat.Infrastructure.Data.Model;
using ClickStat.Presentation.ViewModels;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests.Words;

public sealed class WordsViewModelTests
{
    [Fact]
    public async Task SwitchingLanguage_DiscardsAnOlderResponseThatFinishesLater()
    {
        using var test = new TestDatabase();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await VerifyLanguageSwitchAsync(test);
                    completed.TrySetResult();
                }
                catch (Exception ex) { completed.TrySetException(ex); }
                finally { dispatcher.BeginInvokeShutdown(DispatcherPriority.Send); }
            }));
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        try
        {
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(15));
        }
        finally
        {
            Assert.True(thread.Join(TimeSpan.FromSeconds(5)), "UI test thread did not stop.");
        }
    }

    private static async Task VerifyLanguageSwitchAsync(TestDatabase test)
    {
        var repository = new RecordingWordStatisticsRepository();
        using var processor = test.CreateProcessor(repository);
        var viewModel = new WordsViewModel(processor);
        var originalCode = viewModel.SelectedLanguage!.Code;
        var nextCulture = CultureInfo.GetCultureInfo(originalCode == "EN" ? "ru-RU" : "en-US");
        var nextLanguage = new WordLanguageOption(nextCulture);
        var firstStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var nextDisplayed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        repository.StatisticsBehavior = async code =>
        {
            if (code == originalCode)
            {
                firstStarted.TrySetResult();
                await releaseFirst.Task;
            }
            return new WordStatisticsSummary(
                [new WordStatistics { Word = code, LanguageCode = code, Count = 6 }], 1, 6);
        };
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(viewModel.IsLoading) && !viewModel.IsLoading
                && viewModel.SelectedLanguage?.Code == nextLanguage.Code)
                nextDisplayed.TrySetResult();
        };

        var firstLoad = viewModel.LoadAsync();
        try
        {
            await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
            viewModel.SelectLanguageCommand.Execute(nextLanguage);
            await nextDisplayed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            releaseFirst.TrySetResult();
            await firstLoad;
        }

        Assert.False(viewModel.LoadFailed);
        Assert.False(viewModel.IsLoading);
        Assert.Equal(nextLanguage.Code, viewModel.SelectedLanguage!.Code);
        Assert.Equal(nextLanguage.Code, Assert.Single(viewModel.TopWords).LanguageCode);
        Assert.Equal(1, viewModel.UniqueCount);
        Assert.Equal(6L, viewModel.TotalTyped);
    }
}
