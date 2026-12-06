using System.Runtime.InteropServices;
using System.Text;

Console.OutputEncoding = Encoding.UTF8;

if (args is ["-h"] or ["--help"])
{
    PrintUsage(Console.Out);
    return 0;
}

if (args.Length < 3 || args[0] is not ("-o" or "--output") ||
    string.IsNullOrWhiteSpace(args[1]) ||
    !string.Equals(Path.GetExtension(args[1]), ".pdf", StringComparison.OrdinalIgnoreCase))
{
    PrintUsage(Console.Error);
    return 2;
}

int? jpegQuality = null;
int inputStart = 2;
if (args[inputStart] == "--quality")
{
    if (args.Length <= inputStart + 1 ||
        !int.TryParse(args[inputStart + 1], out int quality) ||
        quality is < 1 or > 100)
    {
        Console.Error.WriteLine("Параметр --quality принимает целое число от 1 до 100.");
        return 2;
    }

    jpegQuality = quality;
    inputStart += 2;
}

if (inputStart < args.Length && args[inputStart] == "--")
{
    inputStart++;
}

string[] images = args[inputStart..];
if (images.Length == 0)
{
    PrintUsage(Console.Error);
    return 2;
}

try
{
    if (images.Length == 1 && Directory.Exists(images[0]))
    {
        string directory = images[0];
        images = Directory.EnumerateFiles(directory)
            .Where(path => Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp")
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (images.Length == 0)
        {
            Console.Error.WriteLine($"Ошибка: в папке «{directory}» нет файлов JPEG, PNG или BMP.");
            return 1;
        }
    }

    string outputPath = Path.GetFullPath(args[1]);
    ImagePdfConverter.Convert(images, outputPath, jpegQuality);
    Console.WriteLine($"Создан PDF ({images.Length} стр.): {outputPath}");
    return 0;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or
    ArgumentException or NotSupportedException or ExternalException)
{
    Console.Error.WriteLine($"Ошибка: {error.Message}");
    return 1;
}

static void PrintUsage(TextWriter writer)
{
    writer.WriteLine("""
        Конвертация фотографий в один PDF.

        dotnet run --project src/ImageToPdf -- -o <результат.pdf> [--quality <1–100>] <папка>
        dotnet run --project src/ImageToPdf -- -o <результат.pdf> [--quality <1–100>] <фото1> [<фото2> ...]

        -o, --output   Путь к новому PDF-файлу.
        --quality      Кодировать все фотографии как JPEG с указанным качеством.
        -h, --help     Показать справку.

        Форматы: JPEG, PNG, BMP.
        Файлы из папки сортируются по имени, вложенные папки пропускаются.
        При передаче списка файлов страницы идут в указанном порядке.
        """);
}
