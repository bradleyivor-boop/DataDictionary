using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Objects;
using DataDictionary.Domain.Common;
using DataDictionary.Domain.Dictionary;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace DataDictionary.Infrastructure.Persistence;

public sealed class CompositionStore(DataDictionaryDbContext db, DbGate gate) : ICompositionStore
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public CompositionStore(DataDictionaryDbContext db) : this(db, new DbGate())
    {
    }

    public Task<ObjectRelations> RelationsAsync(Guid objectId, CancellationToken cancellationToken) =>
        gate.RunAsync(() => RelationsCoreAsync(objectId, cancellationToken));

    public Task<ObjectRelations> AddAsync(CompositionEntry entry, CancellationToken cancellationToken) =>
        gate.RunAsync(() => AddCoreAsync(entry, cancellationToken));

    public Task<ObjectRelations> UpdateAsync(CompositionEntry entry, CancellationToken cancellationToken) =>
        gate.RunAsync(() => UpdateCoreAsync(entry, cancellationToken));

    public Task<ObjectRelations> RemoveAsync(Guid compositionId, string? rowVersion, CancellationToken cancellationToken) =>
        gate.RunAsync(() => RemoveCoreAsync(compositionId, rowVersion, cancellationToken));

    public Task<ObjectTreeNode> TreeAsync(Guid objectId, bool includeUnapproved, CancellationToken cancellationToken) =>
        gate.RunAsync(() => TreeCoreAsync(objectId, includeUnapproved, cancellationToken));

    public Task<IReadOnlyList<CanonicalField>> CanonicalListAsync(Guid objectId, bool includeUnapproved, CancellationToken cancellationToken) =>
        gate.RunAsync(() => CanonicalListCoreAsync(objectId, includeUnapproved, cancellationToken));

    private async Task<ObjectRelations> RelationsCoreAsync(Guid objectId, CancellationToken cancellationToken)
    {
        var rows = await db.ObjectCompositions.AsNoTracking()
            .Where(c => c.ParentObjectId == objectId || c.ChildObjectId == objectId)
            .OrderBy(c => c.RoleName).ToListAsync(cancellationToken);
        var ids = rows.SelectMany(r => new[] { r.ParentObjectId, r.ChildObjectId }).Distinct().ToList();
        var names = await db.DictionaryObjects.AsNoTracking().IgnoreQueryFilters().Where(o => ids.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Name, cancellationToken);

        CompositionEntry Map(ObjectComposition c) => new()
        {
            Id = c.Id, ParentObjectId = c.ParentObjectId, ParentName = names.GetValueOrDefault(c.ParentObjectId),
            ChildObjectId = c.ChildObjectId, ChildName = names.GetValueOrDefault(c.ChildObjectId), RoleName = c.RoleName,
            MinOccurs = c.MinOccurs, MaxOccurs = c.MaxOccurs, RowVersion = Convert.ToBase64String(c.RowVersion),
        };

        var obj = await db.DictionaryObjects.AsNoTracking().Include(o => o.Revisions).FirstOrDefaultAsync(o => o.Id == objectId, cancellationToken)
            ?? throw new NotFoundException($"Object {objectId} was not found.");
        var editable = true;
        try
        {
            obj.EnsureCanEditComposition();
        }
        catch (RuleViolationException)
        {
            editable = false;
        }

        return new ObjectRelations
        {
            Contains = rows.Where(r => r.ParentObjectId == objectId).Select(Map).ToList(),
            UsedBy = rows.Where(r => r.ChildObjectId == objectId).Select(Map).ToList(),
            CanEditStructure = editable,
        };
    }

    private async Task<ObjectRelations> AddCoreAsync(CompositionEntry entry, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var parent = await LoadObjectAsync(entry.ParentObjectId, cancellationToken);
        if (!await db.DictionaryObjects.AnyAsync(o => o.Id == entry.ChildObjectId, cancellationToken))
        {
            throw new RuleViolationException("R-COMP-01", "The object to contain does not exist.");
        }

        parent.EnsureCanEditComposition();
        var edges = await EdgesAsync(cancellationToken);
        var composition = ObjectComposition.Create(entry.ParentObjectId, entry.ChildObjectId, entry.RoleName, entry.MinOccurs, entry.MaxOccurs, edges);

        var names = await db.DictionaryObjects.AsNoTracking().ToDictionaryAsync(o => o.Id, o => o.Name, cancellationToken);
        CompositionGraph.EnsureNoCycle(edges, entry.ParentObjectId, entry.ChildObjectId, id => names.GetValueOrDefault(id, "(unknown)"));

        db.ObjectCompositions.Add(composition);
        await SaveChangesAsync(cancellationToken);
        return await RelationsCoreAsync(entry.ParentObjectId, cancellationToken);
    }

    private async Task<ObjectRelations> UpdateCoreAsync(CompositionEntry entry, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var composition = await LoadCompositionAsync(entry.Id, entry.RowVersion, cancellationToken);
        var parent = await LoadObjectAsync(composition.ParentObjectId, cancellationToken);
        parent.EnsureCanEditComposition();

        composition.Update(entry.RoleName, entry.MinOccurs, entry.MaxOccurs, await EdgesAsync(cancellationToken));
        await SaveChangesAsync(cancellationToken);
        return await RelationsCoreAsync(composition.ParentObjectId, cancellationToken);
    }

    private async Task<ObjectRelations> RemoveCoreAsync(Guid compositionId, string? rowVersion, CancellationToken cancellationToken)
    {
        db.ChangeTracker.Clear();
        var composition = await LoadCompositionAsync(compositionId, rowVersion, cancellationToken);
        var parent = await LoadObjectAsync(composition.ParentObjectId, cancellationToken);
        parent.EnsureCanEditComposition();

        composition.MarkDeleted();
        await SaveChangesAsync(cancellationToken);
        return await RelationsCoreAsync(composition.ParentObjectId, cancellationToken);
    }

    private async Task<IReadOnlyList<CanonicalField>> CanonicalListCoreAsync(Guid objectId, bool includeUnapproved, CancellationToken cancellationToken)
    {
        var edges = await EdgesAsync(cancellationToken);
        var walk = CompositionGraph.Walk(objectId, edges).ToList();
        var objectIds = walk.Select(w => w.ObjectId).Distinct().ToList();

        var objects = await db.DictionaryObjects.AsNoTracking().IgnoreQueryFilters().Where(o => objectIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Name, o.LifecycleStatus }).ToDictionaryAsync(o => o.Id, cancellationToken);
        if (!objects.ContainsKey(objectId))
        {
            throw new NotFoundException($"Object {objectId} was not found.");
        }

        var items = await db.DictionaryItems.AsNoTracking().Include(i => i.Revisions).Where(i => objectIds.Contains(i.ObjectId)).ToListAsync(cancellationToken);
        var types = await db.DataTypes.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(t => t.Id, t => t.Name, cancellationToken);
        var levels = await db.ClassificationLevels.AsNoTracking().IgnoreQueryFilters().ToDictionaryAsync(c => c.Id, c => c.Name, cancellationToken);

        var result = new List<CanonicalField>();
        foreach (var node in walk)
        {
            if (!objects.TryGetValue(node.ObjectId, out var obj))
            {
                continue;
            }

            foreach (var item in items.Where(i => i.ObjectId == node.ObjectId).OrderBy(i => i.FieldName))
            {
                var revision = includeUnapproved ? item.WorkingRevision ?? item.CurrentRevision : item.CurrentRevision;
                if (revision is null)
                {
                    continue;
                }

                result.Add(new CanonicalField(
                    node.Path, obj.Id, obj.Name, obj.LifecycleStatus == LifecycleStatus.Retired, item.Id, item.FieldName, revision.FieldLabel,
                    revision.DataTypeId is { } t && types.TryGetValue(t, out var tn) ? tn : revision.UnmappedTypeText,
                    revision.ClassificationId is { } c && levels.TryGetValue(c, out var cn) ? cn : null,
                    revision.Requirement.ToString(), revision.ContainsPii, revision.IsSpecialCategory));
            }
        }

        return result;
    }

    private async Task<ObjectTreeNode> TreeCoreAsync(Guid objectId, bool includeUnapproved, CancellationToken cancellationToken)
    {
        var links = await db.ObjectCompositions.AsNoTracking().ToListAsync(cancellationToken);
        var objectIds = CompositionGraph.Walk(objectId, links.Select(l => new CompositionEdge(l.ParentObjectId, l.ChildObjectId, l.RoleName)).ToList())
            .Select(w => w.ObjectId).Distinct().ToList();
        var objects = await db.DictionaryObjects.AsNoTracking().IgnoreQueryFilters().Where(o => objectIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Name, o.LifecycleStatus }).ToDictionaryAsync(o => o.Id, cancellationToken);
        if (!objects.ContainsKey(objectId))
        {
            throw new NotFoundException($"Object {objectId} was not found.");
        }

        var items = await db.DictionaryItems.AsNoTracking().Include(i => i.Revisions).Where(i => objectIds.Contains(i.ObjectId)).ToListAsync(cancellationToken);

        ObjectTreeNode Build(Guid id, ComposeInfo? link, string path, int depth)
        {
            var info = objects[id];
            var node = new ObjectTreeNode
            {
                ObjectId = id, ObjectName = info.Name, IsRetired = info.LifecycleStatus == LifecycleStatus.Retired, Path = path,
                Role = link?.Role, MinOccurs = link?.Min ?? 0, MaxOccurs = link?.Max,
            };
            foreach (var item in items.Where(i => i.ObjectId == id).OrderBy(i => i.FieldName))
            {
                var revision = includeUnapproved ? item.WorkingRevision ?? item.CurrentRevision : item.CurrentRevision;
                if (revision is not null)
                {
                    node.Fields.Add(new TreeField(item.Id, item.FieldName, revision.FieldLabel, revision.ContainsPii, revision.IsSpecialCategory, revision.State.ToString()));
                }
            }

            if (depth < CompositionGraph.MaxDepth)
            {
                foreach (var child in links.Where(l => l.ParentObjectId == id).OrderBy(l => l.RoleName).Where(l => objects.ContainsKey(l.ChildObjectId)))
                {
                    node.Children.Add(Build(child.ChildObjectId, new ComposeInfo(child.RoleName, child.MinOccurs, child.MaxOccurs),
                        path.Length == 0 ? child.RoleName : $"{path}.{child.RoleName}", depth + 1));
                }
            }

            return node;
        }

        return Build(objectId, null, "", 0);
    }

    private readonly record struct ComposeInfo(string Role, int Min, int? Max);

    private async Task<List<CompositionEdge>> EdgesAsync(CancellationToken cancellationToken) =>
        await db.ObjectCompositions.AsNoTracking().Select(c => new CompositionEdge(c.ParentObjectId, c.ChildObjectId, c.RoleName)).ToListAsync(cancellationToken);

    private async Task<DictionaryObject> LoadObjectAsync(Guid id, CancellationToken cancellationToken) =>
        await db.DictionaryObjects.Include(o => o.Revisions).FirstOrDefaultAsync(o => o.Id == id, cancellationToken)
            ?? throw new NotFoundException($"Object {id} was not found.");

    private async Task<ObjectComposition> LoadCompositionAsync(Guid id, string? rowVersion, CancellationToken cancellationToken)
    {
        var composition = await db.ObjectCompositions.FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new NotFoundException($"Composition {id} was not found; it may have been removed.");
        if (string.IsNullOrEmpty(rowVersion))
        {
            throw new RuleViolationException("R-COMP-03", "The row version is required to change an existing link; reload it and try again.");
        }

        db.Entry(composition).Property(nameof(Entity.RowVersion)).OriginalValue = Convert.FromBase64String(rowVersion);
        return composition;
    }

    private async Task SaveChangesAsync(CancellationToken cancellationToken)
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
            throw new RuleViolationException("R-COMP-03", "The parent already contains something under that role.");
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }
}
