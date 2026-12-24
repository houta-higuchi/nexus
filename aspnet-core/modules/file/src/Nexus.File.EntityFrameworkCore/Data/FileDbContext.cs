using Microsoft.EntityFrameworkCore;
using Nexus.EntityFrameworkCore.Mapping;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore;

[ConnectionStringName("File")]
public class FileDbContext : AbpDbContext<FileDbContext>
{
    public FileDbContext(DbContextOptions<FileDbContext> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyNexusConfigurations<FileDbContext>();
    }
}
