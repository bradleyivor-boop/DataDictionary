using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Catalogues;

public class GlossaryTerm : Entity
{
    public const int NameMaxLength = 200;
    public const int SynonymsMaxLength = 500;

    private GlossaryTerm()
    {
    }

    public string Name { get; private set; } = "";

    public string? Definition { get; private set; }

    public string? Synonyms { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static GlossaryTerm Create(string? name, string? definition, string? synonyms)
    {
        var term = new GlossaryTerm();
        term.Update(name, definition, synonyms, isActive: true);
        return term;
    }

    public void Update(string? name, string? definition, string? synonyms, bool isActive)
    {
        Name = Text.Required(name, NameMaxLength, "R-GLO-01", "Glossary term name");
        Definition = definition?.Trim();
        Synonyms = Text.Optional(synonyms, SynonymsMaxLength, "R-GLO-01", "Synonyms");
        IsActive = isActive;
    }
}
