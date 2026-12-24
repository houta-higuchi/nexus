using Nexus.File.Errors;
using Nexus.File.Files;
using SkiaSharp;
using Volo.Abp;

namespace Nexus.File.Worker.Thumbnails;

internal sealed class ThumbnailEncoder : IThumbnailEncoder
{
    public ThumbnailEncoder()
    {
    }

    public (byte[] Small, byte[] Medium) Encode(byte[] image)
    {
        using var stream = new MemoryStream(image, writable: false);
        using var codec = SKCodec.Create(stream);
        if (codec == null || codec.EncodedFormat is not (SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png
            or SKEncodedImageFormat.Webp or SKEncodedImageFormat.Gif))
            throw new BusinessException(PreviewErrorCodes.Unsupported);
        if ((long)codec.Info.Width * codec.Info.Height > 24_000_000)
            throw new BusinessException(PreviewErrorCodes.TooLarge);
        using var bitmap = SKBitmap.Decode(codec) ?? throw new BusinessException(PreviewErrorCodes.Failed);
        return (Resize(bitmap, 48), Resize(bitmap, 192));
    }

    private static byte[] Resize(SKBitmap bitmap, int maximum)
    {
        var factor = Math.Min(1, (double)maximum / Math.Max(bitmap.Width, bitmap.Height));
        var size = new SKSizeI(Math.Max(1, (int)Math.Round(bitmap.Width * factor)),
            Math.Max(1, (int)Math.Round(bitmap.Height * factor)));
        using var scaled = bitmap.Resize(size, new SKSamplingOptions(SKFilterMode.Linear))
            ?? throw new BusinessException(PreviewErrorCodes.Failed);
        using var bytes = scaled.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new BusinessException(PreviewErrorCodes.Failed);
        return bytes.ToArray();
    }
}
