using Microsoft.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Application.Tests.Labels;

public class LabelDbContext : AbpDbContext<LabelDbContext>
{
    public LabelDbContext(DbContextOptions<LabelDbContext> options) : base(options)
    {
    }

    public DbSet<Label> Labels
    {
        get { return Set<Label>(); }
    }
}
