using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Catalogues;

/// <summary>R-CAT-01: every catalogue change carries a note; classification and retention changes also carry a Security or Privacy approval reference.</summary>
public sealed record CatalogueChange(string ChangeNote, string? ApprovalReference = null)
{
    public const int NoteMaxLength = 500;
    public const int ApprovalMaxLength = 100;

    internal void Validate(bool approvalRequired)
    {
        Text.Required(ChangeNote, NoteMaxLength, "R-CAT-01", "Change note");
        if (approvalRequired)
        {
            Text.Required(ApprovalReference, ApprovalMaxLength, "R-CAT-01", "Approval reference");
        }
    }
}
