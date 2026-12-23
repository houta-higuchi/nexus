using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Nexus.EntityFrameworkCore.Mapping;

public static class NexusModelBuilderExtensions
{
    public static ModelBuilder ApplyNexusConfigurations<TContext>(this ModelBuilder builder,
        Assembly? assembly = null) where TContext : DbContext
    {
        assembly ??= typeof(TContext).Assembly;
        var configurations = assembly.DefinedTypes
            .Select(type => (Type: type.AsType(), Attribute: type.GetCustomAttribute<NexusConfigurationAttribute<TContext>>()))
            .Where(item => item.Attribute != null)
            .GroupBy(item => item.Attribute!.Order, item => item.Type)
            .OrderBy(group => group.Key);

        // 分组决定优先级，配置的构造和应用仍交给 EF Core。
        foreach (var group in configurations)
        {
            var types = group.ToHashSet();
            builder.ApplyConfigurationsFromAssembly(assembly, types.Contains);
        }
        return builder;
    }
}
