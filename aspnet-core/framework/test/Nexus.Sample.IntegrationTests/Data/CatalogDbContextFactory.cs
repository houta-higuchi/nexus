using Microsoft.EntityFrameworkCore.Design;
using Nexus.EntityFrameworkCore.PostgreSql.Configuration;

namespace Nexus.Sample.IntegrationTests.Data;

public sealed class CatalogDbContextFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContextFactory()
    {
    }

    public CatalogDbContext CreateDbContext(string[] args) =>
        new CatalogDbContext(PostgreSqlOptions.ForDesignTime<CatalogDbContext>());
}
