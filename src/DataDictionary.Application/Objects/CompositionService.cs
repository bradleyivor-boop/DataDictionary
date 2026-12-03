using DataDictionary.Application.Abstractions;
using DataDictionary.Application.Catalogues;
using DataDictionary.Application.Security;
using DataDictionary.Domain.Common;

namespace DataDictionary.Application.Objects;

/// <summary>Use cases for how objects contain each other: same permissions as objects (plan.md section 4.2).</summary>
public sealed class CompositionService(ICompositionStore store, ICurrentUser user)
{
    private static readonly string[] ReadRoles = [Roles.Reader, Roles.Steward, Roles.Approver, Roles.Admin];
    private static readonly string[] SeeUnapprovedRoles = [Roles.Steward, Roles.Approver, Roles.Admin];
    private static readonly string[] WriteRoles = [Roles.Steward, Roles.Approver];

    public bool CanRead => user.IsAuthenticated && user.Roles.Any(r => ReadRoles.Contains(r));

    public bool CanWrite => user.IsAuthenticated && user.Roles.Any(r => WriteRoles.Contains(r));

    private bool SeesUnapproved => user.IsAuthenticated && user.Roles.Any(r => SeeUnapprovedRoles.Contains(r));

    public async Task<ObjectRelations> RelationsAsync(Guid objectId, CancellationToken cancellationToken = default)
    {
        RequireRead();
        var relations = await store.RelationsAsync(objectId, cancellationToken);
        relations.CanEditStructure = relations.CanEditStructure && CanWrite;
        return relations;
    }

    public async Task<ObjectRelations> AddAsync(CompositionEntry entry, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        return await TranslateAsync(() => store.AddAsync(entry, cancellationToken));
    }

    public async Task<ObjectRelations> UpdateAsync(CompositionEntry entry, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        return await TranslateAsync(() => store.UpdateAsync(entry, cancellationToken));
    }

    public async Task<ObjectRelations> RemoveAsync(Guid compositionId, string? rowVersion, CancellationToken cancellationToken = default)
    {
        RequireWrite();
        return await TranslateAsync(() => store.RemoveAsync(compositionId, rowVersion, cancellationToken));
    }

    public Task<ObjectTreeNode> TreeAsync(Guid objectId, CancellationToken cancellationToken = default)
    {
        RequireRead();
        return store.TreeAsync(objectId, SeesUnapproved, cancellationToken);
    }

    public Task<IReadOnlyList<CanonicalField>> CanonicalListAsync(Guid objectId, CancellationToken cancellationToken = default)
    {
        RequireRead();
        return store.CanonicalListAsync(objectId, SeesUnapproved, cancellationToken);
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
