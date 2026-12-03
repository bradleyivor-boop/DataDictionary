using DataDictionary.Domain.Catalogues;
using DataDictionary.Domain.Dictionary;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DataDictionary.Infrastructure.Persistence;

internal sealed class DictionaryObjectConfiguration : IEntityTypeConfiguration<DictionaryObject>
{
    public void Configure(EntityTypeBuilder<DictionaryObject> b)
    {
        b.MapBase("DictionaryObjects");
        b.Property(e => e.Name).HasMaxLength(DictionaryObject.NameMaxLength).IsRequired();
        b.AsCheckedText<LifecycleStatus, DictionaryObject>(nameof(DictionaryObject.LifecycleStatus), "DictionaryObjects").IsRequired();
        b.Property(e => e.LastReviewedOn).HasColumnType("date");
        b.HasOne<DataDomain>().WithMany().HasForeignKey(e => e.DomainId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(e => e.Revisions).WithOne().HasForeignKey(r => r.ObjectId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(e => e.Owners).WithOne().HasForeignKey(o => o.ObjectId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(e => e.Revisions).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Navigation(e => e.Owners).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Ignore(e => e.WorkingRevision);
        b.Ignore(e => e.CurrentRevision);
        b.UniqueAmongLive(nameof(DictionaryObject.Name));
        b.HasIndex(nameof(DictionaryObject.DomainId));
    }
}

internal sealed class DictionaryObjectRevisionConfiguration : IEntityTypeConfiguration<DictionaryObjectRevision>
{
    public void Configure(EntityTypeBuilder<DictionaryObjectRevision> b)
    {
        b.MapBase("DictionaryObjectRevisions");
        b.AsCheckedText<ObjectType, DictionaryObjectRevision>(nameof(DictionaryObjectRevision.ObjectType), "DictionaryObjectRevisions").IsRequired();
        b.AsCheckedText<RevisionState, DictionaryObjectRevision>(nameof(DictionaryObjectRevision.State), "DictionaryObjectRevisions").IsRequired();
        b.Property(e => e.VersionLabel).HasMaxLength(DictionaryObjectRevision.VersionLabelMaxLength);
        b.Property(e => e.ChangeSummary).HasMaxLength(DictionaryObjectRevision.ChangeSummaryMaxLength);
        b.Property(e => e.SystemOfRecord).HasMaxLength(DictionaryObjectRevision.SystemOfRecordMaxLength);
        b.Property(e => e.ApprovedBy).HasMaxLength(256);
        b.Property(e => e.ApprovedUtc).HasColumnType("datetime2(3)");
        b.Property(e => e.SupersededUtc).HasColumnType("datetime2(3)");
        b.HasOne<Platform>().WithMany().HasForeignKey(e => e.GoldenRecordPlatformId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<RetentionSchedule>().WithMany().HasForeignKey(e => e.RetentionScheduleId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("DictionaryObjectRevisions", t =>
        {
            t.HasCheckConstraint("CK_DictionaryObjectRevisions_Number", "[RevisionNumber] >= 1");
            t.HasCheckConstraint("CK_DictionaryObjectRevisions_Review", "[ReviewFrequencyMonths] IS NULL OR [ReviewFrequencyMonths] BETWEEN 1 AND 60");
        });
        b.HasIndex(nameof(DictionaryObjectRevision.ObjectId), nameof(DictionaryObjectRevision.RevisionNumber)).IsUnique().HasFilter("[IsDeleted] = 0");

        // IT-DB-06 (R-LIFE-07): at most one working revision and one current revision per object.
        b.HasIndex([nameof(DictionaryObjectRevision.ObjectId)], "UX_DictionaryObjectRevisions_Working").IsUnique()
            .HasFilter("[IsDeleted] = 0 AND [State] IN ('Draft', 'Proposed')");
        b.HasIndex([nameof(DictionaryObjectRevision.ObjectId)], "UX_DictionaryObjectRevisions_Current").IsUnique()
            .HasFilter("[IsDeleted] = 0 AND [State] = 'Approved'");
    }
}

internal sealed class ObjectOwnershipConfiguration : IEntityTypeConfiguration<ObjectOwnership>
{
    public void Configure(EntityTypeBuilder<ObjectOwnership> b)
    {
        b.MapBase("ObjectOwnerships");
        b.AsCheckedText<OwnerRole, ObjectOwnership>(nameof(ObjectOwnership.Role), "ObjectOwnerships").IsRequired();
        b.AsCheckedText<PrincipalType, ObjectOwnership>(nameof(ObjectOwnership.PrincipalType), "ObjectOwnerships").IsRequired();
        b.Property(e => e.PrincipalId).HasMaxLength(ObjectOwnership.PrincipalIdMaxLength);
        b.Property(e => e.DisplayName).HasMaxLength(ObjectOwnership.DisplayNameMaxLength);
        b.Property(e => e.Email).HasMaxLength(ObjectOwnership.EmailMaxLength);
        b.Ignore("IdentityKey");
        b.ToTable("ObjectOwnerships", t => t.HasCheckConstraint("CK_ObjectOwnerships_Principal",
            "([PrincipalType] = 'External' AND [Email] IS NOT NULL AND [DisplayName] IS NOT NULL) OR ([PrincipalType] <> 'External' AND [PrincipalId] IS NOT NULL)"));
        b.HasIndex(nameof(ObjectOwnership.ObjectId), nameof(ObjectOwnership.Role), nameof(ObjectOwnership.PrincipalType),
                nameof(ObjectOwnership.PrincipalId), nameof(ObjectOwnership.Email))
            .IsUnique().HasFilter("[IsDeleted] = 0");
    }
}

internal sealed class ObjectCompositionConfiguration : IEntityTypeConfiguration<ObjectComposition>
{
    public void Configure(EntityTypeBuilder<ObjectComposition> b)
    {
        b.MapBase("ObjectCompositions");
        b.Property(e => e.RoleName).HasMaxLength(ObjectComposition.RoleNameMaxLength).IsRequired();
        b.HasOne<DictionaryObject>().WithMany().HasForeignKey(e => e.ParentObjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DictionaryObject>().WithMany().HasForeignKey(e => e.ChildObjectId).OnDelete(DeleteBehavior.Restrict);
        b.ToTable("ObjectCompositions", t =>
        {
            t.HasCheckConstraint("CK_ObjectCompositions_Different", "[ParentObjectId] <> [ChildObjectId]");
            t.HasCheckConstraint("CK_ObjectCompositions_Occurs", "[MinOccurs] >= 0 AND ([MaxOccurs] IS NULL OR [MaxOccurs] >= CASE WHEN [MinOccurs] > 1 THEN [MinOccurs] ELSE 1 END)");
        });

        // R-COMP-03: a role name is unique within its parent.
        b.UniqueAmongLive(nameof(ObjectComposition.ParentObjectId), nameof(ObjectComposition.RoleName));
        b.HasIndex(nameof(ObjectComposition.ChildObjectId));
    }
}
