using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Dictionary;

/// <summary>"The parent object contains the child object" with a role name and how many may occur (plan.md section 3.2, R-COMP).</summary>
public class ObjectComposition : Entity
{
    public const int RoleNameMaxLength = 200;

    private ObjectComposition()
    {
    }

    public Guid ParentObjectId { get; private set; }

    public Guid ChildObjectId { get; private set; }

    public string RoleName { get; private set; } = "";

    public int MinOccurs { get; private set; }

    public int? MaxOccurs { get; private set; } = 1;

    /// <param name="existing">Every link already in the system, so uniqueness of the role is checked among this parent's links.</param>
    public static ObjectComposition Create(Guid parentId, Guid childId, string? roleName, int minOccurs, int? maxOccurs, IEnumerable<CompositionEdge> existing)
    {
        if (parentId == childId)
        {
            throw new RuleViolationException("R-COMP-01", "An object cannot contain itself.");
        }

        var composition = new ObjectComposition { ParentObjectId = parentId, ChildObjectId = childId };
        composition.Apply(roleName, minOccurs, maxOccurs, existing.Where(e => e.ParentObjectId == parentId));
        return composition;
    }

    /// <summary>Changes role and occurrences; the cycle check is not needed because parent and child do not change.</summary>
    public void Update(string? roleName, int minOccurs, int? maxOccurs, IEnumerable<CompositionEdge> siblings, string? selfRole = null)
    {
        var own = selfRole ?? RoleName;
        Apply(roleName, minOccurs, maxOccurs,
            siblings.Where(e => e.ParentObjectId == ParentObjectId
                                && !(e.ChildObjectId == ChildObjectId && string.Equals(e.RoleName, own, StringComparison.OrdinalIgnoreCase))));
    }

    private void Apply(string? roleName, int minOccurs, int? maxOccurs, IEnumerable<CompositionEdge> otherLinksOfThisParent)
    {
        var role = Text.Required(roleName, RoleNameMaxLength, "R-COMP-03", "Role name");
        if (otherLinksOfThisParent.Any(e => string.Equals(e.RoleName, role, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RuleViolationException("R-COMP-03", $"The parent already contains something under the role '{role}'.");
        }

        if (minOccurs < 0 || (maxOccurs is { } max && max < Math.Max(minOccurs, 1)))
        {
            throw new RuleViolationException("R-COMP-04", "Minimum cannot be negative, and maximum must be unbounded or at least the minimum and at least 1.");
        }

        RoleName = role;
        MinOccurs = minOccurs;
        MaxOccurs = maxOccurs;
    }
}
