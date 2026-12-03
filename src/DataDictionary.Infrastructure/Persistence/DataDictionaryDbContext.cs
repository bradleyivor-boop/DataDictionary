using DataDictionary.Domain.Catalogues;
using DataDictionary.Domain.Dictionary;
using Microsoft.EntityFrameworkCore;

namespace DataDictionary.Infrastructure.Persistence;

public class DataDictionaryDbContext(DbContextOptions<DataDictionaryDbContext> options) : DbContext(options)
{
    public const string Collation = "Latin1_General_100_CI_AS_SC";

    public DbSet<Platform> Platforms => Set<Platform>();

    public DbSet<DataDomain> DataDomains => Set<DataDomain>();

    public DbSet<DataType> DataTypes => Set<DataType>();

    public DbSet<ClassificationLevel> ClassificationLevels => Set<ClassificationLevel>();

    public DbSet<RetentionSchedule> RetentionSchedules => Set<RetentionSchedule>();

    public DbSet<GlossaryTerm> GlossaryTerms => Set<GlossaryTerm>();

    public DbSet<DictionaryObject> DictionaryObjects => Set<DictionaryObject>();

    public DbSet<DictionaryObjectRevision> DictionaryObjectRevisions => Set<DictionaryObjectRevision>();

    public DbSet<ObjectOwnership> ObjectOwnerships => Set<ObjectOwnership>();

    public DbSet<ObjectComposition> ObjectCompositions => Set<ObjectComposition>();

    public DbSet<DictionaryItem> DictionaryItems => Set<DictionaryItem>();

    public DbSet<DictionaryItemRevision> DictionaryItemRevisions => Set<DictionaryItemRevision>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.UseCollation(Collation);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(DataDictionaryDbContext).Assembly);
    }
}
