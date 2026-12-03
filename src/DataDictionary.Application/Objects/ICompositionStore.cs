namespace DataDictionary.Application.Objects;

public interface ICompositionStore
{
    Task<ObjectRelations> RelationsAsync(Guid objectId, CancellationToken cancellationToken);

    /// <summary>Throws RuleViolationException (R-COMP-01 to 04, 06), NotFoundException or ConcurrencyConflictException.</summary>
    Task<ObjectRelations> AddAsync(CompositionEntry entry, CancellationToken cancellationToken);

    Task<ObjectRelations> UpdateAsync(CompositionEntry entry, CancellationToken cancellationToken);

    Task<ObjectRelations> RemoveAsync(Guid compositionId, string? rowVersion, CancellationToken cancellationToken);

    /// <summary>The object, its fields and the objects it contains as a tree, read-only data for the tree view.</summary>
    Task<ObjectTreeNode> TreeAsync(Guid objectId, bool includeUnapproved, CancellationToken cancellationToken);

    /// <summary>The object's own fields plus those of the objects it contains, tagged with the path (R-COMP-05). Read-only; nothing is changed.</summary>
    Task<IReadOnlyList<CanonicalField>> CanonicalListAsync(Guid objectId, bool includeUnapproved, CancellationToken cancellationToken);
}
