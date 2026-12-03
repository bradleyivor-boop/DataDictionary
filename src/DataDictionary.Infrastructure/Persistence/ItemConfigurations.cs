using DataDictionary.Domain.Catalogues;
using DataDictionary.Domain.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DataDictionary.Infrastructure.Persistence;

internal sealed class DictionaryItemConfiguration : IEntityTypeConfiguration<DictionaryItem>
{
    public void Configure(EntityTypeBuilder<DictionaryItem> b)
    {
        b.MapBase("DictionaryItems");
        b.Property(e => e.FieldName).HasMaxLength(ItemRules.FieldNameMaxLength).IsRequired();
        b.AsCheckedText<LifecycleStatus, DictionaryItem>(nameof(DictionaryItem.LifecycleStatus), "DictionaryItems").IsRequired();
        b.Property(e => e.LastReviewedOn).HasColumnType("date");
        b.HasOne<DictionaryObject>().WithMany().HasForeignKey(e => e.ObjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(e => e.Revisions).WithOne().HasForeignKey(r => r.ItemId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(e => e.Revisions).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Ignore(e => e.WorkingRevision);
        b.Ignore(e => e.CurrentRevision);

        // R-ITEM-02: one field name per object among live items, case-insensitive through the collation.
        b.UniqueAmongLive(nameof(DictionaryItem.ObjectId), nameof(DictionaryItem.FieldName));
    }
}

internal sealed class DictionaryItemRevisionConfiguration : IEntityTypeConfiguration<DictionaryItemRevision>
{
    public void Configure(EntityTypeBuilder<DictionaryItemRevision> b)
    {
        b.MapBase("DictionaryItemRevisions");
        const string table = "DictionaryItemRevisions";

        b.AsCheckedText<RevisionState, DictionaryItemRevision>(nameof(DictionaryItemRevision.State), table).IsRequired();
        b.AsCheckedText<Requirement, DictionaryItemRevision>(nameof(DictionaryItemRevision.Requirement), table).IsRequired();
        b.AsCheckedText<PatternDialect, DictionaryItemRevision>(nameof(DictionaryItemRevision.PatternDialect), table).IsRequired();
        b.AsCheckedText<ProtectionTreatment, DictionaryItemRevision>(nameof(DictionaryItemRevision.ProtectionTreatment), table).IsRequired();
        b.AsCheckedText<PiiCategory, DictionaryItemRevision>(nameof(DictionaryItemRevision.PiiCategory), table).IsRequired();
        b.AsCheckedText<SpecialCategory, DictionaryItemRevision>(nameof(DictionaryItemRevision.SpecialCategory), table).HasMaxLength(40).IsRequired();

        b.Property(e => e.ChangeSummary).HasMaxLength(1000);
        b.Property(e => e.ApprovedBy).HasMaxLength(256);
        b.Property(e => e.ApprovedUtc).HasColumnType("datetime2(3)");
        b.Property(e => e.SupersededUtc).HasColumnType("datetime2(3)");
        b.Property(e => e.FieldLabel).HasMaxLength(200).IsRequired();
        b.Property(e => e.CanonicalName).HasMaxLength(256);
        b.Property(e => e.ObjectTabOrSection).HasMaxLength(200);
        b.Property(e => e.UnmappedTypeText).HasMaxLength(200);
        b.Property(e => e.IsoDefinitionFieldType).HasMaxLength(200);
        b.Property(e => e.MinValue).HasMaxLength(200);
        b.Property(e => e.MaxValue).HasMaxLength(200);
        b.Property(e => e.UnitOfMeasure).HasMaxLength(50);
        b.Property(e => e.DefaultFormatting).HasMaxLength(200);
        b.Property(e => e.ExampleValue).HasMaxLength(500);
        b.Property(e => e.SpecialCategoryApprovalRef).HasMaxLength(100);
        b.Property(e => e.MaskingRule).HasMaxLength(200);
        b.Property(e => e.VersionLabel).HasMaxLength(50);
        b.Property(e => e.EffectiveFrom).HasColumnType("date");
        b.Ignore(e => e.IsSpecialCategory);

        b.HasOne<DataType>().WithMany().HasForeignKey(e => e.DataTypeId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ClassificationLevel>().WithMany().HasForeignKey(e => e.ClassificationId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<RetentionSchedule>().WithMany().HasForeignKey(e => e.RetentionScheduleId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<GlossaryTerm>().WithMany().HasForeignKey(e => e.GlossaryTermId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Platform>().WithMany().HasForeignKey(e => e.PlatformId).OnDelete(DeleteBehavior.Restrict);

        b.ToTable(table, t =>
        {
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Number", "[RevisionNumber] >= 1");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Type", "[DataTypeId] IS NOT NULL OR [UnmappedTypeText] IS NOT NULL");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Length", "[FieldLength] IS NULL OR [FieldLength] >= 1");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Precision", "[Precision] IS NULL OR [Precision] BETWEEN 1 AND 38");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Scale", "[DecimalSpaces] IS NULL OR ([Precision] IS NOT NULL AND [DecimalSpaces] BETWEEN 0 AND [Precision])");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Occurs", "[MinOccurs] >= 0 AND ([MaxOccurs] IS NULL OR [MaxOccurs] >= CASE WHEN [MinOccurs] > 1 THEN [MinOccurs] ELSE 1 END)");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Pii", "[ContainsPii] = 1 OR ([PiiCategory] = 'None' AND [SpecialCategory] = 'None')");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_PiiCategory", "[ContainsPii] = 0 OR [PiiCategory] <> 'None' OR [SpecialCategory] <> 'None'");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Special", "[SpecialCategory] = 'None' OR [ContainsPii] = 1");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_ExternalId", "[ExternalIdentifier] = 1 OR [ExternalIdUnique] = 0");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Review", "[ReviewFrequencyMonths] IS NULL OR [ReviewFrequencyMonths] BETWEEN 1 AND 60");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Masking", "([ContainsPii] = 0 AND [ProtectionTreatment] = 'None') OR [MaskingRule] IS NOT NULL");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Mandatory", "[Requirement] <> 'Mandatory' OR ([IsNullable] = 0 AND [MinOccurs] >= 1)");
            t.HasCheckConstraint("CK_DictionaryItemRevisions_Suppressed", "[Requirement] <> 'Suppressed' OR ([IsNullable] = 1 AND [MinOccurs] = 0)");
        });

        b.HasIndex([nameof(DictionaryItemRevision.ItemId), nameof(DictionaryItemRevision.RevisionNumber)]).IsUnique().HasFilter("[IsDeleted] = 0");
        b.HasIndex([nameof(DictionaryItemRevision.ItemId)], "UX_DictionaryItemRevisions_Working").IsUnique()
            .HasFilter("[IsDeleted] = 0 AND [State] IN ('Draft', 'Proposed')");
        b.HasIndex([nameof(DictionaryItemRevision.ItemId)], "UX_DictionaryItemRevisions_Current").IsUnique()
            .HasFilter("[IsDeleted] = 0 AND [State] = 'Approved'");
        // Covering index for the field list: the list reads these columns for every field it shows or sorts, so reading them from the
        // index avoids a lookup per row (found by the 100,000-field performance check).
        b.HasIndex([nameof(DictionaryItemRevision.ItemId)], "IX_DictionaryItemRevisions_List")
            .IncludeProperties(nameof(DictionaryItemRevision.State), nameof(DictionaryItemRevision.FieldLabel), nameof(DictionaryItemRevision.DataTypeId),
                nameof(DictionaryItemRevision.ClassificationId), nameof(DictionaryItemRevision.GlossaryTermId), nameof(DictionaryItemRevision.RetentionScheduleId),
                nameof(DictionaryItemRevision.Requirement), nameof(DictionaryItemRevision.ContainsPii), nameof(DictionaryItemRevision.SpecialCategory),
                nameof(DictionaryItemRevision.IsCriticalDataElement), nameof(DictionaryItemRevision.RevisionNumber))
            .HasFilter("[IsDeleted] = 0");
        b.HasIndex(nameof(DictionaryItemRevision.DataTypeId));
        b.HasIndex(nameof(DictionaryItemRevision.ClassificationId));
    }
}
