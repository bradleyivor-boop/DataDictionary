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

        public Guid? PlatformId { get; init; }

        public Guid? ClassificationId { get; init; }

        public Requirement Requirement { get; init; }

        public bool ContainsPii { get; init; }

        public SpecialCategory SpecialCategory { get; init; }

        public bool IsCriticalDataElement { get; init; }

        public RevisionState State { get; init; }
    }

    private async Task<PagedResult<ItemSummary>> ListAsyncCore(ItemQuery query, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken)
    {
        var items = includeDeleted ? db.DictionaryItems.IgnoreQueryFilters() : db.DictionaryItems;
        var source = items.AsNoTracking();

        // Optional filters are applied only when present. Writing them as "@p IS NULL OR column = @p" made SQL Server
        // evaluate every branch for every row (measured in the P1 performance check).
        if (!includeUnapproved)
        {
            source = source.Where(i => i.Revisions.Any(r => r.State == RevisionState.Approved));
        }

        if (query.ObjectId is { } objectFilter)
        {
            source = source.Where(i => i.ObjectId == objectFilter);
        }

        if (query.DataTypeId is { } typeFilter)
        {
            source = source.Where(i => i.Revisions.Any(r => r.State != RevisionState.Superseded && r.DataTypeId == typeFilter));
        }

        if (query.ClassificationId is { } classificationFilter)
        {
            source = source.Where(i => i.Revisions.Any(r => r.State != RevisionState.Superseded && r.ClassificationId == classificationFilter));
        }

        if (query.PlatformId is { } platformFilter)
        {
            source = source.Where(i => i.Revisions.Any(r => r.State != RevisionState.Superseded && r.PlatformId == platformFilter));
        }

        if (query.GlossaryTermId is { } glossaryFilter)
        {
            source = source.Where(i => i.Revisions.Any(r => r.State != RevisionState.Superseded && r.GlossaryTermId == glossaryFilter));
        }

        if (query.RetentionScheduleId is { } retentionFilter)
        {
            source = source.Where(i => i.Revisions.Any(r => r.State != RevisionState.Superseded && r.RetentionScheduleId == retentionFilter));
        }

        var search = query.Paging.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            // Two cheap scans combined, rather than one OR across both tables, which SQL Server planned as a scan with a lookup per row.
            var byName = source.Where(i => i.FieldName.Contains(search));
            var byLabel = source.Where(i => i.Revisions.Any(r => r.FieldLabel != null && r.FieldLabel.Contains(search)));
            source = byName.Union(byLabel);
        }

        // The revision a viewer sees: Draft/Proposed (or Approved) for stewards, Approved only for readers.
        System.Linq.Expressions.Expression<Func<DictionaryItemRevision, bool>> shown = includeUnapproved
            ? r => r.State != RevisionState.Superseded
            : r => r.State == RevisionState.Approved;

        // Stage 1 finds only the ids of the page: filter, sort and page on the cheapest possible query.
        // Stage 2 then loads full details for those few ids. (Projecting every column for every field and
        // sorting afterwards took over a second at 100,000 fields.)
        var total = await source.CountAsync(cancellationToken);
        var column = query.Paging.SortBy?.Trim().ToLowerInvariant();
        var desc = query.Paging.Descending;

        IOrderedQueryable<DictionaryItem> Order<TKey>(System.Linq.Expressions.Expression<Func<DictionaryItem, TKey>> key) =>
            desc ? source.OrderByDescending(key) : source.OrderBy(key);

        var ordered = column switch
        {
            "objectname" => Order(i => db.DictionaryObjects.Where(o => o.Id == i.ObjectId).Select(o => o.Name).FirstOrDefault()),
            "fieldlabel" => Order(i => i.Revisions.AsQueryable().Where(shown).OrderBy(r => r.State == RevisionState.Approved ? 1 : 0).Select(r => r.FieldLabel).FirstOrDefault()),
            "requirement" => Order(i => i.Revisions.AsQueryable().Where(shown).OrderBy(r => r.State == RevisionState.Approved ? 1 : 0).Select(r => (Requirement?)r.Requirement).FirstOrDefault()),
            "containspii" => Order(i => i.Revisions.AsQueryable().Where(shown).OrderBy(r => r.State == RevisionState.Approved ? 1 : 0).Select(r => (bool?)r.ContainsPii).FirstOrDefault()),
            "iscriticaldataelement" => Order(i => i.Revisions.AsQueryable().Where(shown).OrderBy(r => r.State == RevisionState.Approved ? 1 : 0).Select(r => (bool?)r.IsCriticalDataElement).FirstOrDefault()),
            "revisionstate" => Order(i => i.Revisions.AsQueryable().Where(shown).OrderBy(r => r.State == RevisionState.Approved ? 1 : 0).Select(r => (RevisionState?)r.State).FirstOrDefault()),
            "lifecyclestatus" => Order(i => i.LifecycleStatus),
            _ => column == "fieldname" ? Order(i => i.FieldName) : source.OrderBy(i => i.FieldName),
        };

        var pageIds = await ordered.ThenBy(i => i.Id).Skip(query.Paging.SafeSkip).Take(query.Paging.SafeTake).Select(i => i.Id).ToListAsync(cancellationToken);

        var loaded = await items.AsNoTracking().Include(i => i.Revisions).Where(i => pageIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, cancellationToken);
        var page = pageIds.Select(id => loaded[id]).ToList();

        Rev? Pick(DictionaryItem item)
        {
            var revision = item.Revisions
                .Where(r => includeUnapproved ? r.State != RevisionState.Superseded : r.State == RevisionState.Approved)
                .OrderBy(r => r.State == RevisionState.Approved ? 1 : 0)
                .FirstOrDefault();
            return revision is null ? null : new Rev
            {
                FieldLabel = revision.FieldLabel, PlatformId = revision.PlatformId, DataTypeId = revision.DataTypeId, ClassificationId = revision.ClassificationId, Requirement = revision.Requirement,
                ContainsPii = revision.ContainsPii, SpecialCategory = revision.SpecialCategory, IsCriticalDataElement = revision.IsCriticalDataElement, State = revision.State,
            };
        }

        var typeIds = page.SelectMany(i => i.Revisions.Select(r => r.DataTypeId)).Where(id => id is not null).Distinct().ToList();
        var classIds = page.SelectMany(i => i.Revisions.Select(r => r.ClassificationId)).Where(id => id is not null).Distinct().ToList();
        var objectIds = page.Select(i => i.ObjectId).Distinct().ToList();
        var typeNames = await db.DataTypes.AsNoTracking().IgnoreQueryFilters().Where(t => typeIds.Contains(t.Id)).ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);
        var classNames = await db.ClassificationLevels.AsNoTracking().IgnoreQueryFilters().Where(c => classIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);
        var objectNames = await db.DictionaryObjects.AsNoTracking().IgnoreQueryFilters().Where(o => objectIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Name, cancellationToken);
        var platformNames = await db.Platforms.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);

        return new PagedResult<ItemSummary>(page.Select(item =>
        {
            var revision = Pick(item);
            return new ItemSummary(
                item.Id, item.ObjectId, objectNames.GetValueOrDefault(item.ObjectId, ""), item.FieldName, revision?.FieldLabel,
                revision?.DataTypeId is { } t && typeNames.TryGetValue(t, out var tn) ? tn : null,
                revision?.ClassificationId is { } c && classNames.TryGetValue(c, out var cn) ? cn : null,
                revision?.Requirement.ToString() ?? "", revision?.ContainsPii ?? false,
                revision is { SpecialCategory: not SpecialCategory.None }, revision?.IsCriticalDataElement ?? false,
                revision?.State.ToString() ?? "", item.LifecycleStatus.ToString(), item.IsDeleted,
                revision?.PlatformId is { } p && platformNames.TryGetValue(p, out var pn) ? pn : null,
                Convert.ToBase64String(item.RowVersion));
        }).ToList(), total);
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
                t.LogicalType.ToString(), t.HasLength, t.HasPrecisionScale, t.PlatformId)).ToList(),
            ClassificationLevels = await db.ClassificationLevels.AsNoTracking().Where(c => c.IsActive).OrderBy(c => c.Rank).Select(c => new LookupItem(c.Id, c.Name)).ToListAsync(cancellationToken),
            RetentionSchedules = await db.RetentionSchedules.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.Name).Select(r => new LookupItem(r.Id, r.Name)).ToListAsync(cancellationToken),
            Platforms = await db.Platforms.AsNoTracking().Where(p => p.IsActive).OrderBy(p => p.Name).Select(p => new LookupItem(p.Id, p.Name)).ToListAsync(cancellationToken),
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
        detail.PlatformName = content.PlatformId is { } platformKey ? await NameAsync(db.Platforms, platformKey, cancellationToken) : null;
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
            type = found is null ? null : new DataTypeRef(found.Id, found.Name, found.IsActive, found.HasLength, found.HasPrecisionScale, found.IsNumeric, found.PlatformId);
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

        CatalogueRef? platform = null;
        if (c.PlatformId is { } platformId)
        {
            var active = await db.Platforms.AsNoTracking().Where(x => x.Id == platformId).Select(x => (bool?)x.IsActive).FirstOrDefaultAsync(cancellationToken);
            platform = active is { } a ? new CatalogueRef(platformId, a) : null;
        }

        return new ItemContext(type, classification, retention, glossary, DateOnly.FromDateTime(clock.UtcNow.UtcDateTime)) { Platform = platform };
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
}
