using Microsoft.EntityFrameworkCore;
using Nexus.Iam.EntityFrameworkCore.Applications;
using Nexus.Iam.EntityFrameworkCore.Registration;
using Nexus.Iam.EntityFrameworkCore.Sessions;
using Nexus.Iam.EntityFrameworkCore.Users;

namespace Nexus.Iam.EntityFrameworkCore;

internal static class IamDbContextModelBuilderExtensions
{
    internal static void ConfigureIam(this ModelBuilder builder)
    {
        builder.ApplyConfiguration(new IdentityUserConfiguration());
        builder.ApplyConfiguration(new OpenIddictApplicationConfiguration());
        builder.ApplyConfiguration(new UnifiedSessionConfiguration());
        builder.ApplyConfiguration(new BusinessApplicationConfiguration());
    }
}
