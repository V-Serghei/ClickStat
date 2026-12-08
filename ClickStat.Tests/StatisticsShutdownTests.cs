using System.Windows.Forms;
using ClickStat.Infrastructure.Data;
using ClickStat.Infrastructure.Data.Context;
using ClickStat.Infrastructure.InputMonitoring;
using ClickStat.Tests.Helpers;
using Microsoft.EntityFrameworkCore;

namespace ClickStat.Tests;

public sealed class StatisticsShutdownTests
{
    [Theory]
    [InlineData("keyboard", "KeyStatistics")]
    [InlineData("mouse", "MouseStatistics")]
    [InlineData("hourly", "HourlyActivities")]
    [InlineData("applications", "AppUsageStatistics")]
    [InlineData("gamepads", "GamepadButtonStatistics")]
    public async Task FinalSave_FailurePreservesCounts_AndRetryWritesThemOnce(string source, string table)
    {
        using var test = new TestDatabase();
        var adapter = await CreateSourceAsync(source, test);
        using var owner = adapter.Owner;
        await using var db = test.CreateContext();

        // Block both inserts and updates to cover new and previously saved counters.
        await db.Database.ExecuteSqlRawAsync($"""
            CREATE TRIGGER FailFinalInsert BEFORE INSERT ON {table}
            BEGIN SELECT RAISE(ABORT, 'Simulated save failure'); END;
            CREATE TRIGGER FailFinalUpdate BEFORE UPDATE ON {table}
            BEGIN SELECT RAISE(ABORT, 'Simulated save failure'); END;
            """);

        await adapter.RecordAsync();
        await adapter.RecordAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => adapter.SaveAsync());
        Assert.Equal(0L, await adapter.ReadCountAsync(db));

        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER FailFinalInsert; DROP TRIGGER FailFinalUpdate;");
        await adapter.SaveAsync();
        await adapter.SaveAsync();

        Assert.Equal(2L, await adapter.ReadCountAsync(db));
        if (source == "keyboard")
            Assert.Equal(2, await db.KeyStatisticsForTheDay.SumAsync(row => row.ClickCount));
    }

    private static async Task<Source> CreateSourceAsync(string name, TestDatabase test)
    {
        switch (name)
        {
            case "keyboard":
            {
                var processor = new KeyDataProcessor(test.Paths);
                return new(processor, () => processor.ProcessKeyPress(Keys.A), processor.OnApplicationExitAsync,
                    async db => await db.KeyStatistics.SumAsync(row => (long)row.Count));
            }
            case "mouse":
            {
                var processor = new MouseDataProcessor(test.Paths);
                return new(processor, () =>
                {
                    processor.TrackButtonClick((int)MouseButtons.Left, "Left");
                    return Task.CompletedTask;
                }, processor.OnApplicationExitAsync,
                    async db => await db.MouseStatistics.SumAsync(row => row.Count));
            }
            case "hourly":
            {
                var processor = new HourlyActivityProcessor(test.Paths);
                await processor.GetAll();
                return new(processor, () =>
                {
                    processor.Record();
                    return Task.CompletedTask;
                }, processor.OnApplicationExitAsync,
                    async db => await db.HourlyActivities.SumAsync(row => (long)row.Count));
            }
            case "applications":
            {
                var processor = new AppUsageProcessor(test.Paths);
                return new(processor, () =>
                {
                    processor.RecordKey();
                    return Task.CompletedTask;
                }, processor.OnApplicationExitAsync,
                    async db => await db.AppUsageStatistics.SumAsync(row => (long)row.KeyCount));
            }
            case "gamepads":
            {
                var processor = new GamepadMonitorService(test.Paths);
                return new(processor, () =>
                {
                    // Buffer an accepted event without requiring physical hardware or native discovery.
                    processor.BufferButtonDelta("test-device", "Test controller", (GamepadDeviceType)0, "A");
                    return Task.CompletedTask;
                }, processor.OnApplicationExitAsync,
                    async db => await db.GamepadButtonStatistics.SumAsync(row => (long)row.Count));
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(name));
        }
    }

    private sealed record Source(IDisposable Owner, Func<Task> RecordAsync,
        Func<Task> SaveAsync, Func<DataContext, Task<long>> ReadCountAsync);
}
