namespace DataDictionary.Application.Catalogues;

/// <summary>Persistence port for the catalogues. Implemented in Infrastructure; rules are applied by the domain inside it.</summary>
public interface ICatalogueStore
{
    Task<PagedResult<CatalogueEntry>> ListAsync(CatalogueKind kind, PagedQuery query, CancellationToken cancellationToken);

    Task<CatalogueEntry?> GetAsync(CatalogueKind kind, Guid id, CancellationToken cancellationToken);

    /// <summary>Creates (Id empty) or updates. Throws RuleViolationException for a broken rule and ConcurrencyConflictException for a stale RowVersion.</summary>
    Task<CatalogueEntry> SaveAsync(CatalogueKind kind, CatalogueEntry entry, CancellationToken cancellationToken);

    /// <summary>Soft-deletes an unused entry. Throws RuleViolationException (R-CAT-01, R-DOM-01) when it is in use.</summary>
    Task DeleteAsync(CatalogueKind kind, Guid id, string? rowVersion, CancellationToken cancellationToken);

    /// <summary>Options for the parent/platform pickers: platforms for data types, domains for domains.</summary>
    Task<IReadOnlyList<LookupItem>> LookupAsync(CatalogueKind kind, CancellationToken cancellationToken);
}
