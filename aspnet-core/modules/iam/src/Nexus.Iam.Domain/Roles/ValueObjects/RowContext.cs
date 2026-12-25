using Nexus.Iam.Organizations;

namespace Nexus.Iam.Roles;

public sealed class RowContext
{
    private readonly Dictionary<Guid, Organization> nodes;
    private readonly ILookup<Guid?, Guid> children;
    private readonly Guid actor;
    private readonly Guid? primary;
    private readonly DateOnly businessDate;
    private static readonly TimeZoneInfo BusinessZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");

    public RowContext(Guid actor, Guid? primary, IEnumerable<Organization> organizations, TimeProvider clock)
    {
        businessDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), BusinessZone).DateTime);
        this.actor = actor;
        nodes = organizations.Where(o => o.Enabled).ToDictionary(o => o.Id);
        children = nodes.Values.ToLookup(o => o.ParentId, o => o.Id);
        this.primary = primary.HasValue && nodes.ContainsKey(primary.Value) ? primary : null;
    }

    internal DateOnly BusinessDate { get { return businessDate; } }
    public IEnumerable<Guid> Organizations { get { return nodes.Keys; } }
    public Guid Actor { get { return actor; } }
    public Guid? Primary { get { return primary; } }

    internal Guid? Factory(Guid? assignment)
    {
        var visited = new HashSet<Guid>();
        while (assignment is Guid id && visited.Add(id) && nodes.TryGetValue(id, out var node))
        {
            if (node.Kind == "工厂") return id;
            assignment = node.ParentId;
        }
        return null;
    }

    public bool AffectsMembership(Guid moved, Guid? parent, Guid[] memberships)
    {
        // Moving an ancestor can change a dynamic factory binding. Attaching a branch
        // anywhere below a membership can enlarge its subtree.
        if (memberships.Length == 0) return false;
        if (Subtree(moved).Intersect(memberships).Any()) return true;
        var seen = new HashSet<Guid>();
        while (parent is Guid id)
        {
            if (memberships.Contains(id) || !seen.Add(id) || !nodes.TryGetValue(id, out var node)) return true;
            parent = node.ParentId;
        }
        return false;
    }

    public Guid[] Subtree(Guid? root)
    {
        if (root == null || !nodes.ContainsKey(root.Value)) return [];
        var pending = new Queue<Guid>();
        pending.Enqueue(root.Value);
        var visited = new HashSet<Guid>();
        while (pending.TryDequeue(out var node))
        {
            if (!visited.Add(node)) continue;
            foreach (var child in children[node]) pending.Enqueue(child);
        }
        return visited.ToArray();
    }
}
