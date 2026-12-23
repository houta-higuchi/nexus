using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Nexus.Iam.EntityFrameworkCore;

public sealed class DesignFactory : IDesignTimeDbContextFactory<IamDbContext>
{
    public DesignFactory()
    {
    }

    public IamDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<IamDbContext>().UseNpgsql().Options);
}
