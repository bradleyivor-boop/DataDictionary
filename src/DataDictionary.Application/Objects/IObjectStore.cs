using DataDictionary.Application.Catalogues;

namespace DataDictionary.Application.Objects;

/// <summary>Persistence port for objects. Rules are applied by the domain inside the implementation.</summary>
public interface IObjectStore
{
    /// <param name="includeUnapproved">Stewards and above see Draft and Proposed content; Readers see only approved content (plan.md section 4.2).</param>
    Task<PagedResult<ObjectSummary>> ListAsync(PagedQuery query, ObjectFilter filter, bool includeUnapproved, bool includeDeleted, CancellationToken cancellationToken);

    Task<ObjectDetail?> GetAsync(Guid id, bool includeUnapproved, CancellationToken cancellationToken);

    /// <summary>Creates (Id empty) or updates. Throws RuleViolationException or ConcurrencyConflictException.</summary>
    Task<ObjectDetail> SaveAsync(ObjectDetail detail, CancellationToken cancellationToken);

    Task DeleteAsync(Guid id, string? rowVersion, CancellationToken cancellationToken);

    Task<ObjectDetail> RestoreAsync(Guid id, CancellationToken cancellationToken);

    Task<ObjectDetail> AddOwnerAsync(Guid objectId, OwnerEntry owner, CancellationToken cancellationToken);

    Task<ObjectDetail> RemoveOwnerAsync(Guid objectId, Guid ownerId, CancellationToken cancellationToken);

    Task<ObjectLookups> LookupsAsync(CancellationToken cancellationToken);
}
