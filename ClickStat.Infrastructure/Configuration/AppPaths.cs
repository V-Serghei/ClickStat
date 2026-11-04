using System.IO;

namespace ClickStat.Infrastructure.Configuration;

public sealed class AppPaths
{
    public string DataDirectory { get; }
    public string ApplicationDirectory { get; }

    public string DatabasePath =>
        Path.Combine(DataDirectory, "key_statistics.db");

    public string WordCaptureSettingsPath =>
        Path.Combine(DataDirectory, "word-capture.txt");

    public string WordExclusionsDirectory =>
        Path.Combine(ApplicationDirectory, "word-exclusions");

    public string BackupDirectory =>
        Path.Combine(DataDirectory, "backups");

    public AppPaths(
        string dataDirectory,
        string applicationDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationDirectory);

        DataDirectory = Path.GetFullPath(dataDirectory);
        ApplicationDirectory = Path.GetFullPath(applicationDirectory);
    }

    public static AppPaths CreateDefault()
    {
        return new AppPaths(
            Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.MyDocuments),
                "KeyClick"),
            AppContext.BaseDirectory);
    }
}