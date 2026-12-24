using Volo.Abp.Domain.Entities;

namespace Nexus.File.Files;

public sealed class BlobThumbnail : Entity<Guid>
{
    private byte[]? _small;
    private byte[]? _medium;

    private BlobThumbnail()
    {
    }

    public byte[]? Small
    {
        get { return _small; }
        private set { _small = value; }
    }

    public byte[]? Medium
    {
        get { return _medium; }
        private set { _medium = value; }
    }

    public static bool Supports(string extension) =>
        extension.ToLowerInvariant() is ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif";

    public void Complete(byte[] small, byte[] medium)
    {
        Small = small;
        Medium = medium;
    }
}
