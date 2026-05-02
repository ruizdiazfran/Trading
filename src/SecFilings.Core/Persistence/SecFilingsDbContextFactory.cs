using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace SecFilings.Core.Persistence;

public sealed class SecFilingsDbContextFactory : IDesignTimeDbContextFactory<SecFilingsDbContext>
{
    public SecFilingsDbContext CreateDbContext(string[] args)
    {
        SecFilingsPaths.EnsureAppFolder();
        var options = new DbContextOptionsBuilder<SecFilingsDbContext>()
            .UseSqlite($"Data Source={SecFilingsPaths.GetDatabasePath()}")
            .Options;
        return new SecFilingsDbContext(options);
    }
}
