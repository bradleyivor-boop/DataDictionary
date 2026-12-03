using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Dictionary;

/// <summary>One version of an object's content. Only a Draft revision is ever edited (R-LIFE-07).</summary>
public class DictionaryObjectRevision : Entity
{
    public const int VersionLabelMaxLength = 50;
    public const int ChangeSummaryMaxLength = 1000;
    public const int SystemOfRecordMaxLength = 200;

    private DictionaryObjectRevision()
    {
    }

    internal DictionaryObjectRevision(int revisionNumber, ObjectContent content)
    {
        RevisionNumber = revisionNumber;
        Apply(content);
    }

    public Guid ObjectId { get; private set; }

    public int RevisionNumber { get; private set; }

    public RevisionState State { get; private set; } = RevisionState.Draft;

    public string? VersionLabel { get; private set; }

    public string? ChangeSummary { get; private set; }

    public ObjectType ObjectType { get; private set; }

    public string? BusinessDefinition { get; private set; }

    public string? SystemOfRecord { get; private set; }

    public Guid? GoldenRecordPlatformId { get; private set; }

    public Guid? RetentionScheduleId { get; private set; }

    public int? ReviewFrequencyMonths { get; private set; }

    public string? ApprovedBy { get; private set; }

    public DateTime? ApprovedUtc { get; private set; }

    public DateTime? SupersededUtc { get; private set; }

    internal void Apply(ObjectContent content)
    {
        if (!Enum.IsDefined(content.ObjectType))
        {
            throw new RuleViolationException("R-OBJ-02", "Object type must be MasterData, Transactional or Canonical.");
        }

        if (content.RetentionSchedule is { IsActive: false })
        {
            throw new RuleViolationException("R-OBJ-03", "The retention schedule is inactive; choose an active one.");
        }

        if (content.ReviewFrequencyMonths is < 1 or > 60)
        {
            throw new RuleViolationException("R-OBJ-03", "Review frequency must be between 1 and 60 months.");
        }

        ObjectType = content.ObjectType;
        BusinessDefinition = content.BusinessDefinition?.Trim();
        SystemOfRecord = Text.Optional(content.SystemOfRecord, SystemOfRecordMaxLength, "R-OBJ-01", "System of record");
        GoldenRecordPlatformId = content.GoldenRecordPlatformId;
        RetentionScheduleId = content.RetentionSchedule?.Id;
        ReviewFrequencyMonths = content.ReviewFrequencyMonths;
        VersionLabel = Text.Optional(content.VersionLabel, VersionLabelMaxLength, "R-OBJ-01", "Version label");
    }

    /// <summary>Lifecycle transitions are built in P3; until then tests and the loader need to place a revision in a state.</summary>
    internal void SetState(RevisionState state) => State = state;
}
