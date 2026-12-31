using SkiaSharp;

namespace Giretra.Web.Services;

/// <summary>
/// Normalizes an uploaded avatar: decodes it, applies its EXIF orientation, shrinks it to fit
/// a square box and re-encodes it as WebP.
/// </summary>
public static class AvatarImageConverter
{
    // A 5 MB upload can still declare enormous dimensions; refuse before allocating the pixels.
    private const long MaxSourcePixels = 64_000_000;

    /// <exception cref="InvalidDataException">The stream is not a decodable image.</exception>
    public static byte[] ConvertToWebP(Stream input, int maxDimension, int quality)
    {
        using var codec = SKCodec.Create(input)
                          ?? throw new InvalidDataException("Unsupported or corrupted image.");

        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0 || (long)info.Width * info.Height > MaxSourcePixels)
            throw new InvalidDataException("Image dimensions are out of range.");

        using var source = SKBitmap.Decode(codec)
                           ?? throw new InvalidDataException("Unsupported or corrupted image.");

        // The encoder drops EXIF, so the orientation has to be baked into the pixels.
        var origin = codec.EncodedOrigin;
        var swapsAxes = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var orientedWidth = swapsAxes ? source.Height : source.Width;
        var orientedHeight = swapsAxes ? source.Width : source.Height;

        // Shrink to fit, preserving aspect ratio; never upscale.
        var scale = Math.Min(1f, Math.Min(
            (float)maxDimension / orientedWidth,
            (float)maxDimension / orientedHeight));
        var targetWidth = Math.Max(1, (int)Math.Round(orientedWidth * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(orientedHeight * scale));

        using var target = new SKBitmap(
            new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(target))
        using (var image = SKImage.FromBitmap(source))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale((float)targetWidth / orientedWidth, (float)targetHeight / orientedHeight);
            var orientation = OrientationMatrix(origin, orientedWidth, orientedHeight);
            canvas.Concat(in orientation);
            // Mipmapped sampling keeps large downscales (phone photo -> 256 px) from aliasing.
            canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        using var encoded = target.Encode(SKEncodedImageFormat.Webp, quality)
                            ?? throw new InvalidDataException("Failed to encode image.");
        return encoded.ToArray();
    }

    /// <summary>Maps stored pixels to upright pixels; w/h are the upright dimensions.</summary>
    private static SKMatrix OrientationMatrix(SKEncodedOrigin origin, float w, float h) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, w, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, w, -1, 0, h, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, h, 0, 0, 1),
        _ => SKMatrix.Identity
    };
}
