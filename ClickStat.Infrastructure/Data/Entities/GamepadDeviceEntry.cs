namespace ClickStat.Infrastructure.Data.Entities;

public sealed class GamepadDeviceEntry
{
    public string DeviceId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int DeviceType { get; set; }
    public long TotalStickMoves { get; set; }
}