namespace ClickStat.Infrastructure.Data.Abstractions;

internal interface IWordCaptureSettings
{
    bool Load();
    void Save(bool enabled);
}
