using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Catalogues;

/// <summary>Retention schedule (F-12). Contents are supplied by Privacy/Legal (V5); the seed is a placeholder.</summary>
public class RetentionSchedule : Entity
{
    public const int NameMaxLength = 200;
    public const int TriggerMaxLength = 200;
    public const int LegalBasisMaxLength = 500;

    private RetentionSchedule()
    {
    }

    public string Name { get; private set; } = "";

    /// <summary>Null means indefinite or needs review.</summary>
    public int? RetentionPeriodDays { get; private set; }

    public string? TriggerEvent { get; private set; }

    public DisposalAction DisposalAction { get; private set; }

    public string? LegalBasis { get; private set; }

    public bool IsActive { get; private set; } = true;

    public static RetentionSchedule Create(string? name, int? retentionPeriodDays, string? triggerEvent, DisposalAction disposalAction, string? legalBasis, CatalogueChange change)
    {
        var schedule = new RetentionSchedule();
        schedule.Update(name, retentionPeriodDays, triggerEvent, disposalAction, legalBasis, isActive: true, change);
        return schedule;
    }

    public void Update(string? name, int? retentionPeriodDays, string? triggerEvent, DisposalAction disposalAction, string? legalBasis, bool isActive, CatalogueChange change)
    {
        change.Validate(approvalRequired: true);
        if (retentionPeriodDays is < 0)
        {
            throw new RuleViolationException("R-CAT-01", "Retention period cannot be negative.");
        }

        if (!Enum.IsDefined(disposalAction))
        {
            throw new RuleViolationException("R-CAT-01", "Disposal action is not one of the allowed values.");
        }

        Name = Text.Required(name, NameMaxLength, "R-CAT-01", "Retention schedule name");
        RetentionPeriodDays = retentionPeriodDays;
        TriggerEvent = Text.Optional(triggerEvent, TriggerMaxLength, "R-CAT-01", "Trigger event");
        DisposalAction = disposalAction;
        LegalBasis = Text.Optional(legalBasis, LegalBasisMaxLength, "R-CAT-01", "Legal basis");
        IsActive = isActive;
    }
}
