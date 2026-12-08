namespace ClickStat.Infrastructure.Data.Entities;

public sealed class CursorHeatmapEntry
{
    public string LayoutKey { get; set; } = "";
    public int CellId { get; set; }
    public long Seconds { get; set; }
    public long Visits { get; set; }
}