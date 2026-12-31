using Giretra.Web.Services;
using SkiaSharp;

namespace Giretra.Web.Tests.Services;

public class AvatarImageConverterTests
{
    private static MemoryStream Encode(int width, int height, SKEncodedImageFormat format, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(color);
        using var data = bitmap.Encode(format, 90);
        return new MemoryStream(data.ToArray());
    }

    private static SKBitmap Decode(byte[] bytes, out SKEncodedImageFormat format)
    {
        using var codec = SKCodec.Create(new MemoryStream(bytes));
        format = codec.EncodedFormat;
        return SKBitmap.Decode(codec);
    }

    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg)]
    [InlineData(SKEncodedImageFormat.Png)]
    [InlineData(SKEncodedImageFormat.Webp)]
    public void LargeImage_IsShrunkToFitAndEncodedAsWebP(SKEncodedImageFormat inputFormat)
    {
        using var input = Encode(1024, 512, inputFormat, SKColors.Red);

        var result = AvatarImageConverter.ConvertToWebP(input, 256, 75);

        using var output = Decode(result, out var format);
        Assert.Equal(SKEncodedImageFormat.Webp, format);
        Assert.Equal(256, output.Width);
        Assert.Equal(128, output.Height);
        var pixel = output.GetPixel(128, 64);
        Assert.InRange(pixel.Red, 240, 255);
        Assert.InRange(pixel.Green, 0, 15);
        Assert.InRange(pixel.Blue, 0, 15);
    }

    [Fact]
    public void SmallImage_IsNotUpscaled()
    {
        using var input = Encode(100, 60, SKEncodedImageFormat.Png, SKColors.Blue);

        var result = AvatarImageConverter.ConvertToWebP(input, 256, 75);

        using var output = Decode(result, out _);
        Assert.Equal(100, output.Width);
        Assert.Equal(60, output.Height);
    }

    [Fact]
    public void TransparentPng_KeepsTransparency()
    {
        using var input = Encode(64, 64, SKEncodedImageFormat.Png, SKColors.Transparent);

        var result = AvatarImageConverter.ConvertToWebP(input, 256, 75);

        using var output = Decode(result, out _);
        Assert.Equal(0, output.GetPixel(32, 32).Alpha);
    }

    [Fact]
    public void GarbageInput_Throws()
    {
        using var input = new MemoryStream("definitely not an image"u8.ToArray());

        Assert.Throws<InvalidDataException>(() => AvatarImageConverter.ConvertToWebP(input, 256, 75));
    }

    /// <summary>A 200x100 JPEG, red on the stored left half and blue on the right, tagged with an EXIF orientation.</summary>
    private static MemoryStream EncodeJpegWithOrientation(byte orientation)
    {
        using var bitmap = new SKBitmap(200, 100);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Blue);
            canvas.DrawRect(0, 0, 100, 100, new SKPaint { Color = SKColors.Red });
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 95);
        var jpeg = data.ToArray();

        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22,                         // APP1, length 34
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0x00, 0x2A, 0, 0, 0, 8,   // big-endian TIFF header, IFD0 at offset 8
            0x00, 0x01,                                     // one entry
            0x01, 0x12, 0x00, 0x03, 0, 0, 0, 1, 0x00, orientation, 0, 0, // Orientation (SHORT)
            0, 0, 0, 0                                      // no next IFD
        ];

        var stream = new MemoryStream();
        stream.Write(jpeg, 0, 2); // SOI
        stream.Write(exif);
        stream.Write(jpeg, 2, jpeg.Length - 2);
        stream.Position = 0;
        return stream;
    }

    [Theory]
    [InlineData(1, 200, 100, 50, 50)]   // upright: red stays on the left
    [InlineData(3, 200, 100, 150, 50)]  // rotated 180: red ends up on the right
    [InlineData(6, 100, 200, 50, 50)]   // rotate 90 CW to display: red ends up on top
    [InlineData(8, 100, 200, 50, 150)]  // rotate 90 CCW to display: red ends up at the bottom
    public void ExifOrientation_IsBakedIntoPixels(byte orientation, int width, int height, int redX, int redY)
    {
        using var input = EncodeJpegWithOrientation(orientation);

        var result = AvatarImageConverter.ConvertToWebP(input, 256, 90);

        using var output = Decode(result, out _);
        Assert.Equal(width, output.Width);
        Assert.Equal(height, output.Height);
        var red = output.GetPixel(redX, redY);
        Assert.True(red.Red > 200 && red.Blue < 60, $"expected red at ({redX},{redY}), got {red}");
        var blue = output.GetPixel(width - 1 - redX, height - 1 - redY);
        Assert.True(blue.Blue > 200 && blue.Red < 60, $"expected blue opposite, got {blue}");
    }
}
