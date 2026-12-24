namespace Nexus.File.Files;

public interface IThumbnailEncoder
{
    (byte[] Small, byte[] Medium) Encode(byte[] image);
}
