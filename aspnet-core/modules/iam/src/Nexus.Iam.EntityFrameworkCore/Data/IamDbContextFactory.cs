using Microsoft.EntityFrameworkCore.Design;
using Nexus.EntityFrameworkCore.PostgreSql.Configuration;

namespace Nexus.Iam.EntityFrameworkCore;

public sealed class IamDbContextFactory : IDesignTimeDbContextFactory<IamDbContext>
{
    public IamDbContextFactory()
    {
    }

    public IamDbContext CreateDbContext(string[] args) =>
        new(PostgreSqlOptions.ForDesignTime<IamDbContext>());
}
