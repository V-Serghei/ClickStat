using ClickStat.Infrastructure.Data.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickStat.Infrastructure.Data.Configurations;

public sealed class WordStatisticsConfiguration
    : IEntityTypeConfiguration<WordStatistics>
{
    public void Configure(EntityTypeBuilder<WordStatistics> builder)
    {
        builder.ToTable("WordStatistics");

        builder.HasKey(word => new
        {
            word.Word,
            word.LanguageCode
        });

        builder.Property(word => word.LanguageCode)
            .HasDefaultValue("UND");

        builder.Property(word => word.Count)
            .HasDefaultValue(0);

        builder.Property(word => word.LastTyped)
            .HasDefaultValueSql("''");

        builder.Property(word => word.IsKnown)
            .HasDefaultValue(false);
    }
}