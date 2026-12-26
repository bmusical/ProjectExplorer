using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using UglyToad.PdfPig;

namespace ProjectExplorer.Core.Services;

/// <summary>
/// Reads plain text from PDF and Office Open XML files.
/// </summary>
public static class DocumentTextExtractor
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".docx", ".xlsx", ".pptx"
    };

    public static bool IsSupported(string path) =>
        SupportedExtensions.Contains(Path.GetExtension(path));

    public static string? TryExtract(string path)
    {
        try
        {
            return Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".pdf" => ExtractPdf(path),
                ".docx" => ExtractDocx(path),
                ".xlsx" => ExtractXlsx(path),
                ".pptx" => ExtractPptx(path),
                _ => null
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string ExtractPdf(string path)
    {
        var text = new StringBuilder();
        using var document = PdfDocument.Open(path);
        foreach (var page in document.GetPages())
        {
            if (text.Length > 0)
                text.AppendLine();
            text.Append(page.Text);
        }

        return text.ToString();
    }

    private static string ExtractDocx(string path)
    {
        using var document = WordprocessingDocument.Open(path, false);
        return document.MainDocumentPart?.Document?.Body?.InnerText ?? "";
    }

    private static string ExtractXlsx(string path)
    {
        using var document = SpreadsheetDocument.Open(path, false);
        var workbook = document.WorkbookPart;
        if (workbook is null)
            return "";

        var shared = workbook.SharedStringTablePart?.SharedStringTable;
        var text = new StringBuilder();
        foreach (var sheet in workbook.WorksheetParts)
        {
            foreach (var cell in sheet.Worksheet.Descendants<Cell>())
            {
                var value = CellText(cell, shared);
                if (string.IsNullOrWhiteSpace(value))
                    continue;
                if (text.Length > 0)
                    text.Append(' ');
                text.Append(value);
            }
        }

        return text.ToString();
    }

    private static string ExtractPptx(string path)
    {
        using var document = PresentationDocument.Open(path, false);
        var presentation = document.PresentationPart;
        if (presentation is null)
            return "";

        var text = new StringBuilder();
        foreach (var slide in presentation.SlideParts)
        {
            var slideText = slide.Slide?.InnerText;
            if (string.IsNullOrWhiteSpace(slideText))
                continue;
            if (text.Length > 0)
                text.AppendLine();
            text.Append(slideText);
        }

        return text.ToString();
    }

    private static string CellText(Cell cell, SharedStringTable? shared)
    {
        var raw = cell.CellValue?.InnerText ?? cell.InnerText;
        if (cell.DataType?.Value == CellValues.SharedString
            && int.TryParse(raw, out var index)
            && shared is not null
            && index >= 0
            && index < shared.ChildElements.Count)
        {
            return shared.ElementAt(index).InnerText;
        }

        return raw;
    }
}
