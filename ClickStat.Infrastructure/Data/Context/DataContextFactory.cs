using Microsoft.EntityFrameworkCore.Design;

namespace ClickStat.Infrastructure.Data.Context;

public sealed class DataContextFactory
    : IDesignTimeDbContextFactory<DataContext>
{
    public DataContext CreateDbContext(string[] args)
    {
        // Use an in-memory database for design-time model generation.
        return new DataContext(":memory:");
    }
}