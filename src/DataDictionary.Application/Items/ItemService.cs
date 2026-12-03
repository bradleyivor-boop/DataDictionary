using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Security;
using DataDictionary.Domain.Common;

namespace DataDictionary.Application.Items;

/// <summary>Use cases for dictionary items (plan.md section 4.2): the same permissions as objects.</summary>
public sealed class ItemService(IItemStore store, ICurrentUser user)
{
    private static readonly string[] ReadRoles = [Roles.Reader, Roles.Steward, Roles.Approver, Roles.Admin];
    private static readonly string[] SeeUnapprovedRoles = [Roles.Steward, Roles.Approver, Roles.Admin];
    private static readonly string[] WriteRoles = [Roles.Steward, Roles.Approver];

    public bool CanRead => user.IsAuthenticated && user.Roles.Any(r => ReadRoles.Contains(r));

    public bool CanWrite => user.IsAuthenticated && user.Roles.Any(r => WriteRoles.Contains(r));

    private bool SeesUnapproved => user.IsAuthenticated && user.Roles.Any(r => SeeUnapprovedRoles.Contains(r));

    public Task<PagedResult<ItemSummary>> ListAsync(ItemQuery query, bool includeDeleted = false, CancellationToken cancellationToken = default)
    {
        RequireRead();
        return store.ListAsync(query, SeesUnapproved, includeDeleted && CanWrite, cancellationToken);
    }

    public async Task<ItemDetail> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        RequireRead();
        var detail = await store.GetAsync(id, SeesUnapproved, cancellationToken)
            ?? throw new NotFoundException($"Item {id} was not found.");
        detail.IsEditable = detail.IsEditable && CanWrite;
        detail.CanDelete = detail.CanDelete && CanWrite;
        return detail;
    }

    /// <summary>Live feedback for the form: normalised values and all findings, nothing saved.</summary>
    public Task<ItemDetail> PreviewAsync(ItemDetail detail, string? changedField = null, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        return TranslateAsync(() => store.PreviewAsync(detail, changedField, cancellationToken));
    }

    public Task<ItemDetail> SaveAsync(ItemDetail detail, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        return TranslateAsync(() => store.SaveAsync(detail, cancellationToken));
    }

    public async Task DeleteAsync(Guid id, string? rowVersion, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        await TranslateAsync(async () =>
        {
            await store.DeleteAsync(id, rowVersion, cancellationToken);
            return true;
        });
    }

    public Task<ItemDetail> RestoreAsync(Guid id, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        return TranslateAsync(() => store.RestoreAsync(id, cancellationToken));
    }

    public Task<ItemLookups> LookupsAsync(CancellationToken cancellationToken = default)
    {
        RequireRead();
        return store.LookupsAsync(cancellationToken);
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

    private void RequireRead()
    {
        if (!CanRead)
        {
            throw new ForbiddenException("You do not have a role that can view fields.");
        }
    }

    private void RequireWrite()
    {
        if (!CanWrite)
        {
            throw new ForbiddenException("Your roles cannot change fields; Stewards and Approvers can.");
        }
    }
}
