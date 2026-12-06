using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using PdfSharp;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

internal static class ImagePdfConverter
{
    private const int OrientationProperty = 0x0112;
    private static readonly XUnit Margin = XUnit.FromMillimeter(10);

    public static void Convert(IReadOnlyList<string> imagePaths, string outputPath, int? jpegQuality)
    {
        if (File.Exists(outputPath))
        {
            throw new IOException($"Файл «{outputPath}» уже существует. Укажите другое имя.");
        }

        string outputDirectory = Path.GetDirectoryName(outputPath)!;
        if (!Directory.Exists(outputDirectory))
        {
            throw new DirectoryNotFoundException($"Папка «{outputDirectory}» не найдена.");
        }

        using var document = new PdfDocument();
        foreach (string imagePath in imagePaths)
        {
            try
            {
                AddPhoto(document, imagePath, jpegQuality);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                ArgumentException or NotSupportedException or InvalidOperationException or ExternalException)
            {
                throw new IOException($"Не удалось обработать «{imagePath}». {error.Message}", error);
            }
        }

        // Publish only a complete PDF, without replacing an existing file.
        string temporaryPath = Path.Combine(outputDirectory, $".{Guid.NewGuid():N}.tmp");
        var temporaryFile = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write);
        try
        {
            using (temporaryFile)
            {
                document.Save(temporaryFile, closeStream: false);
            }

            File.Move(temporaryPath, outputPath);
        }
        finally
        {
            File.Delete(temporaryPath);
        }
    }

    private static void AddPhoto(PdfDocument document, string path, int? jpegQuality)
    {
        using var source = File.OpenRead(path);
        using var photo = Image.FromStream(source, useEmbeddedColorManagement: true, validateImageData: true);
        bool isJpeg = photo.RawFormat.Equals(ImageFormat.Jpeg);
        if (!isJpeg && !photo.RawFormat.Equals(ImageFormat.Png) && !photo.RawFormat.Equals(ImageFormat.Bmp))
        {
            throw new NotSupportedException("Поддерживаются только JPEG, PNG и BMP.");
        }

        ApplyExifOrientation(photo);
        using var pixels = new Bitmap(photo.Width, photo.Height, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(pixels))
        {
            graphics.Clear(Color.White);
            graphics.DrawImageUnscaled(photo, 0, 0);
        }

        using var encoded = new MemoryStream();
        if (isJpeg || jpegQuality.HasValue)
        {
            var jpegEncoder = ImageCodecInfo.GetImageEncoders().Single(codec => codec.FormatID == ImageFormat.Jpeg.Guid);
            using var options = new EncoderParameters(1);
            options.Param[0] = new EncoderParameter(Encoder.Quality, (long)(jpegQuality ?? 95));
            pixels.Save(encoded, jpegEncoder, options);
        }
        else
        {
            pixels.Save(encoded, ImageFormat.Png);
        }

        encoded.Position = 0;
        using var image = XImage.FromStream(encoded);
        var page = document.AddPage();
        page.Size = PageSize.A4;
        page.Orientation = image.PixelWidth > image.PixelHeight ? PageOrientation.Landscape : PageOrientation.Portrait;

        double scale = Math.Min(
            (page.Width.Point - 2 * Margin.Point) / image.PixelWidth,
            (page.Height.Point - 2 * Margin.Point) / image.PixelHeight);
        double width = image.PixelWidth * scale;
        double height = image.PixelHeight * scale;

        using var canvas = XGraphics.FromPdfPage(page);
        canvas.DrawImage(image, (page.Width.Point - width) / 2, (page.Height.Point - height) / 2, width, height);
    }

    private static void ApplyExifOrientation(Image photo)
    {
        if (!photo.PropertyIdList.Contains(OrientationProperty))
        {
            return;
        }

        byte[]? value = photo.GetPropertyItem(OrientationProperty)?.Value;
        var transform = value is { Length: >= 2 } ? BitConverter.ToUInt16(value) switch
        {
            2 => RotateFlipType.RotateNoneFlipX,
            3 => RotateFlipType.Rotate180FlipNone,
            4 => RotateFlipType.Rotate180FlipX,
            5 => RotateFlipType.Rotate90FlipX,
            6 => RotateFlipType.Rotate90FlipNone,
            7 => RotateFlipType.Rotate270FlipX,
            8 => RotateFlipType.Rotate270FlipNone,
            _ => RotateFlipType.RotateNoneFlipNone
        } : RotateFlipType.RotateNoneFlipNone;

        if (transform != RotateFlipType.RotateNoneFlipNone)
        {
            photo.RotateFlip(transform);
        }
    }
}
