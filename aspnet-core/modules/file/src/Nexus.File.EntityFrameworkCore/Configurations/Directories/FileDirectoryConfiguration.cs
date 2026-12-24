using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.File.Directories;
using Nexus.File.Files;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.File.EntityFrameworkCore.Directories;

[NexusConfiguration<FileDbContext>]
internal sealed class FileDirectoryConfiguration : IEntityTypeConfiguration<FileDirectory>
{
    public FileDirectoryConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<FileDirectory> builder)
    {
        builder.ToTable("FileDirectories");
        builder.ConfigureByConvention();
        builder.HasOne<VirtualDirectory>().WithMany().HasForeignKey(d => d.DirectoryId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<StoredFile>().WithMany().HasForeignKey(d => d.FileId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(d => new { d.DirectoryId, d.FileId }).IsUnique();
    }
}
