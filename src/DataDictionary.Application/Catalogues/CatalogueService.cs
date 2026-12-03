using DataDictionary.Application.Abstractions;
using DataDictionary.Domain.Common;

namespace DataDictionary.Application.Catalogues;

/// <summary>Use cases for the catalogues. Checks the caller's roles (deny by default), then delegates to the store.</summary>
public sealed class CatalogueService(ICatalogueStore store, ICurrentUser user)
{
    public bool CanRead(CatalogueKind kind) => user.IsAuthenticated && CatalogueKinds.CanRead(kind, user.Roles);

    public bool CanWrite(CatalogueKind kind) => user.IsAuthenticated && CatalogueKinds.CanWrite(kind, user.Roles);

    public Task<PagedResult<CatalogueEntry>> ListAsync(CatalogueKind kind, PagedQuery query, CancellationToken cancellationToken = default)
    {
        RequireRead(kind);
        return store.ListAsync(kind, query, cancellationToken);
    }

    public async Task<CatalogueEntry> GetAsync(CatalogueKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        RequireRead(kind);
        return await store.GetAsync(kind, id, cancellationToken)
            ?? throw new NotFoundException($"{CatalogueKinds.Title(kind)} entry {id} was not found.");
    }

    public Task<CatalogueEntry> SaveAsync(CatalogueKind kind, CatalogueEntry entry, CancellationToken cancellationToken = default)
    {
        RequireWrite(kind);
        return TranslateAsync(() => store.SaveAsync(kind, entry, cancellationToken));
    }

    public async Task DeleteAsync(CatalogueKind kind, Guid id, string? rowVersion, CancellationToken cancellationToken = default)
    {
        RequireWrite(kind);
        await TranslateAsync(async () =>
        {
            await store.DeleteAsync(kind, id, rowVersion, cancellationToken);
            return true;
        });
    }

    public Task<IReadOnlyList<LookupItem>> LookupAsync(CatalogueKind kind, CancellationToken cancellationToken = default)
    {
        RequireRead(kind);
        return store.LookupAsync(kind, cancellationToken);
    }

    private static async Task<T> TranslateAsync<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (RuleViolationException ex)
        {
            throw new BusinessRuleException(ex.RuleId, ex.Message[(ex.RuleId.Length + 2)..]);
        }
    }

    private void RequireRead(CatalogueKind kind)
    {
        if (!CanRead(kind))
        {
            throw new ForbiddenException("You do not have a role that can view this catalogue.");
        }
    }

    private void RequireWrite(CatalogueKind kind)
    {
        if (!CanWrite(kind))
        {
            throw new ForbiddenException($"Your roles cannot change {CatalogueKinds.Title(kind).ToLowerInvariant()}.");
        }
    }
}
