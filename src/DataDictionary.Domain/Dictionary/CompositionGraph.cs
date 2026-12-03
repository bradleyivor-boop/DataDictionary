using DataDictionary.Domain.Common;

namespace DataDictionary.Domain.Dictionary;

/// <summary>One "parent contains child under this role" link, as the graph rules see it.</summary>
public readonly record struct CompositionEdge(Guid ParentObjectId, Guid ChildObjectId, string RoleName);

/// <summary>One object reached while walking down from a root, with the dotted role path that led to it.</summary>
public readonly record struct WalkNode(Guid ObjectId, string Path, int Depth);

/// <summary>R-COMP-02 (no cycles) and the traversal behind the canonical list (R-COMP-05). Pure functions; nothing is mutated (D-11).</summary>
public static class CompositionGraph
{
    public const int MaxDepth = 10;

    /// <summary>Rejects the new link parent→child if the child already leads back to the parent, naming the whole loop.</summary>
    public static void EnsureNoCycle(IReadOnlyCollection<CompositionEdge> existing, Guid parentId, Guid childId, Func<Guid, string> nameOf)
    {
        var path = FindPath(existing, childId, parentId);
        if (path is null)
        {
            return;
        }

        var loop = string.Join(" → ", path.Select(nameOf).Append(nameOf(childId)));
        throw new RuleViolationException("R-COMP-02", $"This would create a cycle: {loop}.");
    }

    /// <summary>Depth-first walk from <paramref name="root"/>, with a depth limit so even bad data cannot loop forever.</summary>
    public static IEnumerable<WalkNode> Walk(Guid root, IReadOnlyCollection<CompositionEdge> edges)
    {
        var byParent = edges.ToLookup(e => e.ParentObjectId);
        var stack = new Stack<WalkNode>();
        stack.Push(new WalkNode(root, "", 0));
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            if (node.Depth >= MaxDepth)
            {
                continue;
            }

            foreach (var edge in byParent[node.ObjectId].Reverse())
            {
                var path = node.Path.Length == 0 ? edge.RoleName : $"{node.Path}.{edge.RoleName}";
                stack.Push(new WalkNode(edge.ChildObjectId, path, node.Depth + 1));
            }
        }
    }

    private static List<Guid>? FindPath(IReadOnlyCollection<CompositionEdge> edges, Guid from, Guid to)
    {
        var byParent = edges.ToLookup(e => e.ParentObjectId);
        var previous = new Dictionary<Guid, Guid>();
        var queue = new Queue<Guid>();
        var seen = new HashSet<Guid> { from };
        queue.Enqueue(from);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == to)
            {
                var path = new List<Guid> { current };
                while (previous.TryGetValue(path[0], out var before))
                {
                    path.Insert(0, before);
                }

                return path;
            }

            foreach (var edge in byParent[current])
            {
                if (seen.Add(edge.ChildObjectId))
                {
                    previous[edge.ChildObjectId] = current;
                    queue.Enqueue(edge.ChildObjectId);
                }
            }
        }

        return null;
    }
}
