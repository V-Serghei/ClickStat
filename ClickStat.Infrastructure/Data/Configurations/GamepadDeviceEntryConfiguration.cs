using ClickStat.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickStat.Infrastructure.Data.Configurations;

public sealed class GamepadDeviceEntryConfiguration
    : IEntityTypeConfiguration<GamepadDeviceEntry>
{
    public void Configure(EntityTypeBuilder<GamepadDeviceEntry> builder)
    {
        builder.ToTable("GamepadDeviceStatistics");

        builder.HasKey(entry => entry.DeviceId);

        builder.Property(entry => entry.DeviceId)
            .ValueGeneratedNever();

        builder.Property(entry => entry.DisplayName).IsRequired();

        builder.Property(entry => entry.TotalStickMoves)
            .HasDefaultValue(0L);
    }
}