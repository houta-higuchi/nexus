using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Organizations;

public sealed class OrganizationTree
{
    private readonly Dictionary<Guid, Organization> _nodes;

    public OrganizationTree(IEnumerable<Organization> nodes)
    {
        _nodes = nodes.ToDictionary(node => node.Id);
    }

    public Organization Add(Guid id, string name, string kind, Guid? parentId)
    {
        if (parentId.HasValue) Require(parentId.Value);
        var node = new Organization(id, name, kind, parentId);
        _nodes.Add(id, node);
        return node;
    }

    public void Move(Guid id, Guid? parentId)
    {
        var node = Require(id);
        var seen = new HashSet<Guid> { id };
        for (var cursor = parentId; cursor.HasValue; cursor = Require(cursor.Value).ParentId)
        {
            if (!seen.Add(cursor.Value))
                throw new BusinessException(OrganizationErrorCodes.Cycle);
        }
        node.ParentId = parentId;
    }

    public void Disable(Guid id, bool hasMembers)
    {
        var node = Require(id);
        if (hasMembers || _nodes.Values.Any(child => child.Enabled && child.ParentId == id))
            throw new BusinessException(OrganizationErrorCodes.InUse);
        node.Enabled = false;
    }

    public Organization Require(Guid id)
    {
        if (!_nodes.TryGetValue(id, out var node))
            throw new BusinessException(IamErrorCodes.Missing);
        if (!node.Enabled)
            throw new BusinessException(OrganizationErrorCodes.Disabled);
        return node;
    }
}
