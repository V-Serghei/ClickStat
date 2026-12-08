using ClickStat.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickStat.Infrastructure.Data.Configurations;

public sealed class GamepadButtonEntryConfiguration
    : IEntityTypeConfiguration<GamepadButtonEntry>
{
    public void Configure(EntityTypeBuilder<GamepadButtonEntry> builder)
    {
        builder.ToTable("GamepadButtonStatistics");

        builder.HasKey(entry => new
        {
            entry.DeviceId,
            entry.ButtonName
        });

        builder.Property(entry => entry.DeviceId).IsRequired();
        builder.Property(entry => entry.ButtonName).IsRequired();
        builder.Property(entry => entry.DisplayName).IsRequired();
        builder.Property(entry => entry.Count).HasDefaultValue(0L);
    }
}