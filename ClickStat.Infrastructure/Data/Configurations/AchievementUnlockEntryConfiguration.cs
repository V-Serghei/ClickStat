using ClickStat.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickStat.Infrastructure.Data.Configurations;

public sealed class AchievementUnlockEntryConfiguration
    : IEntityTypeConfiguration<AchievementUnlockEntry>
{
    public void Configure(EntityTypeBuilder<AchievementUnlockEntry> builder)
    {
        builder.ToTable("AchievementUnlocks");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id)
            .ValueGeneratedNever();

        builder.Property(entry => entry.UnlockedAt)
            .IsRequired();
    }
}
