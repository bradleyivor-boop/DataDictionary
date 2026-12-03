using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Catalogues;

/// <summary>One domain as seen by the tree rules: just its identity, parent and name.</summary>
public readonly record struct DomainNode(Guid Id, Guid? ParentId, string Name);

/// <summary>R-DOM-01: sibling names unique, no cycles, depth at most 5, a domain with objects cannot be deleted.</summary>
public static class DomainTree
{
    public const int MaxDepth = 5;

    /// <summary>Checks that the domain may sit under <paramref name="parentId"/> with <paramref name="name"/>. A new domain has Guid.Empty until saved.</summary>
    public static void EnsurePlacement(IReadOnlyCollection<DomainNode> existing, Guid domainId, Guid? parentId, string name)
    {
        var byId = existing.ToDictionary(n => n.Id);

        if (parentId is { } parent && !byId.ContainsKey(parent))
        {
            throw new RuleViolationException("R-DOM-01", "The parent domain does not exist.");
        }

        var depthAbove = 0;
        for (var cursor = parentId; cursor is { } id; cursor = byId[id].ParentId)
        {
            if (id == domainId)
            {
                throw new RuleViolationException("R-DOM-01", "A domain cannot be placed under itself or one of its own sub-domains.");
            }

            depthAbove++;
        }

        var clash = existing.Any(n => n.Id != domainId && n.ParentId == parentId
                                       && string.Equals(n.Name, name, StringComparison.OrdinalIgnoreCase));
        if (clash)
        {
            throw new RuleViolationException("R-DOM-01", $"A sibling domain named '{name}' already exists.");
        }

        var depth = depthAbove + 1 + SubtreeHeight(existing, domainId);
        if (depth > MaxDepth)
        {
            throw new RuleViolationException("R-DOM-01", $"The domain tree may be at most {MaxDepth} levels deep; this placement would make it {depth}.");
        }
    }

    public static void EnsureCanDelete(string name, int objectCount)
    {
        if (objectCount > 0)
        {
            throw new RuleViolationException("R-DOM-01", $"Domain '{name}' has {objectCount} object(s); deactivate or move them instead of deleting.");
        }
    }

    private static int SubtreeHeight(IReadOnlyCollection<DomainNode> existing, Guid domainId)
    {
        if (domainId == Guid.Empty)
        {
            return 0;
        }

        var children = existing.Where(n => n.ParentId == domainId).Select(n => n.Id).ToList();
        return children.Count == 0 ? 0 : 1 + children.Max(child => SubtreeHeight(existing, child));
    }
}
