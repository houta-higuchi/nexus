using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Tasks;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Tasks;

[NexusConfiguration<FileDbContext>]
internal sealed class FileTaskConfiguration : IEntityTypeConfiguration<FileTask>
{
    public FileTaskConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<FileTask> builder)
    {
        builder.ToTable("FileTasks");
        builder.ConfigureByConvention();
        builder.HasIndex(t => new { t.Type, t.Status });
    }
}
