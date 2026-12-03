using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Dictionary;

/// <summary>The stable header of a field in an object's dictionary (plan.md section 3.2); content lives in revisions.</summary>
public class DictionaryItem : Entity
{
    private readonly List<DictionaryItemRevision> _revisions = [];

    private DictionaryItem()
    {
    }

    public Guid ObjectId { get; private set; }

    public string FieldName { get; private set; } = "";

    public LifecycleStatus LifecycleStatus { get; private set; } = LifecycleStatus.Active;

    public DateOnly? LastReviewedOn { get; private set; }

    public IReadOnlyList<DictionaryItemRevision> Revisions => _revisions;

    public DictionaryItemRevision? WorkingRevision =>
        _revisions.SingleOrDefault(r => r.State is RevisionState.Draft or RevisionState.Proposed);

    public DictionaryItemRevision? CurrentRevision => _revisions.SingleOrDefault(r => r.State == RevisionState.Approved);

    /// <summary>R-ITEM-04: a new item is revision 1, Draft, with the documented defaults. Throws the first rule error.</summary>
    public static DictionaryItem Create(Guid objectId, string? fieldName, ItemContent content, ItemContext context)
    {
        if (objectId == Guid.Empty)
        {
            throw new RuleViolationException("R-ITEM-01", "An item must belong to an object.");
        }

        var item = new DictionaryItem { ObjectId = objectId, FieldName = ValidName(fieldName, "R-ITEM-01") };
        item._revisions.Add(new DictionaryItemRevision(1, ItemRules.Evaluate(content, context)));
        return item;
    }

    /// <summary>R-ITEM-02: renaming is a command that re-checks the other names in the object (case-insensitive).</summary>
    public void Rename(string? name, IEnumerable<string> otherNamesInObject, string? selfName = null)
    {
        var clean = ValidName(name, "R-ITEM-01");
        EnsureNameFree(clean, otherNamesInObject.Where(n => !string.Equals(n, selfName, StringComparison.OrdinalIgnoreCase)), "R-ITEM-02");
        FieldName = clean;
    }

    /// <summary>R-ITEM-16: moving to another object re-checks the name there.</summary>
    public void MoveTo(Guid targetObjectId, IEnumerable<string> namesInTarget)
    {
        if (targetObjectId == Guid.Empty)
        {
            throw new RuleViolationException("R-ITEM-16", "The target object is required.");
        }

        EnsureNameFree(FieldName, namesInTarget, "R-ITEM-16");
        ObjectId = targetObjectId;
    }

    public void SetLifecycleStatus(LifecycleStatus status)
    {
        if (!Enum.IsDefined(status))
        {
            throw new RuleViolationException("R-LIFE-01", "Lifecycle status is not one of the allowed values.");
        }

        LifecycleStatus = status;
    }

    /// <summary>R-ITEM-17, R-LIFE-02: content changes only on a Draft working revision of an Active item.</summary>
    public void UpdateDraft(ItemContent content, ItemContext context)
    {
        if (LifecycleStatus != LifecycleStatus.Active)
        {
            throw new RuleViolationException("R-LIFE-02", $"A {LifecycleStatus.ToString().ToLowerInvariant()} item cannot be edited; reinstate it first.");
        }

        if (WorkingRevision is not { State: RevisionState.Draft } working)
        {
            throw new RuleViolationException("R-ITEM-17", "Only a Draft revision can be edited; start a new revision to change approved content.");
        }

        working.Apply(ItemRules.Evaluate(content, context));
    }

    /// <summary>The rule findings for content without applying it, so the form can show them as the user types.</summary>
    public static ItemEvaluation Preview(ItemContent content, ItemContext context) => ItemRules.Evaluate(content, context);

    public void SetLastReviewed(DateOnly reviewedOn, DateOnly today)
    {
        if (reviewedOn > today)
        {
            throw new RuleViolationException("R-ITEM-14", "The last reviewed date cannot be in the future.");
        }

        LastReviewedOn = reviewedOn;
    }

    /// <summary>R-OBJ-04 applied to items: only a record never approved or revised can be deleted.</summary>
    public void EnsureCanDelete()
    {
        if (_revisions.Any(r => r.State != RevisionState.Draft || r.RevisionNumber > 1))
        {
            throw new RuleViolationException("R-OBJ-04", "An item that has been approved or revised cannot be deleted; deprecate or retire it instead.");
        }
    }

    public void Delete()
    {
        EnsureCanDelete();
        MarkDeleted();
        foreach (var revision in _revisions)
        {
            revision.MarkDeleted();
        }
    }

    public void RestoreWithChildren()
    {
        Restore();
        foreach (var revision in _revisions)
        {
            revision.Restore();
        }
    }

    private static string ValidName(string? name, string ruleId) =>
        Text.Required(name, ItemRules.FieldNameMaxLength, ruleId, "Field name");

    private static void EnsureNameFree(string name, IEnumerable<string> others, string ruleId)
    {
        if (others.Any(o => string.Equals(o, name, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RuleViolationException(ruleId, $"The object already has a field named '{name}'.");
        }
    }
}
