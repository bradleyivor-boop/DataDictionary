namespace DataDictionary.Application.Objects;

/// <summary>"Parent contains child under this role." RowVersion guards edits like every other record.</summary>
public sealed class CompositionEntry
{
    public Guid Id { get; set; }

    public Guid ParentObjectId { get; set; }

    public string? ParentName { get; set; }

    public Guid ChildObjectId { get; set; }

    public string? ChildName { get; set; }

    public string RoleName { get; set; } = "";

    public int MinOccurs { get; set; }

    /// <summary>Empty means unbounded.</summary>
    public int? MaxOccurs { get; set; } = 1;

    public string? RowVersion { get; set; }
}

/// <summary>Everything about how one object connects to others: what it contains and what contains it.</summary>
public sealed class ObjectRelations
{
    public List<CompositionEntry> Contains { get; set; } = [];

    public List<CompositionEntry> UsedBy { get; set; } = [];

    /// <summary>True when the object is Active with a Draft revision, so its structure can change (R-COMP-06).</summary>
    public bool CanEditStructure { get; set; }
}

/// <summary>One field in an object's canonical list: its own fields plus those of the objects it contains.</summary>
public sealed record CanonicalField(
    string Path,
    Guid ObjectId,
    string ObjectName,
    bool ObjectIsRetired,
    Guid ItemId,
    string FieldName,
    string? FieldLabel,
    string? DataTypeName,
    string? ClassificationName,
    string Requirement,
    bool ContainsPii,
    bool IsSpecialCategory)
{
    /// <summary>True for the object's own fields, false for fields that come from a contained object.</summary>
    public bool IsOwn => Path.Length == 0;
}

/// <summary>One field shown under an object in the tree.</summary>
public sealed record TreeField(Guid ItemId, string FieldName, string? FieldLabel, bool ContainsPii, bool IsSpecialCategory, string RevisionState);

/// <summary>An object in the tree: its own fields and the objects it contains (each with their own fields), to a depth of 10.</summary>
public sealed class ObjectTreeNode
{
    public Guid ObjectId { get; set; }

    public string ObjectName { get; set; } = "";

    /// <summary>How the parent refers to this object (null for the root).</summary>
    public string? Role { get; set; }

    public int MinOccurs { get; set; }

    public int? MaxOccurs { get; set; }

    public bool IsRetired { get; set; }

    public string Path { get; set; } = "";

    public List<TreeField> Fields { get; set; } = [];

    public List<ObjectTreeNode> Children { get; set; } = [];
}
