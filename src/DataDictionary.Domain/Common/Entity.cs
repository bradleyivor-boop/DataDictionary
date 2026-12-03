namespace DataDictionary.Domain.Common;

/// <summary>Conventions for every table (plan.md section 3): one Guid key (ADR-0015), audit stamps, soft delete, concurrency token.</summary>
public abstract class Entity
{
    public Guid Id { get; private set; }

    public DateTime CreatedUtc { get; private set; }

    public DateTime ModifiedUtc { get; private set; }

    public string? CreatedBy { get; private set; }

    public string? ModifiedBy { get; private set; }

    public bool IsDeleted { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    /// <summary>Called by the persistence layer when the row is first saved, with the injected clock and caller.</summary>
    public void StampCreated(DateTime utcNow, string? userId)
    {
        CreatedUtc = utcNow;
        CreatedBy = userId;
        StampModified(utcNow, userId);
    }

    public void StampModified(DateTime utcNow, string? userId)
    {
        ModifiedUtc = utcNow;
        ModifiedBy = userId;
    }

    public void MarkDeleted() => IsDeleted = true;

    public void Restore() => IsDeleted = false;
}
