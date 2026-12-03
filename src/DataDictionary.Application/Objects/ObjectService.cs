using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Security;
using DataDictionary.Domain.Common;

namespace DataDictionary.Application.Objects;

/// <summary>Use cases for objects (plan.md section 4.2). Deny by default; domain rule errors are translated for the UI and API.</summary>
public sealed class ObjectService(IObjectStore store, ICurrentUser user)
{
    private static readonly string[] ReadRoles = [Roles.Reader, Roles.Steward, Roles.Approver, Roles.Admin];
    private static readonly string[] SeeUnapprovedRoles = [Roles.Steward, Roles.Approver, Roles.Admin];
    private static readonly string[] WriteRoles = [Roles.Steward, Roles.Approver];

    public bool CanRead => user.IsAuthenticated && user.Roles.Any(r => ReadRoles.Contains(r));

    /// <summary>Create and edit Draft revisions, ownership, delete and restore. Admin deliberately cannot (separation of duties).</summary>
    public bool CanWrite => user.IsAuthenticated && user.Roles.Any(r => WriteRoles.Contains(r));

    private bool SeesUnapproved => user.IsAuthenticated && user.Roles.Any(r => SeeUnapprovedRoles.Contains(r));

    public Task<PagedResult<ObjectSummary>> ListAsync(PagedQuery query, bool includeDeleted = false, ObjectFilter? filter = null, CancellationToken cancellationToken = default)
    {
        RequireRead();
        return store.ListAsync(query, filter ?? ObjectFilter.None, SeesUnapproved, includeDeleted && CanWrite, cancellationToken);
    }

    public async Task<ObjectDetail> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        RequireRead();
        var detail = await store.GetAsync(id, SeesUnapproved, cancellationToken)
            ?? throw new NotFoundException($"Object {id} was not found.");
        detail.IsEditable = detail.IsEditable && CanWrite;
        detail.CanDelete = detail.CanDelete && CanWrite;
        return detail;
    }

    public Task<ObjectDetail> SaveAsync(ObjectDetail detail, CancellationToken cancellationToken = default)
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

    public Task<ObjectDetail> RestoreAsync(Guid id, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        return TranslateAsync(() => store.RestoreAsync(id, cancellationToken));
    }

    public Task<ObjectDetail> AddOwnerAsync(Guid objectId, OwnerEntry owner, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        return TranslateAsync(() => store.AddOwnerAsync(objectId, owner, cancellationToken));
    }

    public Task<ObjectDetail> RemoveOwnerAsync(Guid objectId, Guid ownerId, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        return TranslateAsync(() => store.RemoveOwnerAsync(objectId, ownerId, cancellationToken));
    }

    public Task<ObjectLookups> LookupsAsync(CancellationToken cancellationToken = default)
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
            throw new ForbiddenException("You do not have a role that can view objects.");
        }
    }

    private void RequireWrite()
    {
        if (!CanWrite)
        {
            throw new ForbiddenException("Your roles cannot change objects; Stewards and Approvers can.");
        }
    }
}
