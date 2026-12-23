using Volo.Abp.EntityFrameworkCore.DependencyInjection;

namespace Nexus.EntityFrameworkCore.Registration;

public delegate void NexusDbContextProvider(AbpDbContextConfigurationContext context);
