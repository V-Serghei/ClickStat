using ClickStat.Infrastructure.Data.Model;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClickStat.Infrastructure.Data.Configurations;

public sealed class InputTemplateConfiguration
    : IEntityTypeConfiguration<InputTemplate>
{
    public void Configure(EntityTypeBuilder<InputTemplate> builder)
    {
        builder.ToTable("InputTemplates");

        builder.HasKey(template => template.Id);

        builder.HasIndex(template => template.CreatedAt)
            .HasDatabaseName("IX_InputTemplates_CreatedAt");
    }
}