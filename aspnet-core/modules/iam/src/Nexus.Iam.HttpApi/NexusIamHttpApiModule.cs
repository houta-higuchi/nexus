using Nexus.Iam.HttpApi.Authorization;
using Nexus.HttpApi;
using Nexus.HttpApi.Registration;
using Volo.Abp.Modularity;

namespace Nexus.Iam.HttpApi;

[DependsOn(typeof(NexusIamApplicationContractsModule),
    typeof(NexusHttpApiModule))]
public class NexusIamHttpApiModule : AbpModule
{
    public NexusIamHttpApiModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddScoped<FileQaMachineDecision>();
        context.Services.AddScoped<Machines.MachineDecision>();
        context.Services.AddScoped<AdminSession>();
        context.Services.AddScoped<UserTaskDecision>();
        context.Services.AddScoped<DelegationDecision>();
        context.Services.AddSingleton<AdminRoutes>();
        context.Services.AddScoped<FileVersionDecision>();
        context.Services.AddScoped<FileQaDelegatedDecision>();
        context.Services.AddScoped<FileQaDecision>();
        context.Services.AddScoped<GatewayDecision>();
        context.Services.AddScoped<AdminFilter>();
        context.Services.AddNexusControllers<NexusIamHttpApiModule>();
    }
}
