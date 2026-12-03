using Microsoft.EntityFrameworkCore;

namespace DataDictionary.Infrastructure.Persistence;

public class DataDictionaryDbContext(DbContextOptions<DataDictionaryDbContext> options) : DbContext(options)
{
    public const string Collation = "Latin1_General_100_CI_AS_SC";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseCollation(Collation);
    }
}
