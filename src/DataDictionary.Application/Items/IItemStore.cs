using DataDictionary.Application.Catalogues;

namespace DataDictionary.Application.Items;

/// <summary>Persistence port for items. Rules are applied by the domain inside the implementation.</summary>
public interface IItemStore
{
    Task<PagedResult<ItemSummary>> ListAsync(ItemQuery query, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken);

    Task<ItemDetail?> GetAsync(Guid id, bool includeUnapproved, CancellationToken cancellationToken);

    /// <summary>Applies the rules to the content without saving: returns it normalised (requirement matrix, PII clearing) with every finding.</summary>
    /// <param name="changedField">The field the user just changed, if any: switching Contains PII off clears its categories (R-ITEM-07).</param>
    Task<ItemDetail> PreviewAsync(ItemDetail detail, string? changedField, CancellationToken cancellationToken);

    /// <summary>Creates (Id empty) or updates. Throws RuleViolationException for the first broken rule, ConcurrencyConflictException for a stale RowVersion.</summary>
    Task<ItemDetail> SaveAsync(ItemDetail detail, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, string? rowVersion, CancellationToken cancellationToken);

    Task<ItemDetail> RestoreAsync(Guid id, CancellationToken cancellationToken);

    Task<ItemLookups> LookupsAsync(CancellationToken cancellationToken);
}
