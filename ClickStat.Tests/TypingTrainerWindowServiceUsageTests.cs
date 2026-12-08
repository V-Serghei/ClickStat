using ClickStat.Infrastructure.Configuration;
using ClickStat.Infrastructure.Data;
using ClickStat.Presentation.ViewModels;
using ClickStat.Tests.Helpers;

namespace ClickStat.Tests;

public sealed class TypingTrainerWindowServiceUsageTests
{
    [Fact]
    public async Task TrainingProgress_ReloadsResults_WhenTheTrainerWindowCloses()
    {
        using var db = new TestDatabase();
        var processor = new TypingTrainingProcessor(db.Paths);
        var windows = new FakeTypingTrainerWindowService();
        var vm = new TrainingProgressViewModel(processor, windows);
        await vm.LoadAsync();
        Assert.False(vm.HasData);

        // A session finished in the trainer, which may have been opened from the Keyboard tab.
        await processor.SaveResultAsync("English", 100, 95, 5, 95, 100, 20, 60);
        windows.RaiseClosed();

        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!vm.HasData && DateTime.UtcNow < deadline)
            await Task.Delay(20);

        Assert.True(vm.HasData);
        Assert.Single(vm.RecentResults);
        Assert.Equal("", vm.LoadError);
    }

    [Fact]
    public async Task TrainingProgress_ShowsLoadError_InsteadOfThrowing()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ClickStatTests", Guid.NewGuid().ToString("N"));
        try
        {
            var paths = new AppPaths(directory, directory);
            // A folder where the database file should be makes every query fail.
            Directory.CreateDirectory(paths.DatabasePath);
            var vm = new TrainingProgressViewModel(new TypingTrainingProcessor(paths), new FakeTypingTrainerWindowService());

            await vm.LoadAsync();
            Assert.NotEqual("", vm.LoadError);
            Assert.False(vm.IsLoading);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void TrainingProgress_OpensTheSharedTrainerWindow()
    {
        using var db = new TestDatabase();
        var windows = new FakeTypingTrainerWindowService();
        var vm = new TrainingProgressViewModel(new TypingTrainingProcessor(db.Paths), windows);

        vm.OpenTypingTrainerCommand.Execute(null);

        Assert.Equal(1, windows.ShowCount);
    }
}
