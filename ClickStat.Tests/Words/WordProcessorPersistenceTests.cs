using ClickStat.Infrastructure.Data.Model;
using ClickStat.Tests.Helpers;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClickStat.Tests.Words;

public class WordProcessorPersistenceTests
{
    [Fact]
    public void CaptureEnabled_IsRestoredByAnotherProcessor()
    {
        using var test = new TestDatabase();

        using (var first = test.CreateProcessor())
        {
            first.CaptureEnabled = false;
        }

        using (var second = test.CreateProcessor())
        {
            Assert.False(second.CaptureEnabled);

            second.CaptureEnabled = true;
        }

        using var third = test.CreateProcessor();

        Assert.True(third.CaptureEnabled);
    }

    [Fact]
    public async Task FlushAsync_SameTextInDifferentLanguages_SavesSeparateRows()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();

        var english = CapturedWord.Create("chat", "EN");
        var french = CapturedWord.Create("chat", "FR");
        processor.RecordWord(english);
        processor.RecordWord(english);
        processor.RecordWord(french);
        await processor.FlushAsync();

        var rows = await test.ReadWordsAsync();
        Assert.Equal(2, rows.Count);
        var englishRow = Assert.Single(rows.Where(row => row.LanguageCode == "EN"));
        var frenchRow = Assert.Single(rows.Where(row => row.LanguageCode == "FR"));
        Assert.Equal("chat", englishRow.Word);
        Assert.Equal(2, englishRow.Count);
        Assert.Equal("chat", frenchRow.Word);
        Assert.Equal(1, frenchRow.Count);
    }

    [Fact]
    public async Task CaptureDisabled_NewWordsAreIgnored_ExistingHistoryIsKept()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();
        var word = CapturedWord.Create("hello", "EN");
        processor.RecordWord(word);
        await processor.FlushAsync(); 

        processor.CaptureEnabled = false;
        processor.RecordWord(word);
        processor.RecordWord(CapturedWord.Create("world", "EN"));
        await processor.FlushAsync();

        processor.CaptureEnabled = true;
        await processor.FlushAsync(); 

        var savedWord = Assert.Single(await test.ReadWordsAsync());
        Assert.Equal("hello", savedWord.Word);
        Assert.Equal(1, savedWord.Count);
    }

    [Fact]
    public async Task CaptureDisabled_DiscardsUnsavedWords()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();
        processor.RecordWord(CapturedWord.Create("hello", "EN"));
        processor.CaptureEnabled = false;
        processor.CaptureEnabled = true;

        processor.RecordWord(CapturedWord.Create("world", "EN"));
        await processor.FlushAsync();

        var savedWord = Assert.Single(await test.ReadWordsAsync());
        Assert.Equal("world", savedWord.Word);
        Assert.Equal(1, savedWord.Count);
    }

    [Fact]
    public async Task FlushAsync_InsertFailure_RollsBackAndRestoresBufferForRetry()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();
        await processor.GetTopWords();
        await using var db = test.CreateContext();
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER FailWordInsert BEFORE INSERT ON WordStatistics
            WHEN NEW.Word = 'world'
            BEGIN
                SELECT RAISE(ABORT, 'Simulated write failure');
            END;
            """);

        processor.RecordWord(CapturedWord.Create("hello", "EN"));
        processor.RecordWord(CapturedWord.Create("world", "EN"));
        await processor.FlushAsync();

        Assert.Empty(await test.ReadWordsAsync());

        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER FailWordInsert");
        processor.RecordWord(CapturedWord.Create("hello", "EN"));
        await processor.FlushAsync();
        await processor.FlushAsync(); 

        var rows = await test.ReadWordsAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(2, Assert.Single(rows.Where(row => row.Word == "hello")).Count);
        Assert.Equal(1, Assert.Single(rows.Where(row => row.Word == "world")).Count);
    }

    [Fact]
    public async Task FlushAsync_TransactionStartFailure_PreservesBufferForRetry()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();
        await processor.GetTopWords();
        processor.RecordWord(CapturedWord.Create("hello", "EN"));

        await using var db = test.CreateContext();
        await db.Database.OpenConnectionAsync();
        Exception? failure;
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            failure = await Record.ExceptionAsync(() => processor.FlushAsync());
            await transaction.RollbackAsync();
        }

        Assert.True(failure is null or SqliteException, failure?.ToString());
        Assert.Empty(await test.ReadWordsAsync());
        await processor.FlushAsync(); 

        var savedWord = Assert.Single(await test.ReadWordsAsync());
        Assert.Equal("hello", savedWord.Word);
        Assert.Equal(1, savedWord.Count);
    }


    [Fact]
    public async Task FlushAsync_RepeatedWord_SavesSingleRowWithTotalCount()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();

        var word = CapturedWord.Create("hello", "EN");

        processor.RecordWord(word);
        processor.RecordWord(word);
        await processor.FlushAsync();

        var savedWord = Assert.Single(await test.ReadWordsAsync());

        Assert.Equal("hello", savedWord.Word);
        Assert.Equal("EN", savedWord.LanguageCode);
        Assert.Equal(2, savedWord.Count);
    }

    [Fact]
    public async Task FlushAsync_WithoutNewWords_DoesNotIncreaseCount()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();

        processor.RecordWord(CapturedWord.Create("hello", "EN"));

        await processor.FlushAsync();
        await processor.FlushAsync();

        var savedWord = Assert.Single(await test.ReadWordsAsync());

        Assert.Equal("hello", savedWord.Word);
        Assert.Equal("EN", savedWord.LanguageCode);
        Assert.Equal(1, savedWord.Count);
    }

    [Fact]
    public async Task FlushAsync_NewBatch_IncreasesExistingWordCount()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();

        var word = CapturedWord.Create("hello", "EN");

        processor.RecordWord(word);
        await processor.FlushAsync();

        processor.RecordWord(word);
        processor.RecordWord(word);
        await processor.FlushAsync();

        var savedWord = Assert.Single(await test.ReadWordsAsync());

        Assert.Equal("hello", savedWord.Word);
        Assert.Equal("EN", savedWord.LanguageCode);
        Assert.Equal(3, savedWord.Count);
    }
    [Fact]

    public async Task GetTopWords_ShowsOnlyWordsWithAtLeastSixOccurrences()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();

        // Arrange: create words below, at, and above the visibility threshold.
        for (int i = 0; i < 5; i++)
            processor.RecordWord(CapturedWord.Create("alpha", "EN"));

        for (int i = 0; i < 6; i++)
            processor.RecordWord(CapturedWord.Create("bravo", "EN"));

        for (int i = 0; i < 7; i++)
            processor.RecordWord(CapturedWord.Create("charlie", "EN"));

        await processor.FlushAsync();

        // Act: request the words displayed to the user.
        var visibleWords = await processor.GetTopWords();

        // Assert: only frequent words are visible, ordered by count descending.
        Assert.Equal(2, visibleWords.Count);

        Assert.Equal("charlie", visibleWords[0].Word);
        Assert.Equal(7, visibleWords[0].Count);

        Assert.Equal("bravo", visibleWords[1].Word);
        Assert.Equal(6, visibleWords[1].Count);

        // Hidden words must remain stored so their counts can grow.
        var storedWords = await test.ReadWordsAsync();

        Assert.Equal(3, storedWords.Count);

        var alpha = Assert.Single(
            storedWords.Where(word => word.Word == "alpha"));

        Assert.Equal(5, alpha.Count);
    }

    [Fact]
    public async Task FlushAsync_PassesAccumulatedWordsToInjectedRepository()
    {
        using var test = new TestDatabase();

        var repository = new RecordingWordStatisticsRepository();

        using var processor = test.CreateProcessor(repository);

        var word = CapturedWord.Create("hello", "EN");

        processor.RecordWord(word);
        processor.RecordWord(word);

        await processor.FlushAsync();
        await processor.FlushAsync();

        // Only the first flush should send a batch.
        var batch = Assert.Single(repository.SavedBatches);

        // That batch should contain one word with two occurrences.
        var entry = Assert.Single(batch);

        Assert.Equal(word, entry.Key);
        Assert.Equal(2, entry.Value);
    }

    [Theory]
    [InlineData("loren", "EN", 11)]
    [InlineData("ipsum", "EN", 6)]
    public async Task GetTopWords_ReadsWordsFromInjectedRepository(string wordText, string languageCode, int count)
    {
        using var test = new TestDatabase();

        var repository = new RecordingWordStatisticsRepository();

        repository.WordsToRead.Add(new WordStatistics
        {
            Word = wordText,
            LanguageCode = languageCode,
            Count = count,
            LastTyped = DateTime.Now
        });

        repository.WordsToRead.Add(new WordStatistics
        {
            Word = "hello",
            LanguageCode = "EN",
            Count = 4,
            LastTyped = DateTime.Now
        });

        using var processor = test.CreateProcessor(repository);

        var visibleWords = await processor.GetTopWords();

        var word = Assert.Single(visibleWords);

        Assert.Equal(wordText, word.Word);
        Assert.Equal(languageCode, word.LanguageCode);
        Assert.Equal(count, word.Count);
    }
    [Fact]
    public async Task DeleteHistoryAsync_WhenCaptureDisabled_RemovesSavedWords()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();

        processor.RecordWord(CapturedWord.Create("hello", "EN"));
        processor.RecordWord(CapturedWord.Create("bonjour", "FR"));
        await processor.FlushAsync();

        // Verify that the database contains history before deletion.
        Assert.Equal(2, (await test.ReadWordsAsync()).Count);

        processor.CaptureEnabled = false;

        await processor.DeleteHistoryAsync();

        // Read the database directly to verify actual deletion.
        Assert.Empty(await test.ReadWordsAsync());

        // Collection should still work after history has been deleted.
        processor.CaptureEnabled = true;
        processor.RecordWord(CapturedWord.Create("world", "EN"));
        await processor.FlushAsync();

        var savedWord = Assert.Single(await test.ReadWordsAsync());

        Assert.Equal("world", savedWord.Word);
        Assert.Equal(1, savedWord.Count);
    }
    [Fact]
    public async Task DeleteHistoryAsync_WhenCaptureEnabled_ThrowsAndKeepsHistory()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();

        processor.RecordWord(CapturedWord.Create("hello", "EN"));
        await processor.FlushAsync();

        // Deletion must be rejected while collection is enabled.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => processor.DeleteHistoryAsync());

        var savedWord = Assert.Single(await test.ReadWordsAsync());

        Assert.Equal("hello", savedWord.Word);
        Assert.Equal(1, savedWord.Count);

        // A rejected deletion must release the gate and allow later saves.
        processor.RecordWord(CapturedWord.Create("hello", "EN"));
        await processor.FlushAsync();

        savedWord = Assert.Single(await test.ReadWordsAsync());

        Assert.Equal(2, savedWord.Count);
    }

    [Fact]
    public async Task AnalyzeHistoryAsync_CallsRepositoryCleanup()
    {
        using var test = new TestDatabase();
        var repository = new RecordingWordStatisticsRepository();
        using var processor = test.CreateProcessor(repository);

        await processor.AnalyzeHistoryAsync();

        Assert.Equal(1, repository.DeleteInvalidWordsCallCount);
    }

    [Fact]
    public async Task AnalyzeHistoryAsync_RemovesInvalidWords_PreservesValidData()
    {
        using var test = new TestDatabase();
        var lastTyped = new DateTime(2026, 11, 5, 12, 0, 0);

        // Insert directly: normal capture would reject the invalid word.
        await using (var db = test.CreateContext())
        {
            db.WordStatistics.AddRange(
                new WordStatistics
                {
                    Word = "кассса",
                    LanguageCode = "RU",
                    Count = 17,
                    LastTyped = lastTyped
                },
                new WordStatistics
                {
                    Word = "ааааа",
                    LanguageCode = "RU",
                    Count = 20,
                    LastTyped = lastTyped
                });

            await db.SaveChangesAsync();
        }

        using var processor = test.CreateProcessor();

        await processor.AnalyzeHistoryAsync();

        var rows = await test.ReadWordsAsync();
        var savedWord = Assert.Single(rows);

        Assert.Equal("кассса", savedWord.Word);
        Assert.Equal("RU", savedWord.LanguageCode);
        Assert.Equal(17, savedWord.Count);
        Assert.Equal(lastTyped, savedWord.LastTyped);
    }

    [Fact]
    public async Task AnalyzeHistoryAsync_CleansMultipleBatches()
    {
        using var test = new TestDatabase();
        var lastTyped = new DateTime(2026, 11, 5, 12, 0, 0);

        // Insert directly: normal capture would reject the invalid word.
        await using (var db = test.CreateContext())
        {
            for (var i = 0; i < 1200; i++)
            {
                db.WordStatistics.Add(new WordStatistics
                {
                    Word = $"aaaaa{i}",
                    LanguageCode = "EN",
                    Count = 10,
                    LastTyped = new DateTime(2026, 11, 5)
                });
            }

            db.WordStatistics.Add(
                new WordStatistics
                {
                    Word = "hello",
                    LanguageCode = "EN",
                    Count = 17,
                    LastTyped = lastTyped
                });
            await db.SaveChangesAsync();
        }

        using var processor = test.CreateProcessor();

        await processor.AnalyzeHistoryAsync();

        var rows = await test.ReadWordsAsync();
        var savedWord = Assert.Single(rows);


        Assert.Equal("hello", savedWord.Word);
        Assert.Equal("EN", savedWord.LanguageCode);
        Assert.Equal(17, savedWord.Count);
        Assert.Equal(lastTyped, savedWord.LastTyped);
    }

    [Fact]
    public async Task AnalyzeHistoryAsync_MixedBatches_PreservesValidWordsWithoutSkippingInvalidRows()
    {
        using var test = new TestDatabase();
        var lastTyped = new DateTime(2026, 11, 5, 12, 0, 0);

        await using (var db = test.CreateContext())
        {
            // This valid word sorts before the invalid rows and survives the first batch.
            db.WordStatistics.Add(new WordStatistics
            {
                Word = "aaa",
                LanguageCode = "EN",
                Count = 23,
                LastTyped = lastTyped
            });

            // Multiple batches expose incorrect offsets after rows are deleted.
            for (var i = 0; i < 1200; i++)
            {
                db.WordStatistics.Add(new WordStatistics
                {
                    Word = $"aaaaa{i}",
                    LanguageCode = "EN",
                    Count = 10,
                    LastTyped = lastTyped
                });
            }

            db.WordStatistics.Add(new WordStatistics
            {
                Word = "hello",
                LanguageCode = "EN",
                Count = 17,
                LastTyped = lastTyped
            });

            await db.SaveChangesAsync();
        }

        using var processor = test.CreateProcessor();
        await processor.AnalyzeHistoryAsync();

        var rows = await test.ReadWordsAsync();
        Assert.Equal(2, rows.Count);

        var first = Assert.Single(rows.Where(word => word.Word == "aaa"));
        Assert.Equal("EN", first.LanguageCode);
        Assert.Equal(23, first.Count);
        Assert.Equal(lastTyped, first.LastTyped);

        var last = Assert.Single(rows.Where(word => word.Word == "hello"));
        Assert.Equal("EN", last.LanguageCode);
        Assert.Equal(17, last.Count);
        Assert.Equal(lastTyped, last.LastTyped);
    }
    [Fact]
    public async Task FlushAsync_CaptureRestartedDuringFailure_DiscardsOldBatch()
    {
        using var test = new TestDatabase();
        var repository = new RecordingWordStatisticsRepository();
        using var processor = test.CreateProcessor(repository);

        processor.RecordWord(CapturedWord.Create("hello", "EN"));

        repository.SaveBehavior = () =>
        {
            // Simulate restarting capture while the old batch is being saved.
            processor.CaptureEnabled = false;
            processor.CaptureEnabled = true;

            return Task.FromException(
                new IOException("Simulated save failure."));
        };

        await processor.FlushAsync();

        // Further saves succeed.
        repository.SaveBehavior = null;

        processor.RecordWord(CapturedWord.Create("world", "EN"));
        await processor.FlushAsync();

        Assert.Equal(2, repository.SavedBatches.Count);

        var latestBatch = repository.SavedBatches[1];
        var entry = Assert.Single(latestBatch);

        Assert.Equal(CapturedWord.Create("world", "EN"), entry.Key);
        Assert.Equal(1, entry.Value);
    }
    
    [Fact]
    public async Task OnApplicationExitAsync_SavesPendingWords_RejectsNewWords()
    {
        using var test = new TestDatabase();
        var repository = new RecordingWordStatisticsRepository();
        using var processor = test.CreateProcessor(repository);

        var acceptedWord = CapturedWord.Create("hello", "EN");
        var rejectedWord = CapturedWord.Create("world", "EN");

        processor.RecordWord(acceptedWord);

        repository.SaveBehavior = () =>
        {
            // Simulate an event arriving during the final save.
            processor.RecordWord(rejectedWord);

            return Task.CompletedTask;
        };

        await processor.OnApplicationExitAsync();

        // Events arriving after shutdown starts must also be ignored.
        processor.RecordWord(rejectedWord);
        await processor.FlushAsync();

        var batch = Assert.Single(repository.SavedBatches);
        var entry = Assert.Single(batch);

        Assert.Equal(acceptedWord, entry.Key);
        Assert.Equal(1, entry.Value);

        // Shutdown must not change the user's saved capture preference.
        Assert.True(processor.CaptureEnabled);
    }
}
