using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace Api.Validation;

public static class DocumentFileValidator
{
    private static readonly Dictionary<string, (string ContentType, string MainPart, string MainType)> OfficeTypes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".docx"] = ("application/vnd.openxmlformats-officedocument.wordprocessingml.document",
                "/word/document.xml",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"),
            [".xlsx"] = ("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "/xl/workbook.xml",
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"),
            [".pptx"] = ("application/vnd.openxmlformats-officedocument.presentationml.presentation",
                "/ppt/presentation.xml",
                "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml")
        };

    public static string? Validate(string fileName, byte[] contents)
    {
        var extension = Path.GetExtension(fileName);
        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            var headerLength = Math.Min(contents.Length, 1024);
            return contents.AsSpan(0, headerLength).IndexOf("%PDF-"u8) >= 0
                ? null
                : "The file contents do not match a PDF file.";
        }

        if (OfficeTypes.TryGetValue(extension, out var officeType))
        {
            return IsExpectedOfficeFile(contents, officeType)
                ? null
                : $"The file contents do not match a valid {extension.ToUpperInvariant()} file.";
        }

        if (extension.Equals(".txt", StringComparison.OrdinalIgnoreCase))
        {
            return IsTextFile(contents) ? null : "The selected TXT file is not valid text.";
        }

        return "Only PDF, DOCX, XLSX, PPTX, and TXT files are allowed.";
    }

    public static string GetContentType(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        if (OfficeTypes.TryGetValue(extension, out var officeType)) return officeType.ContentType;
        return extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "text/plain";
    }

    private static bool IsExpectedOfficeFile(
        byte[] contents, (string ContentType, string MainPart, string MainType) expected)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(contents), ZipArchiveMode.Read);
            if (archive.GetEntry(expected.MainPart.TrimStart('/')) is null) return false;
            var contentTypesEntry = archive.GetEntry("[Content_Types].xml");
            if (contentTypesEntry is null || contentTypesEntry.Length > 1024 * 1024) return false;
            using var contentTypesStream = contentTypesEntry.Open();
            var contentTypes = XDocument.Load(contentTypesStream);
            return contentTypes.Root?.Elements()
                .Any(element => element.Name.LocalName == "Override"
                    && (string?)element.Attribute("PartName") == expected.MainPart
                    && (string?)element.Attribute("ContentType") == expected.MainType) == true;
        }
        catch (InvalidDataException)
        {
            return false;
        }
        catch (System.Xml.XmlException)
        {
            return false;
        }
    }

    private static bool IsTextFile(byte[] contents)
    {
        try
        {
            var encoding = new UTF8Encoding(false, true);
            var text = encoding.GetString(contents);
            if (text.Contains('\0')) return false;
            return !text.Any(character => char.IsControl(character)
                && character is not ('\r' or '\n' or '\t' or '\f'));
        }
        catch (DecoderFallbackException)
        {
            try
            {
                Encoding encoding;
                if (contents.AsSpan().StartsWith(Encoding.Unicode.GetPreamble()))
                    encoding = new UnicodeEncoding(false, true, true);
                else if (contents.AsSpan().StartsWith(Encoding.BigEndianUnicode.GetPreamble()))
                    encoding = new UnicodeEncoding(true, true, true);
                else
                    return false;

                var text = encoding.GetString(contents);
                return !text.Any(character => char.IsControl(character)
                    && character is not ('\r' or '\n' or '\t' or '\f'));
            }
            catch (ArgumentException)
            {
                return false;
            }
        }
    }
}
