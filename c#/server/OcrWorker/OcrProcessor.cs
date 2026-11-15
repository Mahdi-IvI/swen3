using System.IO.Compression;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace OcrWorker;

public sealed class OcrProcessor
{
    private static readonly HashSet<string> ImageExtensions =
        [".png", ".jpg", ".jpeg", ".tif", ".tiff", ".bmp", ".gif", ".webp"];

    public async Task<string> ExtractTextAsync(
        string fileName, byte[] contents, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (extension == ".docx") return ExtractDocxText(contents);
        if (extension != ".pdf" && !ImageExtensions.Contains(extension))
        {
            throw new NotSupportedException($"OCR is not supported for '{extension}' files.");
        }

        var workDirectory = Path.Combine(Path.GetTempPath(), $"swen3-ocr-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workDirectory);
        try
        {
            var inputPath = Path.Combine(workDirectory, $"input{extension}");
            await File.WriteAllBytesAsync(inputPath, contents, cancellationToken);

            IReadOnlyList<string> imagePaths = extension == ".pdf"
                ? await RenderPdfPagesAsync(inputPath, workDirectory, cancellationToken)
                : [inputPath];

            var result = new StringBuilder();
            foreach (var imagePath in imagePaths)
            {
                var text = await RunProcessAsync("tesseract",
                    [imagePath, "stdout", "-l", "deu+eng", "--psm", "3"], cancellationToken);
                if (result.Length > 0) result.AppendLine();
                result.Append(text);
                if (result.Length > 2_000_000)
                {
                    result.Length = 2_000_000;
                    break;
                }
            }

            return result.ToString();
        }
        finally
        {
            try { Directory.Delete(workDirectory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string ExtractDocxText(byte[] contents)
    {
        using var archive = new ZipArchive(new MemoryStream(contents), ZipArchiveMode.Read);
        var documentEntry = archive.GetEntry("word/document.xml")
            ?? throw new InvalidDataException("The DOCX file has no document content.");
        using var documentStream = documentEntry.Open();
        var document = XDocument.Load(documentStream);
        XNamespace word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        return string.Join(Environment.NewLine, document.Descendants(word + "p")
            .Select(paragraph => string.Concat(paragraph.Descendants(word + "t").Select(text => text.Value))))
            .Trim();
    }

    private static async Task<IReadOnlyList<string>> RenderPdfPagesAsync(
        string pdfPath, string workDirectory, CancellationToken cancellationToken)
    {
        var info = await RunProcessAsync("pdfinfo", [pdfPath], cancellationToken);
        var pageMatch = Regex.Match(info, @"(?m)^Pages:\s+(\d+)\s*$");
        if (!pageMatch.Success || !int.TryParse(pageMatch.Groups[1].Value,
                CultureInfo.InvariantCulture, out var pageCount) || pageCount < 1)
        {
            throw new InvalidDataException("Could not determine the PDF page count.");
        }
        if (pageCount > 100)
        {
            throw new NotSupportedException("OCR is limited to PDF files with at most 100 pages.");
        }

        var prefix = Path.Combine(workDirectory, "page");
        await RunProcessAsync("pdftoppm",
            ["-png", "-r", "200", "-f", "1", "-l", pageCount.ToString(CultureInfo.InvariantCulture),
                pdfPath, prefix], cancellationToken);
        return Directory.GetFiles(workDirectory, "page-*.png")
            .OrderBy(path => PageNumber(path))
            .ToArray();
    }

    private static int PageNumber(string path)
    {
        var match = Regex.Match(Path.GetFileNameWithoutExtension(path), @"-(\d+)$");
        return match.Success && int.TryParse(match.Groups[1].Value, out var page) ? page : int.MaxValue;
    }

    private static async Task<string> RunProcessAsync(
        string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments) startInfo.ArgumentList.Add(argument);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Could not start {fileName}.");
        var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        if (process.ExitCode != 0)
        {
            throw new InvalidDataException($"{fileName} failed: {stderr.Trim()}");
        }

        return stdout;
    }
}
