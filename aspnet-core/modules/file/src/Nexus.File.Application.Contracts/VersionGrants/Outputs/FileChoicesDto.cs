using Nexus.File.FileReads;

namespace Nexus.File.VersionGrants;

public sealed class FileChoicesDto
{
    private readonly FileMetadataDto[] items;
    private readonly string? nextCursor;

    public FileChoicesDto(FileMetadataDto[] items, string? nextCursor)
    {
        this.items = items;
        this.nextCursor = nextCursor;
    }

    public FileMetadataDto[] Items { get { return items; } }
    public string? NextCursor { get { return nextCursor; } }
}
