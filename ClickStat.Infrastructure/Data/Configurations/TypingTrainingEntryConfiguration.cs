using ClickStat.Infrastructure.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickStat.Infrastructure.Data.Configurations;

public sealed class TypingTrainingEntryConfiguration
    : IEntityTypeConfiguration<TypingTrainingEntry>
{
    public void Configure(EntityTypeBuilder<TypingTrainingEntry> builder)
    {
        builder.ToTable("TypingTrainingResults");

        builder.HasKey(entry => entry.Id);

        builder.Property(entry => entry.Id)
            .ValueGeneratedOnAdd();

        builder.Property(entry => entry.Language).IsRequired();
        builder.Property(entry => entry.CompletedAt).IsRequired();

        builder.HasIndex(entry => entry.Language)
            .HasDatabaseName("IX_TypingTrainingResults_Language");

        builder.HasIndex(entry => entry.CompletedAt)
            .HasDatabaseName("IX_TypingTrainingResults_CompletedAt");
    }
}