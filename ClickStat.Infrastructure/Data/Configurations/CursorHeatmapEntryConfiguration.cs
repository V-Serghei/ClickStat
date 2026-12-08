using ClickStat.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickStat.Infrastructure.Data.Configurations;

public sealed class CursorHeatmapEntryConfiguration
    : IEntityTypeConfiguration<CursorHeatmapEntry>
{
    public void Configure(EntityTypeBuilder<CursorHeatmapEntry> builder)
    {
        builder.ToTable("CursorHeatmapCells");

        builder.HasKey(entry => new
        {
            entry.LayoutKey,
            entry.CellId
        });

        builder.Property(entry => entry.LayoutKey)
            .IsRequired();

        builder.Property(entry => entry.Seconds)
            .HasDefaultValue(0L);

        builder.Property(entry => entry.Visits)
            .HasDefaultValue(0L);
    }
}