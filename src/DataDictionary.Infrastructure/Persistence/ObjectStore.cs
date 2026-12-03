using System.Linq.Expressions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Objects;
using DataDictionary.Domain.Common;
using DataDictionary.Domain.Dictionary;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DataDictionary.Infrastructure.Persistence;

public sealed class ObjectStore(DataDictionaryDbContext db, DbGate gate) : IObjectStore
{
    public ObjectStore(DataDictionaryDbContext db) : this(db, new DbGate())
    {
    }

    public Task<PagedResult<ObjectSummary>> ListAsync(PagedQuery query, ObjectFilter filter, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken) =>
        gate.RunAsync(() => ListAsyncCore(query, filter, includeUnapproved, includeDeleted, cancellationToken));

    public Task<ObjectDetail?> GetAsync(Guid id, bool includeUnapproved, CancellationToken cancellationToken) =>
        gate.RunAsync(() => GetAsyncCore(id, includeUnapproved, cancellationToken));

    public Task<ObjectDetail> SaveAsync(ObjectDetail detail, CancellationToken cancellationToken) =>
        gate.RunAsync(() => SaveAsyncCore(detail, cancellationToken));

    public Task DeleteAsync(Guid id, string? rowVersion, CancellationToken cancellationToken) =>
        gate.RunAsync(() => DeleteAsyncCore(id, rowVersion, cancellationToken));

    public Task<ObjectDetail> RestoreAsync(Guid id, CancellationToken cancellationToken) =>
        gate.RunAsync(() => RestoreAsyncCore(id, cancellationToken));

    public Task<ObjectDetail> AddOwnerAsync(Guid objectId, OwnerEntry owner, CancellationToken cancellationToken) =>
        gate.RunAsync(() => AddOwnerAsyncCore(objectId, owner, cancellationToken));

    public Task<ObjectDetail> RemoveOwnerAsync(Guid objectId, Guid ownerId, CancellationToken cancellationToken) =>
        gate.RunAsync(() => RemoveOwnerAsyncCore(objectId, ownerId, cancellationToken));

    public Task<ObjectLookups> LookupsAsync(CancellationToken cancellationToken) =>
        gate.RunAsync(() => LookupsAsyncCore(cancellationToken));

    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    // Member-initialiser projection (not a constructor call) so that search and sort can still be translated to SQL.
    private readonly record struct FieldCounts(int Fields, int Pii, int Special);

    private sealed class Row
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = "";

        public string? DomainName { get; init; }

        public ObjectType? ObjectType { get; init; }

        public RevisionState? State { get; init; }

        public int? RevisionNumber { get; init; }

        public LifecycleStatus LifecycleStatus { get; init; }

        public Guid? GoldenPlatformId { get; init; }

        public byte[] RowVersion { get; init; } = [];

        public int OwnerCount { get; init; }

        public bool IsDeleted { get; init; }
    }

    private async Task<PagedResult<ObjectSummary>> ListAsyncCore(PagedQuery query, ObjectFilter filter, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken)
    {
        var objects = includeDeleted ? db.DictionaryObjects.IgnoreQueryFilters() : db.DictionaryObjects;
        var source = objects.AsNoTracking();
        if (!includeUnapproved)
        {
            source = source.Where(o => o.Revisions.Any(r => r.State == RevisionState.Approved));
        }

        if (filter.DomainId is { } domainFilter)
        {
            source = source.Where(o => o.DomainId == domainFilter);
        }

        if (filter.RetentionScheduleId is { } retentionFilter)
        {
            source = source.Where(o => o.Revisions.Any(r => r.State != RevisionState.Superseded && r.RetentionScheduleId == retentionFilter));
        }

        if (filter.GoldenRecordPlatformId is { } platformFilter)
        {
            source = source.Where(o => o.Revisions.Any(r => r.State != RevisionState.Superseded && r.GoldenRecordPlatformId == platformFilter));
        }

        System.Linq.Expressions.Expression<Func<DictionaryObjectRevision, bool>> shown = includeUnapproved
            ? r => r.State != RevisionState.Superseded
            : r => r.State == RevisionState.Approved;

        var rows = source
            .Select(o => new Row
            {
                Id = o.Id,
                Name = o.Name,
                DomainName = db.DataDomains.Where(d => d.Id == o.DomainId).Select(d => d.Name).FirstOrDefault(),
                ObjectType = o.Revisions.Where(r => r.State != RevisionState.Superseded && (includeUnapproved || r.State == RevisionState.Approved))
                    .OrderBy(r => r.State == RevisionState.Approved ? 1 : 0).Select(r => (ObjectType?)r.ObjectType).FirstOrDefault(),
                State = o.Revisions.Where(r => r.State != RevisionState.Superseded && (includeUnapproved || r.State == RevisionState.Approved))
                    .OrderBy(r => r.State == RevisionState.Approved ? 1 : 0).Select(r => (RevisionState?)r.State).FirstOrDefault(),
                RevisionNumber = o.Revisions.Where(r => r.State != RevisionState.Superseded && (includeUnapproved || r.State == RevisionState.Approved))
                    .OrderBy(r => r.State == RevisionState.Approved ? 1 : 0).Select(r => (int?)r.RevisionNumber).FirstOrDefault(),
                GoldenPlatformId = o.Revisions.AsQueryable().Where(shown).OrderBy(r => r.State == RevisionState.Approved ? 1 : 0).Select(r => r.GoldenRecordPlatformId).FirstOrDefault(),
                RowVersion = o.RowVersion,
                LifecycleStatus = o.LifecycleStatus,
                OwnerCount = o.Owners.Count(w => !w.IsDeleted),
                IsDeleted = o.IsDeleted,
            });

        var search = query.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            rows = rows.Where(r => r.Name.Contains(search));
        }

        var total = await rows.CountAsync(cancellationToken);
        var key = SortKey(query.SortBy);
        var descending = query.Descending && (key is not null || query.SortBy?.Trim().ToLowerInvariant() == "name");
        key ??= r => r.Name;
        var ordered = descending ? rows.OrderByDescending(key) : rows.OrderBy(key);

        var page = await ordered.Skip(query.SafeSkip).Take(query.SafeTake).ToListAsync(cancellationToken);
        var platformIds = page.Select(r => r.GoldenPlatformId).Where(id => id is not null).Distinct().ToList();
        var platformNames = await db.Platforms.AsNoTracking().IgnoreQueryFilters().Where(p => platformIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        return new PagedResult<ObjectSummary>(
            page.Select(r => new ObjectSummary(r.Id, r.Name, r.DomainName, r.ObjectType?.ToString() ?? "", r.State?.ToString() ?? "",
                r.RevisionNumber ?? 0, r.LifecycleStatus.ToString(), r.OwnerCount, r.IsDeleted,
                r.GoldenPlatformId is { } p && platformNames.TryGetValue(p, out var pn) ? pn : null, Convert.ToBase64String(r.RowVersion))).ToList(),
            total);
    }

    private async Task<ObjectDetail?> GetAsyncCore(Guid id, bool includeUnapproved, CancellationToken cancellationToken)
    {
        var obj = await db.DictionaryObjects.AsNoTracking().Include(o => o.Revisions).Include(o => o.Owners)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        if (obj is null)
        {
            return null;
        }

        var domainName = obj.DomainId is { } domainId
            ? await db.DataDomains.AsNoTracking().IgnoreQueryFilters().Where(d => d.Id == domainId).Select(d => d.Name).FirstOrDefaultAsync(cancellationToken)
            : null;
        var items = await db.DictionaryItems.AsNoTracking().Include(i => i.Revisions).Where(i => i.ObjectId == id).ToListAsync(cancellationToken);
        var shown = items.Select(i => includeUnapproved ? i.WorkingRevision ?? i.CurrentRevision : i.CurrentRevision).Where(r => r is not null).ToList();
        var counts = new FieldCounts(shown.Count, shown.Count(r => r!.ContainsPii), shown.Count(r => r!.IsSpecialCategory));
        var detail = ToDetail(obj, includeUnapproved, counts, domainName);
        if (detail is not null)
        {
            detail.GoldenRecordPlatformName = detail.GoldenRecordPlatformId is { } platformId
                ? await db.Platforms.AsNoTracking().IgnoreQueryFilters().Where(p => p.Id == platformId).Select(p => p.Name).FirstOrDefaultAsync(cancellationToken)
                : null;
            detail.RetentionScheduleName = detail.RetentionScheduleId is { } scheduleId
                ? await db.RetentionSchedules.AsNoTracking().IgnoreQueryFilters().Where(r => r.Id == scheduleId).Select(r => r.Name).FirstOrDefaultAsync(cancellationToken)
                : null;
        }

        return detail;
    }

    private async Task<ObjectDetail> SaveAsyncCore(ObjectDetail detail, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var content = await BuildContentAsync(detail, cancellationToken);
        await EnsureDomainExistsAsync(detail.DomainId, cancellationToken);

        DictionaryObject obj;
        if (detail.Id == Guid.Empty)
        {
            obj = DictionaryObject.Create(detail.Name, detail.DomainId, content);
            db.DictionaryObjects.Add(obj);
        }
        else
        {
            obj = await LoadAsync(detail.Id, detail.RowVersion, cancellationToken);
            if (!string.Equals(obj.Name, detail.Name?.Trim(), StringComparison.Ordinal))
            {
                obj.Rename(detail.Name);
            }

            obj.MoveToDomain(detail.DomainId);
            obj.UpdateDraft(content);

            // Revision content lives in another table; touching the header makes its row version guard the whole edit.
            db.Entry(obj).Property(o => o.ModifiedUtc).IsModified = true;
        }

        await SaveChangesAsync("R-OBJ-01", cancellationToken);
        return (await GetAsyncCore(obj.Id, includeUnapproved: true, cancellationToken))!;
    }

    private async Task DeleteAsyncCore(Guid id, string? rowVersion, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var obj = await LoadAsync(id, rowVersion, cancellationToken);
        obj.Delete();

        // R-OBJ-04: the soft delete cascades to the object's items, which must themselves never have been approved.
        var items = await db.DictionaryItems.Include(i => i.Revisions).Where(i => i.ObjectId == id).ToListAsync(cancellationToken);
        foreach (var item in items)
        {
            item.Delete();
        }

        // The links to and from this object go with it, so nothing is left pointing at a deleted object.
        foreach (var link in await db.ObjectCompositions.Where(c => c.ParentObjectId == id || c.ChildObjectId == id).ToListAsync(cancellationToken))
        {
            link.MarkDeleted();
        }

        await SaveChangesAsync("R-OBJ-01", cancellationToken);
    }

    private async Task<ObjectDetail> RestoreAsyncCore(Guid id, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var obj = await db.DictionaryObjects.IgnoreQueryFilters().Include(o => o.Revisions).Include(o => o.Owners)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken) ?? throw new NotFoundException($"Object {id} was not found.");
        if (!obj.IsDeleted)
        {
            throw new RuleViolationException("R-OBJ-04", "The object is not deleted.");
        }

        obj.RestoreWithChildren();
        var items = await db.DictionaryItems.IgnoreQueryFilters().Include(i => i.Revisions).Where(i => i.ObjectId == id && i.IsDeleted).ToListAsync(cancellationToken);
        foreach (var item in items)
        {
            item.RestoreWithChildren();
        }

        foreach (var link in await db.ObjectCompositions.IgnoreQueryFilters().Where(c => (c.ParentObjectId == id || c.ChildObjectId == id) && c.IsDeleted).ToListAsync(cancellationToken))
        {
            link.Restore();
        }

        await SaveChangesAsync("R-OBJ-01", cancellationToken);
        return (await GetAsyncCore(id, includeUnapproved: true, cancellationToken))!;
    }

    private async Task<ObjectDetail> AddOwnerAsyncCore(Guid objectId, OwnerEntry owner, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var obj = await db.DictionaryObjects.Include(o => o.Owners).FirstOrDefaultAsync(o => o.Id == objectId, cancellationToken)
            ?? throw new NotFoundException($"Object {objectId} was not found.");
        obj.AddOwner(
            ParseEnum<OwnerRole>(owner.Role, "Role", "R-OWN-02"),
            ParseEnum<PrincipalType>(owner.PrincipalType, "Principal type", "R-OWN-02"),
            owner.PrincipalId, owner.DisplayName, owner.Email);
        await SaveChangesAsync("R-OWN-02", cancellationToken);
        return (await GetAsyncCore(objectId, includeUnapproved: true, cancellationToken))!;
    }

    private async Task<ObjectDetail> RemoveOwnerAsyncCore(Guid objectId, Guid ownerId, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var obj = await db.DictionaryObjects.Include(o => o.Owners).FirstOrDefaultAsync(o => o.Id == objectId, cancellationToken)
            ?? throw new NotFoundException($"Object {objectId} was not found.");
        var owner = obj.Owners.FirstOrDefault(o => o.Id == ownerId) ?? throw new NotFoundException($"Ownership entry {ownerId} was not found.");
        obj.RemoveOwner(owner);
        await SaveChangesAsync("R-OWN-02", cancellationToken);
        return (await GetAsyncCore(objectId, includeUnapproved: true, cancellationToken))!;
    }

    private async Task<ObjectLookups> LookupsAsyncCore(CancellationToken cancellationToken) => new()
    {
        Objects = await db.DictionaryObjects.AsNoTracking().OrderBy(o => o.Name).Select(o => new LookupItem(o.Id, o.Name)).ToListAsync(cancellationToken),
        Domains = await db.DataDomains.AsNoTracking().OrderBy(d => d.Name).Select(d => new LookupItem(d.Id, d.Name)).ToListAsync(cancellationToken),
        Platforms = await db.Platforms.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Name).Select(p => new LookupItem(p.Id, p.Name)).ToListAsync(cancellationToken),
        RetentionSchedules = await db.RetentionSchedules.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.Name).Select(r => new LookupItem(r.Id, r.Name)).ToListAsync(cancellationToken),
    };

    private async Task<DictionaryObject> LoadAsync(Guid id, string? rowVersion, CancellationToken cancellationToken)
    {
        var obj = await db.DictionaryObjects.Include(o => o.Revisions).Include(o => o.Owners).FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
            ?? throw new NotFoundException($"Object {id} was not found; it may have been deleted.");
        if (string.IsNullOrEmpty(rowVersion))
        {
            throw new RuleViolationException("R-OBJ-01", "The row version is required to change an existing object; reload it and try again.");
        }

        db.Entry(obj).Property(nameof(Entity.RowVersion)).OriginalValue = Convert.FromBase64String(rowVersion);
        return obj;
    }

    private async Task<ObjectContent> BuildContentAsync(ObjectDetail d, CancellationToken cancellationToken)
    {
        CatalogueRef? retention = null;
        if (d.RetentionScheduleId is { } scheduleId)
        {
            var schedule = await db.RetentionSchedules.AsNoTracking().Where(r => r.Id == scheduleId)
                .Select(r => new { r.IsActive }).FirstOrDefaultAsync(cancellationToken)
                ?? throw new RuleViolationException("R-OBJ-03", "The chosen retention schedule does not exist.");
            retention = new CatalogueRef(scheduleId, schedule.IsActive);
        }

        if (d.GoldenRecordPlatformId is { } platformId && !await db.Platforms.AnyAsync(p => p.Id == platformId, cancellationToken))
        {
            throw new RuleViolationException("R-OBJ-01", "The chosen golden-record platform does not exist.");
        }

        return new ObjectContent(
            ParseEnum<ObjectType>(d.ObjectType, "Object type", "R-OBJ-02"),
            d.BusinessDefinition, d.SystemOfRecord, d.GoldenRecordPlatformId, retention, d.ReviewFrequencyMonths, d.VersionLabel);
    }

    private async Task EnsureDomainExistsAsync(Guid? domainId, CancellationToken cancellationToken)
    {
        if (domainId is { } id && !await db.DataDomains.AnyAsync(d => d.Id == id, cancellationToken))
        {
            throw new RuleViolationException("R-DOM-01", "The chosen domain does not exist.");
        }
    }

    private async Task SaveChangesAsync(string duplicateRule, CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConcurrencyConflictException();
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            throw new RuleViolationException(duplicateRule, duplicateRule == "R-OWN-02"
                ? "That person or group already holds this role on the object."
                : "An object with this name already exists.");
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private static ObjectDetail? ToDetail(DictionaryObject obj, bool includeUnapproved, FieldCounts counts, string? domainName)
    {
        var revision = includeUnapproved ? obj.WorkingRevision ?? obj.CurrentRevision : obj.CurrentRevision;
        if (revision is null)
        {
            return null;
        }

        var warnings = new List<string>();
        try
        {
            obj.EnsureCanApprove();
        }
        catch (RuleViolationException ex)
        {
            warnings.Add(ex.Message[(ex.RuleId.Length + 2)..]);
        }

        warnings.AddRange(obj.ApprovalWarnings());

        var canDelete = true;
        try
        {
            obj.EnsureCanDelete();
        }
        catch (RuleViolationException)
        {
            canDelete = false;
        }

        return new ObjectDetail
        {
            Id = obj.Id,
            Name = obj.Name,
            DomainId = obj.DomainId,
            ObjectType = revision.ObjectType.ToString(),
            BusinessDefinition = revision.BusinessDefinition,
            SystemOfRecord = revision.SystemOfRecord,
            GoldenRecordPlatformId = revision.GoldenRecordPlatformId,
            RetentionScheduleId = revision.RetentionScheduleId,
            ReviewFrequencyMonths = revision.ReviewFrequencyMonths,
            VersionLabel = revision.VersionLabel,
            LifecycleStatus = obj.LifecycleStatus.ToString(),
            RevisionState = revision.State.ToString(),
            RevisionNumber = revision.RevisionNumber,
            IsEditable = obj.LifecycleStatus == LifecycleStatus.Active && revision.State == RevisionState.Draft,
            CanDelete = canDelete,
            RowVersion = Convert.ToBase64String(obj.RowVersion),
            Owners = obj.Owners.Select(o => new OwnerEntry
            {
                Id = o.Id, Role = o.Role.ToString(), PrincipalType = o.PrincipalType.ToString(),
                PrincipalId = o.PrincipalId, DisplayName = o.DisplayName, Email = o.Email,
            }).ToList(),
            DomainName = domainName,
            FieldCount = counts.Fields,
            PiiFieldCount = counts.Pii,
            SpecialCategoryFieldCount = counts.Special,
            Warnings = warnings,
        };
    }

    private static Expression<Func<Row, object?>>? SortKey(string? by) => by?.Trim().ToLowerInvariant() switch
    {
        "domainname" => r => r.DomainName,
        "objecttype" => r => r.ObjectType,
        "revisionstate" => r => r.State,
        "lifecyclestatus" => r => r.LifecycleStatus,
        "ownercount" => r => r.OwnerCount,
        _ => null,
    };

    private static TEnum ParseEnum<TEnum>(string? value, string field, string ruleId) where TEnum : struct, Enum =>
        Enum.TryParse<TEnum>(value, ignoreCase: false, out var parsed) && Enum.IsDefined(parsed)
            ? parsed
            : throw new RuleViolationException(ruleId, $"{field} must be one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");
}
