using Microsoft.EntityFrameworkCore;
using Nexus.EntityFrameworkCore.Mapping;
using Volo.Abp.AuditLogging.EntityFrameworkCore;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.SettingManagement.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore;

internal static class IamDbContextModelBuilderExtensions
{
    internal static void ConfigureIam(this ModelBuilder builder)
    {
        builder.ConfigureIdentity();
        builder.ConfigureOpenIddict();
        builder.ConfigurePermissionManagement();
        builder.ConfigureSettingManagement();
        builder.ConfigureAuditLogging();
        builder.ApplyNexusConfigurations<IamDbContext>();
    }
}
