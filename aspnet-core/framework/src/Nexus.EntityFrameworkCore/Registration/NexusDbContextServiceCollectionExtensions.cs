using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.DependencyInjection;

namespace Nexus.EntityFrameworkCore.Registration;

public static class NexusDbContextServiceCollectionExtensions
{
    public static IServiceCollection AddNexusDbContext<TContext>(this IServiceCollection services,
        Action<IAbpDbContextRegistrationOptionsBuilder>? configure = null)
        where TContext : AbpDbContext<TContext>
    {
        services.AddAbpDbContext<TContext>(options =>
        {
            options.AddDefaultRepositories();
            configure?.Invoke(options);
        });
        return services.ConfigureNexusDbContext<TContext>();
    }

    // 已由 ABP 模块注册的上下文只需要配置提供程序，保留原仓储绑定。
    public static IServiceCollection ConfigureNexusDbContext<TContext>(this IServiceCollection services)
        where TContext : AbpDbContext<TContext>
    {
        services.AddOptions<AbpDbContextOptions>().Configure<NexusDbContextProvider>((options, provider) =>
            options.Configure<TContext>(context => provider(context)));
        return services;
    }
}
