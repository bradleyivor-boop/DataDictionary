using System.Linq.Expressions;
using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Items;
using DataDictionary.Domain.Common;
using DataDictionary.Domain.Dictionary;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DataDictionary.Infrastructure.Persistence;

public sealed class ItemStore(DataDictionaryDbContext db, IClock clock, DbGate gate) : IItemStore
{
    public ItemStore(DataDictionaryDbContext db, IClock clock) : this(db, clock, new DbGate())
    {
    }

    public Task<PagedResult<ItemSummary>> ListAsync(ItemQuery query, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken) =>
        gate.RunAsync(() => ListAsyncCore(query, includeUnapproved, includeDeleted, cancellationToken));

    public Task<ItemDetail?> GetAsync(Guid id, bool includeUnapproved, CancellationToken cancellationToken) =>
        gate.RunAsync(() => GetAsyncCore(id, includeUnapproved, cancellationToken));

    public Task<ItemDetail> PreviewAsync(ItemDetail detail, string? changedField, CancellationToken cancellationToken) =>
        gate.RunAsync(() => PreviewAsyncCore(detail, changedField, cancellationToken));

    public Task<ItemDetail> SaveAsync(ItemDetail detail, CancellationToken cancellationToken) =>
        gate.RunAsync(() => SaveAsyncCore(detail, cancellationToken));

    public Task DeleteAsync(Guid id, string? rowVersion, CancellationToken cancellationToken) =>
        gate.RunAsync(() => DeleteAsyncCore(id, rowVersion, cancellationToken));

    public Task<ItemDetail> RestoreAsync(Guid id, CancellationToken cancellationToken) =>
        gate.RunAsync(() => RestoreAsyncCore(id, cancellationToken));

    public Task<ItemLookups> LookupsAsync(CancellationToken cancellationToken) =>
        gate.RunAsync(() => LookupsAsyncCore(cancellationToken));

    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    // Member-initialiser projections (not constructor calls) so that search and sort still translate to SQL.
    private sealed class Rev
    {
        public string? FieldLabel { get; init; }

        public Guid? DataTypeId { get; init; }

        public Guid? ClassificationId { get; init; }

        public Requirement Requirement { get; init; }

        public bool ContainsPii { get; init; }

        public SpecialCategory SpecialCategory { get; init; }

        public bool IsCriticalDataElement { get; init; }

        public RevisionState State { get; init; }
    }

    private sealed class Row
    {
        public Guid Id { get; init; }

        public Guid ObjectId { get; init; }

        public string? ObjectName { get; init; }

        public string FieldName { get; init; } = "";

        public LifecycleStatus LifecycleStatus { get; init; }

        public bool IsDeleted { get; init; }

        public Rev? Revision { get; init; }

        public string? DataTypeName { get; init; }

        public string? ClassificationName { get; init; }
    }

    private async Task<PagedResult<ItemSummary>> ListAsyncCore(ItemQuery query, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken)
    {
        var items = includeDeleted ? db.DictionaryItems.IgnoreQueryFilters() : db.DictionaryItems;
        var source = items.AsNoTracking()
            .Where(i => includeUnapproved || i.Revisions.Any(r => r.State == RevisionState.Approved))
            .Where(i => query.ObjectId == null || i.ObjectId == query.ObjectId)
            .Where(i => query.DataTypeId == null || i.Revisions.Any(r => r.State != RevisionState.Superseded && r.DataTypeId == query.DataTypeId))
            .Where(i => query.ClassificationId == null || i.Revisions.Any(r => r.State != RevisionState.Superseded && r.ClassificationId == query.ClassificationId))
            .Where(i => query.GlossaryTermId == null || i.Revisions.Any(r => r.State != RevisionState.Superseded && r.GlossaryTermId == query.GlossaryTermId))
            .Where(i => query.RetentionScheduleId == null || i.Revisions.Any(r => r.State != RevisionState.Superseded && r.RetentionScheduleId == query.RetentionScheduleId));

        var search = query.Paging.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            source = source.Where(i => i.FieldName.Contains(search) || i.Revisions.Any(r => r.FieldLabel != null && r.FieldLabel.Contains(search)));
        }

        var rows = source.Select(i => new Row
        {
            Id = i.Id,
            ObjectId = i.ObjectId,
            ObjectName = db.DictionaryObjects.Where(o => o.Id == i.ObjectId).Select(o => o.Name).FirstOrDefault(),
            FieldName = i.FieldName,
            LifecycleStatus = i.LifecycleStatus,
            IsDeleted = i.IsDeleted,
            Revision = i.Revisions.Where(r => r.State != RevisionState.Superseded && (includeUnapproved || r.State == RevisionState.Approved))
                .OrderBy(r => r.State == RevisionState.Approved ? 1 : 0)
                .Select(r => new Rev
                {
                    FieldLabel = r.FieldLabel, DataTypeId = r.DataTypeId, ClassificationId = r.ClassificationId, Requirement = r.Requirement,
                    ContainsPii = r.ContainsPii, SpecialCategory = r.SpecialCategory, IsCriticalDataElement = r.IsCriticalDataElement, State = r.State,
                }).FirstOrDefault(),
            DataTypeName = null,
            ClassificationName = null,
        });

        var total = await rows.CountAsync(cancellationToken);
        var key = SortKey(query.Paging.SortBy);
        var descending = query.Paging.Descending && (key is not null || query.Paging.SortBy?.Trim().ToLowerInvariant() == "fieldname");
        key ??= r => r.FieldName;
        var ordered = descending ? rows.OrderByDescending(key) : rows.OrderBy(key);
        var page = await ordered.ThenBy(r => r.Id).Skip(query.Paging.SafeSkip).Take(query.Paging.SafeTake).ToListAsync(cancellationToken);

        var typeIds = page.Select(r => r.Revision?.DataTypeId).Where(id => id is not null).Distinct().ToList();
        var classIds = page.Select(r => r.Revision?.ClassificationId).Where(id => id is not null).Distinct().ToList();
        var typeNames = await db.DataTypes.AsNoTracking().IgnoreQueryFilters().Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);
        var objectIds = page.Where(r => r.ObjectName is null).Select(r => r.ObjectId).Distinct().ToList();
        var deletedObjectNames = await db.DictionaryObjects.AsNoTracking().IgnoreQueryFilters().Where(o => objectIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Name, cancellationToken);
        var classNames = await db.ClassificationLevels.AsNoTracking().IgnoreQueryFilters().Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

        return new PagedResult<ItemSummary>(page.Select(r => new ItemSummary(
            r.Id, r.ObjectId, r.ObjectName ?? (deletedObjectNames.TryGetValue(r.ObjectId, out var on) ? on : ""), r.FieldName, r.Revision?.FieldLabel,
            r.Revision?.DataTypeId is { } t && typeNames.TryGetValue(t, out var tn) ? tn : null,
            r.Revision?.ClassificationId is { } c && classNames.TryGetValue(c, out var cn) ? cn : null,
            r.Revision?.Requirement.ToString() ?? "", r.Revision?.ContainsPii ?? false,
            r.Revision is { SpecialCategory: not SpecialCategory.None }, r.Revision?.IsCriticalDataElement ?? false,
            r.Revision?.State.ToString() ?? "", r.LifecycleStatus.ToString(), r.IsDeleted)).ToList(), total);
    }

    private async Task<ItemDetail?> GetAsyncCore(Guid id, bool includeUnapproved, CancellationToken cancellationToken)
    {
        var item = await db.DictionaryItems.AsNoTracking().Include(i => i.Revisions).FirstOrDefaultAsync(i => i.Id == id, cancellationToken);
        if (item is null)
        {
            return null;
        }

        var revision = includeUnapproved ? item.WorkingRevision ?? item.CurrentRevision : item.CurrentRevision;
        return revision is null ? null : await ToDetailAsync(item, revision, cancellationToken);
    }

    private async Task<ItemDetail> PreviewAsyncCore(ItemDetail detail, string? changedField, CancellationToken cancellationToken)
    {
        var content = ItemMapping.ToContent(detail);
        if (changedField == nameof(ItemDetail.ContainsPii))
        {
            content = ItemRules.WithContainsPii(content, detail.ContainsPii);
        }

        content = await InheritRetentionIfNewAsync(detail, content, cancellationToken);
        var context = await BuildContextAsync(content, cancellationToken);
        var evaluation = ItemRules.Evaluate(content, context);

        var copy = Clone(detail);
        ItemMapping.ApplyContent(copy, evaluation.Content);
        copy.Issues = ItemMapping.ToIssues(evaluation.Issues);
        copy.Visibility = ItemMapping.ToVisibility(ItemRules.Visibility(evaluation.Content, context.DataType));
        return copy;
    }

    private async Task<ItemDetail> SaveAsyncCore(ItemDetail detail, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        if (!await db.DictionaryObjects.AnyAsync(o => o.Id == detail.ObjectId, cancellationToken))
        {
            throw new RuleViolationException("R-ITEM-01", "The object for this field does not exist.");
        }

        var content = ItemMapping.ToContent(detail);
        DictionaryItem item;
        if (detail.Id == Guid.Empty)
        {
            content = await InheritRetentionIfNewAsync(detail, content, cancellationToken);
            item = DictionaryItem.Create(detail.ObjectId, detail.FieldName, content, await BuildContextAsync(content, cancellationToken));
            await EnsureNameFreeAsync(item.ObjectId, item.FieldName, null, "R-ITEM-02", cancellationToken);
            db.DictionaryItems.Add(item);
        }
        else
        {
            item = await LoadAsync(detail.Id, detail.RowVersion, cancellationToken);
            if (!string.Equals(item.FieldName, detail.FieldName?.Trim(), StringComparison.Ordinal))
            {
                item.Rename(detail.FieldName, await NamesInObjectAsync(item.ObjectId, item.Id, cancellationToken));
            }

            if (item.ObjectId != detail.ObjectId)
            {
                item.MoveTo(detail.ObjectId, await NamesInObjectAsync(detail.ObjectId, item.Id, cancellationToken));
            }

            item.UpdateDraft(content, await BuildContextAsync(content, cancellationToken));
            db.Entry(item).Property(i => i.ModifiedUtc).IsModified = true;
        }

        await SaveChangesAsync("R-ITEM-02", cancellationToken);
        return (await GetAsyncCore(item.Id, includeUnapproved: true, cancellationToken))!;
    }

    private async Task DeleteAsyncCore(Guid id, string? rowVersion, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var item = await LoadAsync(id, rowVersion, cancellationToken);
        item.Delete();
        await SaveChangesAsync("R-ITEM-02", cancellationToken);
    }

    private async Task<ItemDetail> RestoreAsyncCore(Guid id, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var item = await db.DictionaryItems.IgnoreQueryFilters().Include(i => i.Revisions)
            .FirstOrDefaultAsync(i => i.Id == id, cancellationToken) ?? throw new NotFoundException($"Item {id} was not found.");
        if (!item.IsDeleted)
        {
            throw new RuleViolationException("R-OBJ-04", "The item is not deleted.");
        }

        item.RestoreWithChildren();
        await SaveChangesAsync("R-ITEM-02", cancellationToken);
        return (await GetAsyncCore(id, includeUnapproved: true, cancellationToken))!;
    }

    private async Task<ItemLookups> LookupsAsyncCore(CancellationToken cancellationToken)
    {
        var platforms = await db.Platforms.AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var types = await db.DataTypes.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Name).ToListAsync(cancellationToken);
        return new ItemLookups
        {
            Objects = await db.DictionaryObjects.AsNoTracking().OrderBy(o => o.Name).Select(o => new LookupItem(o.Id, o.Name)).ToListAsync(cancellationToken),
            DataTypes = types.Select(t => new DataTypeOption(t.Id, t.Name, t.PlatformId is { } p && platforms.TryGetValue(p, out var n) ? n : null,
                t.LogicalType.ToString(), t.HasLength, t.HasPrecisionScale)).ToList(),
            ClassificationLevels = await db.ClassificationLevels.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Rank).Select(c => new LookupItem(c.Id, c.Name)).ToListAsync(cancellationToken),
            RetentionSchedules = await db.RetentionSchedules.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.Name).Select(r => new LookupItem(r.Id, r.Name)).ToListAsync(cancellationToken),
            GlossaryTerms = await db.GlossaryTerms.AsNoTracking().Where(g => g.IsActive).OrderBy(g => g.Name).Select(g => new LookupItem(g.Id, g.Name)).ToListAsync(cancellationToken),
        };
    }

    private async Task<ItemDetail> ToDetailAsync(DictionaryItem item, DictionaryItemRevision revision, CancellationToken cancellationToken)
    {
        var objectName = await db.DictionaryObjects.AsNoTracking().IgnoreQueryFilters().Where(o => o.Id == item.ObjectId).Select(o => o.Name).FirstOrDefaultAsync(cancellationToken);
        var content = revision.ToContent();
        var context = await BuildContextAsync(content, cancellationToken);
        var evaluation = ItemRules.Evaluate(content, context);

        var canDelete = true;
        try
        {
            item.EnsureCanDelete();
        }
        catch (RuleViolationException)
        {
            canDelete = false;
        }

        var detail = new ItemDetail
        {
            Id = item.Id,
            ObjectId = item.ObjectId,
            ObjectName = objectName,
            FieldName = item.FieldName,
            LastReviewedOn = item.LastReviewedOn,
            LifecycleStatus = item.LifecycleStatus.ToString(),
            RevisionState = revision.State.ToString(),
            RevisionNumber = revision.RevisionNumber,
            IsEditable = item.LifecycleStatus == LifecycleStatus.Active && revision.State == RevisionState.Draft,
            CanDelete = canDelete,
            RowVersion = Convert.ToBase64String(item.RowVersion),
            Issues = ItemMapping.ToIssues(evaluation.Warnings),
            ApprovalBlockers = revision.ApprovalBlockers().ToList(),
            Visibility = ItemMapping.ToVisibility(ItemRules.Visibility(content, context.DataType)),
        };
        ItemMapping.ApplyContent(detail, content);
        detail.DataTypeName = content.DataTypeId is { } typeId ? context.DataType?.Name ?? await NameAsync(db.DataTypes, typeId, cancellationToken) : null;
        detail.ClassificationName = content.ClassificationId is { } levelId ? await NameAsync(db.ClassificationLevels, levelId, cancellationToken) : null;
        detail.RetentionScheduleName = content.RetentionScheduleId is { } scheduleId ? await NameAsync(db.RetentionSchedules, scheduleId, cancellationToken) : null;
        detail.GlossaryTermName = content.GlossaryTermId is { } termId ? await NameAsync(db.GlossaryTerms, termId, cancellationToken) : null;
        return detail;
    }

    private static async Task<string?> NameAsync<T>(DbSet<T> set, Guid id, CancellationToken cancellationToken) where T : Entity =>
        await set.AsNoTracking().IgnoreQueryFilters().Where(e => e.Id == id).Select(e => EF.Property<string>(e, "Name")).FirstOrDefaultAsync(cancellationToken);

    private async Task<ItemContent> InheritRetentionIfNewAsync(ItemDetail detail, ItemContent content, CancellationToken cancellationToken)
    {
        if (detail.Id != Guid.Empty || content.RetentionScheduleId is not null)
        {
            return content;
        }

        // R-ITEM-12: take the object's schedule at creation, but only an active one so creation cannot fail on it.
        var inherited = await db.DictionaryObjectRevisions.AsNoTracking()
            .Where(r => r.ObjectId == detail.ObjectId && r.State != RevisionState.Superseded && r.RetentionScheduleId != null)
            .OrderBy(r => r.State == RevisionState.Approved ? 1 : 0)
            .Select(r => r.RetentionScheduleId)
            .FirstOrDefaultAsync(cancellationToken);
        if (inherited is { } scheduleId && await db.RetentionSchedules.AnyAsync(s => s.Id == scheduleId && s.IsActive, cancellationToken))
        {
            return ItemRules.InheritRetention(content, scheduleId);
        }

        return content;
    }

    private async Task<ItemContext> BuildContextAsync(ItemContent c, CancellationToken cancellationToken)
    {
        DataTypeRef? type = null;
        if (c.DataTypeId is { } typeId)
        {
            var found = await db.DataTypes.AsNoTracking().Where(t => t.Id == typeId).FirstOrDefaultAsync(cancellationToken);
            type = found is null ? null : new DataTypeRef(found.Id, found.Name, found.IsActive, found.HasLength, found.HasPrecisionScale, found.IsNumeric);
        }

        CatalogueRef? classification = null;
        if (c.ClassificationId is { } classificationId)
        {
            var active = await db.ClassificationLevels.AsNoTracking().Where(x => x.Id == classificationId).Select(x => (bool?)x.IsActive).FirstOrDefaultAsync(cancellationToken);
            classification = active is { } a ? new CatalogueRef(classificationId, a) : null;
        }

        CatalogueRef? retention = null;
        if (c.RetentionScheduleId is { } retentionId)
        {
            var active = await db.RetentionSchedules.AsNoTracking().Where(x => x.Id == retentionId).Select(x => (bool?)x.IsActive).FirstOrDefaultAsync(cancellationToken);
            retention = active is { } a ? new CatalogueRef(retentionId, a) : null;
        }

        CatalogueRef? glossary = null;
        if (c.GlossaryTermId is { } glossaryId)
        {
            var active = await db.GlossaryTerms.AsNoTracking().Where(x => x.Id == glossaryId).Select(x => (bool?)x.IsActive).FirstOrDefaultAsync(cancellationToken);
            glossary = active is { } a ? new CatalogueRef(glossaryId, a) : null;
        }

        return new ItemContext(type, classification, retention, glossary, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime));
    }

    private async Task<DictionaryItem> LoadAsync(Guid id, string? rowVersion, CancellationToken cancellationToken)
    {
        var item = await db.DictionaryItems.Include(i => i.Revisions).FirstOrDefaultAsync(i => i.Id == id, cancellationToken)
            ?? throw new NotFoundException($"Item {id} was not found; it may have been deleted.");
        if (string.IsNullOrEmpty(rowVersion))
        {
            throw new RuleViolationException("R-ITEM-01", "The row version is required to change an existing field; reload it and try again.");
        }

        db.Entry(item).Property(nameof(Entity.RowVersion)).OriginalValue = Convert.FromBase64String(rowVersion);
        return item;
    }

    private async Task<List<string>> NamesInObjectAsync(Guid objectId, Guid excludeItemId, CancellationToken cancellationToken) =>
        await db.DictionaryItems.AsNoTracking().Where(i => i.ObjectId == objectId && i.Id != excludeItemId).Select(i => i.FieldName).ToListAsync(cancellationToken);

    private async Task EnsureNameFreeAsync(Guid objectId, string name, Guid? excludeItemId, string ruleId, CancellationToken cancellationToken)
    {
        var exists = await db.DictionaryItems.AsNoTracking().AnyAsync(i => i.ObjectId == objectId && i.FieldName == name && i.Id != excludeItemId, cancellationToken);
        if (exists)
        {
            throw new RuleViolationException(ruleId, $"The object already has a field named '{name}'.");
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
            throw new RuleViolationException(duplicateRule, "The object already has a field with this name.");
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private static ItemDetail Clone(ItemDetail d) => new()
    {
        Id = d.Id, ObjectId = d.ObjectId, ObjectName = d.ObjectName, FieldName = d.FieldName, LastReviewedOn = d.LastReviewedOn,
        LifecycleStatus = d.LifecycleStatus, RevisionState = d.RevisionState, RevisionNumber = d.RevisionNumber,
        IsEditable = d.IsEditable, CanDelete = d.CanDelete, RowVersion = d.RowVersion,
    };

    private static Expression<Func<Row, object?>>? SortKey(string? by) => by?.Trim().ToLowerInvariant() switch
    {
        "objectname" => r => r.ObjectName,
        "fieldlabel" => r => r.Revision!.FieldLabel,
        "requirement" => r => r.Revision!.Requirement,
        "containspii" => r => r.Revision!.ContainsPii,
        "iscriticaldataelement" => r => r.Revision!.IsCriticalDataElement,
        "revisionstate" => r => r.Revision!.State,
        "lifecyclestatus" => r => r.LifecycleStatus,
        _ => null,
    };
}
