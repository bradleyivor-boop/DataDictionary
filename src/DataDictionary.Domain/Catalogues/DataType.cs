using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Catalogues;

/// <summary>A catalogue data type; a null platform means a logical (global) type (plan.md section 3.1).</summary>
public class DataType : Entity
{
    public const int NameMaxLength = 100;

    private DataType()
    {
    }

    public Guid? PlatformId { get; private set; }

    public string Name { get; private set; } = "";

    public LogicalType LogicalType { get; private set; }

    public bool HasLength { get; private set; }

    public bool HasPrecisionScale { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>Numeric types accept min, max and unit of measure (R-ITEM-13).</summary>
    public bool IsNumeric => LogicalType is LogicalType.Integer or LogicalType.Decimal;

    public static DataType Create(Guid? platformId, string? name, LogicalType logicalType, bool hasLength, bool hasPrecisionScale, CatalogueChange change)
    {
        var dataType = new DataType();
        dataType.Update(platformId, name, logicalType, hasLength, hasPrecisionScale, isActive: true, change);
        return dataType;
    }

    public void Update(Guid? platformId, string? name, LogicalType logicalType, bool hasLength, bool hasPrecisionScale, bool isActive, CatalogueChange change)
    {
        change.Validate(approvalRequired: false);
        if (!Enum.IsDefined(logicalType))
        {
            throw new RuleViolationException("R-CAT-01", "Logical type is not one of the allowed values.");
        }

        PlatformId = platformId;
        Name = Text.Required(name, NameMaxLength, "R-CAT-01", "Data type name");
        LogicalType = logicalType;
        HasLength = hasLength;
        HasPrecisionScale = hasPrecisionScale;
        IsActive = isActive;
    }
}
