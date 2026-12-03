using DataDictionary.Domain.Catalogues;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DataDictionary.Infrastructure.Persistence;

internal sealed class PlatformConfiguration : IEntityTypeConfiguration<Platform>
{
    public void Configure(EntityTypeBuilder<Platform> b)
    {
        b.MapBase("Platforms");
        b.Property(e => e.Name).HasMaxLength(Platform.NameMaxLength).IsRequired();
        b.Property(e => e.Description).HasMaxLength(Platform.DescriptionMaxLength);
        b.UniqueAmongLive(nameof(Platform.Name));
    }
}

internal sealed class DataDomainConfiguration : IEntityTypeConfiguration<DataDomain>
{
    public void Configure(EntityTypeBuilder<DataDomain> b)
    {
        b.MapBase("DataDomains");
        b.Property(e => e.Name).HasMaxLength(DataDomain.NameMaxLength).IsRequired();
        b.Property(e => e.Description).HasMaxLength(DataDomain.DescriptionMaxLength);
        b.HasOne<DataDomain>().WithMany().HasForeignKey(e => e.ParentDomainId).OnDelete(DeleteBehavior.Restrict);
        b.UniqueAmongLive(nameof(DataDomain.ParentDomainId), nameof(DataDomain.Name));
    }
}

internal sealed class DataTypeConfiguration : IEntityTypeConfiguration<DataType>
{
    public void Configure(EntityTypeBuilder<DataType> b)
    {
        b.MapBase("DataTypes");
        b.Property(e => e.Name).HasMaxLength(DataType.NameMaxLength).IsRequired();
        b.AsCheckedText<LogicalType, DataType>(nameof(DataType.LogicalType), "DataTypes").IsRequired();
        b.Ignore(e => e.IsNumeric);
        b.HasOne<Platform>().WithMany().HasForeignKey(e => e.PlatformId).OnDelete(DeleteBehavior.Restrict);
        b.UniqueAmongLive(nameof(DataType.PlatformId), nameof(DataType.Name));
    }
}

internal sealed class ClassificationLevelConfiguration : IEntityTypeConfiguration<ClassificationLevel>
{
    public void Configure(EntityTypeBuilder<ClassificationLevel> b)
    {
        b.MapBase("ClassificationLevels");
        b.Property(e => e.Name).HasMaxLength(ClassificationLevel.NameMaxLength).IsRequired();
        b.Property(e => e.Description).HasMaxLength(ClassificationLevel.DescriptionMaxLength);
        b.ToTable("ClassificationLevels", t => t.HasCheckConstraint("CK_ClassificationLevels_Rank", "[Rank] >= 0"));
        b.UniqueAmongLive(nameof(ClassificationLevel.Name));
    }
}

internal sealed class RetentionScheduleConfiguration : IEntityTypeConfiguration<RetentionSchedule>
{
    public void Configure(EntityTypeBuilder<RetentionSchedule> b)
    {
        b.MapBase("RetentionSchedules");
        b.Property(e => e.Name).HasMaxLength(RetentionSchedule.NameMaxLength).IsRequired();
        b.Property(e => e.TriggerEvent).HasMaxLength(RetentionSchedule.TriggerMaxLength);
        b.Property(e => e.LegalBasis).HasMaxLength(RetentionSchedule.LegalBasisMaxLength);
        b.AsCheckedText<DisposalAction, RetentionSchedule>(nameof(RetentionSchedule.DisposalAction), "RetentionSchedules").IsRequired();
        b.ToTable("RetentionSchedules", t =>
        {
            t.HasCheckConstraint("CK_RetentionSchedules_Days", "[RetentionPeriodDays] IS NULL OR [RetentionPeriodDays] >= 0");
        });
        b.UniqueAmongLive(nameof(RetentionSchedule.Name));
    }
}

internal sealed class GlossaryTermConfiguration : IEntityTypeConfiguration<GlossaryTerm>
{
    public void Configure(EntityTypeBuilder<GlossaryTerm> b)
    {
        b.MapBase("GlossaryTerms");
        b.Property(e => e.Name).HasMaxLength(GlossaryTerm.NameMaxLength).IsRequired();
        b.Property(e => e.Synonyms).HasMaxLength(GlossaryTerm.SynonymsMaxLength);
        b.UniqueAmongLive(nameof(GlossaryTerm.Name));
    }
}
