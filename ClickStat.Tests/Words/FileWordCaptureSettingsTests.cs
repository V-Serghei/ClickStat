using ClickStat.Infrastructure.Configuration;

namespace ClickStat.Tests.Words;

public sealed class FileWordCaptureSettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        $"ClickStat-settings-tests-{Guid.NewGuid():N}");

    private string SettingsPath =>
        Path.Combine(_directory, "word-capture.txt");

    [Fact]
    public void Load_WhenFileDoesNotExist_ReturnsEnabled()
    {
        var settings = new FileWordCaptureSettings(SettingsPath);

        var enabled = settings.Load();

        Assert.True(enabled);
        Assert.False(File.Exists(SettingsPath));
    }

    [Theory]
    [InlineData(false, "0")]
    [InlineData(true, "1")]
    public void Save_CreatesDirectoryAndWritesExpectedValue(
        bool enabled,
        string expectedContent)
    {
        var settings = new FileWordCaptureSettings(SettingsPath);

        settings.Save(enabled);

        Assert.True(File.Exists(SettingsPath));
        Assert.Equal(expectedContent, File.ReadAllText(SettingsPath));
    }

    [Theory]
    [InlineData("0", false)]
    [InlineData("1", true)]
    [InlineData(" 0\r\n", false)]
    public void Load_ReadsExistingSetting(string content, bool expected)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(SettingsPath, content);

        var settings = new FileWordCaptureSettings(SettingsPath);

        var actual = settings.Load();

        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Save_NewInstanceReadsLatestValue()
    {
        var writer = new FileWordCaptureSettings(SettingsPath);

        writer.Save(false);

        var reader = new FileWordCaptureSettings(SettingsPath);
        Assert.False(reader.Load());

        writer.Save(true);

        Assert.True(reader.Load());
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
