using ClickStat.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickStat.Infrastructure.Data.Configurations;

public sealed class AchievementChallengeEntryConfiguration
    : IEntityTypeConfiguration<AchievementChallengeEntry>
{
    public void Configure(EntityTypeBuilder<AchievementChallengeEntry> builder)
    {
        builder.ToTable("AchievementChallenges");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id)
            .ValueGeneratedNever();

        builder.Property(entry => entry.StartedAt)
            .IsRequired();
    }
}