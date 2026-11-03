using ClickStat.Infrastructure.Data;
using ClickStat.Infrastructure.Data.Context;
using ClickStat.Infrastructure.Data.Model;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClickStat.Tests.Words;

public class WordProcessorPersistenceTests
{
    [Fact]
    public async Task FlushAsync_SameTextInDifferentLanguages_SavesSeparateRows()
    {
        using var test = new TestDatabase();
        using var processor = test.CreateProcessor();

        // Один текст, разные языки. Разные количества помогают заметить смешивание.
        var english = CapturedWord.Create("chat", "EN");
        var french = CapturedWord.Create("chat", "FR");
        processor.RecordWord(english);
        processor.RecordWord(english);
        processor.RecordWord(french);
        await processor.FlushAsync();

        // Новый контекст читает именно SQLite, а не буфер обработчика.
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
        await processor.FlushAsync(); // Существующая история должна сохраниться.

        processor.CaptureEnabled = false;
        processor.RecordWord(word);
        processor.RecordWord(CapturedWord.Create("world", "EN"));
        await processor.FlushAsync();

        processor.CaptureEnabled = true;
        await processor.FlushAsync(); // Проверяем, что запрещённые слова не отложились на потом.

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
        // До отключения НЕ сохраняем: проверяем очистку буфера в памяти.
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
        // Создаём схему через приложение, затем имитируем настоящий отказ записи SQLite.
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

        // При ошибке не должно остаться частично сохранённой порции.
        Assert.Empty(await test.ReadWordsAsync());

        await db.Database.ExecuteSqlRawAsync("DROP TRIGGER FailWordInsert");
        // Восстановленный буфер должен объединиться с новыми поступлениями.
        processor.RecordWord(CapturedWord.Create("hello", "EN"));
        await processor.FlushAsync();
        await processor.FlushAsync(); // Повтор не удваивает восстановленную порцию.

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
            // Другая транзакция держит запись. Flush не сможет начать свою транзакцию
            // и дождётся штатного тайм-аута (около 5 секунд), без Thread.Sleep.
            failure = await Record.ExceptionAsync(() => processor.FlushAsync());
            await transaction.RollbackAsync();
        }

        // Проверяем потерю буфера независимо от того, проброшена ли ошибка наружу.
        Assert.True(failure is null or SqliteException, failure?.ToString());
        Assert.Empty(await test.ReadWordsAsync());
        await processor.FlushAsync(); // Повторяем БЕЗ повторного RecordWord.

        var savedWord = Assert.Single(await test.ReadWordsAsync());
        Assert.Equal("hello", savedWord.Word);
        Assert.Equal(1, savedWord.Count);
    }

    // Общая подготовка для новых тестов. Каждый using создаёт отдельную базу,
    // а Dispose убирает её даже при падении Assert. Личная база не используется.
    private sealed class TestDatabase : IDisposable
    {
        private readonly string _directory = Path.Combine(
            Path.GetTempPath(), $"ClickStat-tests-{Guid.NewGuid():N}");
        private readonly string _connectionString;
        private string DbPath => Path.Combine(_directory, "key_statistics.db");

        public TestDatabase()
        {
            Directory.CreateDirectory(_directory);
            using var db = CreateContext();
            _connectionString = db.Database.GetConnectionString()!;
        }

        public WordProcessor CreateProcessor() => new(
            _directory, Path.Combine(_directory, "word-exclusions"), autoFlushEnabled: false);

        public DataContext CreateContext() => new(DbPath);

        public async Task<List<WordStatistics>> ReadWordsAsync()
        {
            await using var db = CreateContext();
            return await db.WordStatistics.AsNoTracking().ToListAsync();
        }

        public void Dispose()
        {
            // Освобождаем только пул этой временной базы, не остальных тестов.
            using var connection = new SqliteConnection(_connectionString);
            SqliteConnection.ClearPool(connection);
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task FlushAsync_RepeatedWord_SavesSingleRowWithTotalCount()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"ClickStat-tests-{Guid.NewGuid():N}");

        Directory.CreateDirectory(directory);

        try
        {
            using var processor = new WordProcessor(
                dataDirectory: directory,
                exclusionsDirectory: Path.Combine(directory, "word-exclusions"),
                autoFlushEnabled: false);

            var word = CapturedWord.Create("hello", "EN");

            processor.RecordWord(word);
            processor.RecordWord(word);

            await processor.FlushAsync();

            var dbPath = Path.Combine(directory, "key_statistics.db");

            await using var db = new DataContext(dbPath);

            var rows = await db.WordStatistics
                .AsNoTracking()
                .ToListAsync();

            var savedWord = Assert.Single(rows);

            Assert.Equal("hello", savedWord.Word);
            Assert.Equal("EN", savedWord.LanguageCode);
            Assert.Equal(2, savedWord.Count);
        }
        finally
        {
            SqliteConnection.ClearAllPools();

            Directory.Delete(directory, recursive: true);
        }
    }
    [Fact]
    public async Task FlushAsync_WithoutNewWords_DoesNotIncreaseCount()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"ClickStat-tests-{Guid.NewGuid():N}");

        Directory.CreateDirectory(directory);

        try
        {
            using var processor = new WordProcessor(
                dataDirectory: directory,
                exclusionsDirectory: Path.Combine(directory, "word-exclusions"),
                autoFlushEnabled: false);

            var word = CapturedWord.Create("hello", "EN");
            processor.RecordWord(word);

            await processor.FlushAsync();
            await processor.FlushAsync();

            var dbPath = Path.Combine(directory, "key_statistics.db");
            await using var db = new DataContext(dbPath);

            var rows = await db.WordStatistics.AsNoTracking().ToListAsync();
            var savedWord = Assert.Single(rows);

            Assert.Equal("hello", savedWord.Word);
            Assert.Equal("EN", savedWord.LanguageCode);
            Assert.Equal(1, savedWord.Count);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task FlushAsync_NewBatch_IncreasesExistingWordCount()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"ClickStat-tests-{Guid.NewGuid():N}");

        Directory.CreateDirectory(directory);

        try
        {
            using var processor = new WordProcessor(
                dataDirectory: directory,
                exclusionsDirectory: Path.Combine(directory, "word-exclusions"),
                autoFlushEnabled: false);

            var word = CapturedWord.Create("hello", "EN");

            processor.RecordWord(word);
            await processor.FlushAsync();

            processor.RecordWord(word);
            processor.RecordWord(word);
            await processor.FlushAsync();

            var dbPath = Path.Combine(directory, "key_statistics.db");
            await using var db = new DataContext(dbPath);

            var rows = await db.WordStatistics.AsNoTracking().ToListAsync();
            var savedWord = Assert.Single(rows);

            Assert.Equal("hello", savedWord.Word);
            Assert.Equal("EN", savedWord.LanguageCode);
            Assert.Equal(3, savedWord.Count);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            Directory.Delete(directory, recursive: true);
        }
    }

}
