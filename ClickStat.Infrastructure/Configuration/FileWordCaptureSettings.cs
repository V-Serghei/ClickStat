using System.IO;
using ClickStat.Infrastructure.Data.Abstractions;
using ClickStat.Infrastructure.Diagnostics;

namespace ClickStat.Infrastructure.Configuration;

internal sealed class FileWordCaptureSettings : IWordCaptureSettings
{
    private readonly string _filePath;
    
    public FileWordCaptureSettings(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        _filePath = Path.GetFullPath(filePath);
    }
    
    public bool Load()
    {
        try
        {
            return !File.Exists(_filePath) || File.ReadAllText(_filePath).Trim() != "0";
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    public void Save(bool enabled)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            File.WriteAllText(_filePath, enabled ? "1" : "0");
        }
        catch (IOException ex)
        {
            LogSaveFailure(ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            LogSaveFailure(ex);
        }
    }
    
    private static void LogSaveFailure(Exception exception)
    {
        PerformanceLog.Record(
            "error",
            "words.settings.write." + exception.GetType().Name);
    }
}
