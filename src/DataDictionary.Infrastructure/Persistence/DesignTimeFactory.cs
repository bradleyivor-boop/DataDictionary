using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DataDictionary.Infrastructure.Persistence;

/// <summary>Used only by `dotnet ef` to build the model; the connection is never opened when adding a migration.</summary>
internal sealed class DesignTimeFactory : IDesignTimeDbContextFactory<DataDictionaryDbContext>
{
    public DataDictionaryDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<DataDictionaryDbContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=DataDictionary_Design;Trusted_Connection=True;TrustServerCertificate=True")
            .Options);
}
