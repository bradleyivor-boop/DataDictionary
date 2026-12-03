using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Catalogues;

/// <summary>
/// Classification level (F-05). The seed is a placeholder until Security supplies the NTT DATA scheme (V3, AC-P1-16);
/// <see cref="PlaceholderSeedNote"/> marks it so it cannot be mistaken for the real scheme.
/// </summary>
public class ClassificationLevel : Entity
{
    public const int NameMaxLength = 100;
    public const int DescriptionMaxLength = 500;
    public const string PlaceholderSeedNote = "PLACEHOLDER - replace with the NTT DATA scheme from Security before any non-synthetic data.";

    private ClassificationLevel()
    {
    }

    public string Name { get; private set; } = "";

    public int Rank { get; private set; }

    public string? Description { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static ClassificationLevel Create(string? name, int rank, string? description, CatalogueChange change)
    {
        var level = new ClassificationLevel();
        level.Update(name, rank, description, isActive: true, change);
        return level;
    }

    public void Update(string? name, int rank, string? description, bool isActive, CatalogueChange change)
    {
        change.Validate(approvalRequired: true);
        if (rank < 0)
        {
            throw new RuleViolationException("R-CAT-01", "Rank cannot be negative.");
        }

        Name = Text.Required(name, NameMaxLength, "R-CAT-01", "Classification name");
        Rank = rank;
        Description = Text.Optional(description, DescriptionMaxLength, "R-CAT-01", "Description");
        IsActive = isActive;
    }
}
