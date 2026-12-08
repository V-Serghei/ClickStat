namespace ClickStat.Infrastructure.Data.Entities;

public sealed class GamepadButtonEntry
{
    public string DeviceId { get; set; } = "";
    public string ButtonName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int DeviceType { get; set; }
    public long Count { get; set; }
}