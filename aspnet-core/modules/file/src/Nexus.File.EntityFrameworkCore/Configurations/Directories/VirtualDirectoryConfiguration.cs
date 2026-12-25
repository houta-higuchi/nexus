using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Directories;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Directories;

[NexusConfiguration<FileDbContext>]
internal sealed class VirtualDirectoryConfiguration : IEntityTypeConfiguration<VirtualDirectory>
{
    public VirtualDirectoryConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<VirtualDirectory> builder)
    {
        builder.ToTable("Directories");
        builder.ConfigureByConvention();
        builder.Property(d => d.ManuallyConfigured).HasDefaultValue(false);
        builder.Property(d => d.Name).UseCollation("C").HasMaxLength(512);
        builder.HasOne<VirtualDirectory>().WithMany().HasForeignKey(d => d.ParentId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(d => new { d.ParentId, d.Name }).IsUnique().AreNullsDistinct(false);
    }
}
