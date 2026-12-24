using Microsoft.EntityFrameworkCore.Design;
using Nexus.EntityFrameworkCore.PostgreSql.Configuration;

namespace Nexus.File.EntityFrameworkCore;

public sealed class FileDbContextFactory : IDesignTimeDbContextFactory<FileDbContext>
{
    public FileDbContextFactory()
    {
    }

    public FileDbContext CreateDbContext(string[] args) =>
        new FileDbContext(PostgreSqlOptions.ForDesignTime<FileDbContext>());
}
