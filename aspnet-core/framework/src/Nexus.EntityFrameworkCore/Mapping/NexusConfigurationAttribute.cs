using Microsoft.EntityFrameworkCore;

namespace Nexus.EntityFrameworkCore.Mapping;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class NexusConfigurationAttribute<TContext> : Attribute where TContext : DbContext
{
    private readonly int _order;

    public NexusConfigurationAttribute(int order = 0)
    {
        _order = order;
    }

    public int Order
    {
        get { return _order; }
    }
}
