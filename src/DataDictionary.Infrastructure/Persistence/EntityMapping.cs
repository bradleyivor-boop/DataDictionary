using DataDictionary.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DataDictionary.Infrastructure.Persistence;

internal static class EntityMapping
{
    /// <summary>Conventions for every table (plan.md section 3): sequential Guid key, audit stamps, soft delete, row version.</summary>
    public static EntityTypeBuilder<T> MapBase<T>(this EntityTypeBuilder<T> builder, string table) where T : Entity
    {
        builder.ToTable(table);
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedOnAdd();
        builder.Property(e => e.CreatedUtc).HasColumnType("datetime2(3)");
        builder.Property(e => e.ModifiedUtc).HasColumnType("datetime2(3)");
        builder.Property(e => e.CreatedBy).HasMaxLength(256);
        builder.Property(e => e.ModifiedBy).HasMaxLength(256);
        builder.Property(e => e.IsDeleted).HasDefaultValue(false);
        builder.Property(e => e.RowVersion).IsRowVersion();
        builder.HasQueryFilter(e => !e.IsDeleted);
        return builder;
    }

    /// <summary>Unique among non-deleted rows (plan.md section 3 conventions).</summary>
    public static IndexBuilder<T> UniqueAmongLive<T>(this EntityTypeBuilder<T> builder, params string[] properties) where T : Entity =>
        builder.HasIndex(properties).IsUnique().HasFilter("[IsDeleted] = 0");

    /// <summary>Stores an enum as nvarchar with a CHECK constraint listing the allowed values.</summary>
    public static PropertyBuilder<TEnum> AsCheckedText<TEnum, TEntity>(this EntityTypeBuilder<TEntity> builder, string column, string table)
        where TEnum : struct, Enum
        where TEntity : Entity
    {
        var values = string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"));
        builder.ToTable(table, t => t.HasCheckConstraint($"CK_{table}_{column}", $"[{column}] IN ({values})"));
        return builder.Property<TEnum>(column).HasConversion<string>().HasMaxLength(30);
    }
}
