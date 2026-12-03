using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Catalogues;

public class DataDomain : Entity
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 1000;

    private DataDomain()
    {
    }

    public Guid? ParentDomainId { get; private set; }

    public string Name { get; private set; } = "";

    public string? Description { get; private set; }

    public bool IsActive { get; private set; } = true;

    /// <summary>The caller supplies the whole tree so R-DOM-01 (siblings, cycles, depth) is checked in one place.</summary>
    public static DataDomain Create(Guid? parentDomainId, string? name, string? description, CatalogueChange change, IReadOnlyCollection<DomainNode> existing)
    {
        var domain = new DataDomain();
        domain.Update(parentDomainId, name, description, isActive: true, change, existing);
        return domain;
    }

    public void Update(Guid? parentDomainId, string? name, string? description, bool isActive, CatalogueChange change, IReadOnlyCollection<DomainNode> existing)
    {
        change.Validate(approvalRequired: false);
        var cleanName = Text.Required(name, NameMaxLength, "R-DOM-01", "Domain name");
        DomainTree.EnsurePlacement(existing, Id, parentDomainId, cleanName);

        ParentDomainId = parentDomainId;
        Name = cleanName;
        Description = Text.Optional(description, DescriptionMaxLength, "R-DOM-01", "Description");
        IsActive = isActive;
    }
}
