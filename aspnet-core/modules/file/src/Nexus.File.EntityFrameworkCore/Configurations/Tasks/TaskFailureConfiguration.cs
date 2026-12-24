using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Tasks;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Tasks;

[NexusConfiguration<FileDbContext>]
internal sealed class TaskFailureConfiguration : IEntityTypeConfiguration<TaskFailure>
{
    public TaskFailureConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<TaskFailure> builder)
    {
        builder.ToTable("TaskFailures");
        builder.ConfigureByConvention();
        builder.HasKey(f => new { f.TaskId, f.FileId });
        builder.HasOne<FileTask>().WithMany().HasForeignKey(f => f.TaskId);
    }
}
