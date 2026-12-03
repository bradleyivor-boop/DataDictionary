using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Catalogues;

public class Platform : Entity
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 1000;

    private Platform()
    {
    }

    public string Name { get; private set; } = "";

    public string? Description { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static Platform Create(string? name, string? description)
    {
        var platform = new Platform();
        platform.Update(name, description, isActive: true);
        return platform;
    }

    public void Update(string? name, string? description, bool isActive)
    {
        Name = Text.Required(name, NameMaxLength, "R-CAT-01", "Platform name");
        Description = Text.Optional(description, DescriptionMaxLength, "R-CAT-01", "Description");
        IsActive = isActive;
    }
}
