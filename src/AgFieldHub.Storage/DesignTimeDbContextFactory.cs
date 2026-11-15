using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AgFieldHub.Storage;

/// <summary>Lets the EF Core tools create migrations (<c>dotnet ef migrations add</c>). Not used by the program.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AgFieldHubDbContext>
{
    public AgFieldHubDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<AgFieldHubDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
