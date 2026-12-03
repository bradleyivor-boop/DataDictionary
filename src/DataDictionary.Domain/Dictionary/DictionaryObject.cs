using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Dictionary;

/// <summary>
/// The stable header of a business object (plan.md section 3.2). Content lives in revisions; the current Approved revision
/// is never edited, and the single Draft or Proposed revision is the working one. Which revision is current or working is
/// derived from revision states, so there is no pointer to keep in step.
/// </summary>
public class DictionaryObject : Entity
{
    public const int NameMaxLength = 200;

    private readonly List<DictionaryObjectRevision> _revisions = [];
    private readonly List<ObjectOwnership> _owners = [];

    private DictionaryObject()
    {
    }

    public string Name { get; private set; } = "";

    public Guid? DomainId { get; private set; }

    public LifecycleStatus LifecycleStatus { get; private set; } = LifecycleStatus.Active;

    public DateOnly? LastReviewedOn { get; private set; }

    public IReadOnlyList<DictionaryObjectRevision> Revisions => _revisions;

    /// <summary>Live ownership entries; removed ones stay in the table, soft-deleted (R-OBJ-04 style, audited).</summary>
    public IReadOnlyList<ObjectOwnership> Owners => _owners.Where(o => !o.IsDeleted).ToList();

    public DictionaryObjectRevision? WorkingRevision =>
        _revisions.SingleOrDefault(r => r.State is RevisionState.Draft or RevisionState.Proposed);

    public DictionaryObjectRevision? CurrentRevision => _revisions.SingleOrDefault(r => r.State == RevisionState.Approved);

    /// <summary>R-OBJ-04's other half: a new object starts as revision 1 in Draft (R-ITEM-04 equivalent).</summary>
    public static DictionaryObject Create(string? name, Guid? domainId, ObjectContent content)
    {
        var obj = new DictionaryObject { Name = ValidName(name), DomainId = domainId };
        obj._revisions.Add(new DictionaryObjectRevision(1, content));
        return obj;
    }

    public string DisplayName(string? domainName) => ObjectDisplay.Name(domainName, Name);

    /// <summary>A rename is an explicit, audited command; uniqueness is re-checked by the store and the database (R-OBJ-01).</summary>
    public void Rename(string? name) => Name = ValidName(name);

    public void MoveToDomain(Guid? domainId) => DomainId = domainId;

    public void SetLifecycleStatus(LifecycleStatus status)
    {
        if (!Enum.IsDefined(status))
        {
            throw new RuleViolationException("R-LIFE-01", "Lifecycle status is not one of the allowed values.");
        }

        LifecycleStatus = status;
    }

    /// <summary>R-ITEM-17, R-LIFE-02: content changes only on a Draft working revision of an Active object.</summary>
    public void UpdateDraft(ObjectContent content)
    {
        if (LifecycleStatus != LifecycleStatus.Active)
        {
            throw new RuleViolationException("R-LIFE-02", $"A {LifecycleStatus.ToString().ToLowerInvariant()} object cannot be edited; reinstate it first.");
        }

        var working = WorkingRevision;
        if (working is not { State: RevisionState.Draft })
        {
            throw new RuleViolationException("R-ITEM-17", "Only a Draft revision can be edited; start a new revision to change approved content.");
        }

        working.Apply(content);
    }

    /// <summary>R-COMP-06: composition follows the parent's rules, so it is editable only while the object is Active and has a Draft working revision.</summary>
    public void EnsureCanEditComposition()
    {
        if (LifecycleStatus != LifecycleStatus.Active)
        {
            throw new RuleViolationException("R-COMP-06", $"A {LifecycleStatus.ToString().ToLowerInvariant()} object's structure cannot be changed; reinstate it first.");
        }

        if (WorkingRevision is not { State: RevisionState.Draft })
        {
            throw new RuleViolationException("R-COMP-06", "The structure of an approved object changes through a new Draft revision.");
        }
    }

    public void SetLastReviewed(DateOnly reviewedOn, DateOnly today)
    {
        if (reviewedOn > today)
        {
            throw new RuleViolationException("R-ITEM-14", "The last reviewed date cannot be in the future.");
        }

        LastReviewedOn = reviewedOn;
    }

    /// <summary>R-OBJ-04: only a record that has never been approved (revision 1, still Draft) can be deleted.</summary>
    public void EnsureCanDelete()
    {
        if (_revisions.Any(r => r.State != RevisionState.Draft || r.RevisionNumber > 1))
        {
            throw new RuleViolationException("R-OBJ-04", "An object that has been approved or revised cannot be deleted; deprecate or retire it instead.");
        }
    }

    /// <summary>R-OBJ-04: soft delete of a never-approved object cascades to its revisions and ownership.</summary>
    public void Delete()
    {
        EnsureCanDelete();
        MarkDeleted();
        foreach (var revision in _revisions)
        {
            revision.MarkDeleted();
        }

        foreach (var owner in _owners)
        {
            owner.MarkDeleted();
        }
    }

    /// <summary>Restores the object and what was deleted with it. The caller re-checks name uniqueness (the database enforces it too).</summary>
    public void RestoreWithChildren()
    {
        Restore();
        foreach (var revision in _revisions)
        {
            revision.Restore();
        }

        foreach (var owner in _owners)
        {
            owner.Restore();
        }
    }

    public ObjectOwnership AddOwner(OwnerRole role, PrincipalType principalType, string? principalId, string? displayName, string? email)
    {
        var owner = new ObjectOwnership(role, principalType, principalId, displayName, email);
        if (Owners.Any(o => o.Role == role && string.Equals(o.IdentityKey, owner.IdentityKey, StringComparison.OrdinalIgnoreCase)))
        {
            throw new RuleViolationException("R-OWN-02", "That person or group already holds this role on the object.");
        }

        _owners.Add(owner);
        return owner;
    }

    public void RemoveOwner(ObjectOwnership owner)
    {
        if (!_owners.Contains(owner) || owner.IsDeleted)
        {
            throw new RuleViolationException("R-OWN-02", "That ownership entry does not belong to this object.");
        }

        owner.MarkDeleted();
    }

    /// <summary>R-OWN-01: a revision cannot be approved without at least one Owner.</summary>
    public void EnsureCanApprove()
    {
        if (Owners.All(o => o.Role != OwnerRole.Owner))
        {
            throw new RuleViolationException("R-OWN-01", "An object needs at least one Owner before it can be approved.");
        }
    }

    public IReadOnlyList<string> ApprovalWarnings() =>
        Owners.Any(o => o.Role == OwnerRole.Steward) ? [] : ["The object has no Steward; one is recommended."];

    internal DictionaryObjectRevision AddRevision(int revisionNumber)
    {
        var revision = new DictionaryObjectRevision(revisionNumber, new ObjectContent(ObjectType.MasterData, null, null, null, null, null, null));
        _revisions.Add(revision);
        return revision;
    }

    private static string ValidName(string? name) => Text.Required(name, NameMaxLength, "R-OBJ-01", "Object name");
}
