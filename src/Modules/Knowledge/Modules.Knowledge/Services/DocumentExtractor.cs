using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;

namespace GhaylAI.Modules.Knowledge.Services;

public sealed record ExtractedSection(string Text, int? PageNumber, string Section);

public sealed partial class DocumentExtractor(IOptions<KnowledgeOptions> options, ILocalOcrService? ocr = null)
{
    private static readonly string[] Formats = ["txt", "md", "docx", "pdf"];
    private static readonly string[] ImageFormats = ["png", "jpg", "jpeg"];
    private static readonly string[] AllFormats = [.. Formats, .. ImageFormats];
    private static readonly XNamespace WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    public static IReadOnlyList<string> SupportedFormats => Formats;
    public static IReadOnlyList<string> FormatsWithOcr => AllFormats;

    public async Task<IReadOnlyList<ExtractedSection>> ExtractAsync(Stream input, string fileName, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fileName);
        string extension = Path.GetExtension(fileName);
        bool image = ImageFormats.Contains(extension.TrimStart('.'), StringComparer.OrdinalIgnoreCase);
        if (!image && !Formats.Contains(extension.TrimStart('.'), StringComparer.OrdinalIgnoreCase))
            throw KnowledgeValidation.Invalid("Supported files are UTF-8 TXT, Markdown, DOCX, PDF, PNG and JPEG. Images and scanned pages require local OCR.");
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
        {
            if (memory.Length + read > options.Value.MaxUploadBytes)
                throw KnowledgeValidation.Invalid("The document exceeds the upload size limit.");
            await memory.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }
        if (memory.Length == 0) throw KnowledgeValidation.Invalid("The document is empty.");
        memory.Position = 0;
        try
        {
            if (extension.Equals(".docx", StringComparison.OrdinalIgnoreCase)) return ExtractWord(memory, ct);
            if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase)) return await ExtractPdfAsync(memory, ct).ConfigureAwait(false);
            if (image)
            {
                string recognized = await RequireOcr().ExtractImageAsync(memory.ToArray(), extension, ct).ConfigureAwait(false);
                ValidateText(recognized);
                return SplitSection(recognized, 1, $"Image 1 · OCR ({string.Join('+', options.Value.Ocr.Languages)})").ToArray();
            }
            using var reader = new StreamReader(memory, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
            string text = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
            ValidateText(text);
            return SplitText(text, extension.Equals(".md", StringComparison.OrdinalIgnoreCase));
        }
        catch (DecoderFallbackException)
        {
            throw KnowledgeValidation.Invalid("Text files must use UTF-8 encoding.");
        }
        catch (InvalidDataException)
        {
            throw KnowledgeValidation.Invalid("The DOCX archive is invalid.");
        }
        catch (XmlException)
        {
            throw KnowledgeValidation.Invalid("The DOCX document XML is invalid.");
        }
        catch (PdfDocumentEncryptedException)
        {
            throw KnowledgeValidation.Invalid("The PDF is encrypted. Upload an accessible text PDF.");
        }
        catch (PdfDocumentFormatException)
        {
            throw KnowledgeValidation.Invalid("The PDF format is invalid or unsupported.");
        }
    }

    public IReadOnlyList<ExtractedSection> ExtractText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        ValidateText(text);
        return SplitText(text, markdown: false);
    }

    private void ValidateText(string text)
    {
        _ = KnowledgeValidation.RequiredText(text, options.Value.MaxExtractedCharacters, "Document text");
    }

    private async Task<List<ExtractedSection>> ExtractPdfAsync(MemoryStream stream, CancellationToken ct)
    {
        using var document = PdfDocument.Open(stream);
        if (document.NumberOfPages > options.Value.MaxDocumentPages)
            throw KnowledgeValidation.Invalid("The PDF exceeds the configured page limit.");
        var sections = new List<ExtractedSection>();
        var scanned = new List<OcrPdfPage>();
        int characters = 0;
        foreach (var page in document.GetPages())
        {
            ct.ThrowIfCancellationRequested();
            string text = ContentOrderTextExtractor.GetText(page);
            if (string.IsNullOrWhiteSpace(text) && page.NumberOfImages > 0)
                scanned.Add(new(page.Number, page.Width, page.Height));
            if (!string.IsNullOrWhiteSpace(text))
            {
                characters += text.Length;
                if (characters > options.Value.MaxExtractedCharacters)
                    throw KnowledgeValidation.Invalid("Document text exceeds the configured extraction limit.");
                sections.AddRange(SplitSection(text, page.Number, $"Page {page.Number.ToString(CultureInfo.InvariantCulture)}"));
            }
        }
        if (scanned.Count > 0)
        {
            // A mixed PDF must not appear complete if OCR omitted or misidentified a scanned page.
            var pending = scanned.Select(page => page.Number).ToHashSet();
            var recognized = await RequireOcr().ExtractPdfPagesAsync(stream.ToArray(), scanned, ct).ConfigureAwait(false);
            const string inconsistentPages = "Local OCR is unavailable. Check the configured tools and language data in the service status.";
            if (recognized.Count != pending.Count) throw KnowledgeValidation.Unavailable(inconsistentPages);
            foreach (var page in recognized)
            {
                ct.ThrowIfCancellationRequested();
                if (!pending.Remove(page.PageNumber)) throw KnowledgeValidation.Unavailable(inconsistentPages);
                if (string.IsNullOrWhiteSpace(page.Text))
                    throw KnowledgeValidation.Invalid("Local OCR found no readable text on a scanned page or image.");
                sections.AddRange(SplitSection(page.Text, page.PageNumber,
                    $"Page {page.PageNumber.ToString(CultureInfo.InvariantCulture)} · OCR ({string.Join('+', options.Value.Ocr.Languages)})"));
            }
            sections = sections.OrderBy(section => section.PageNumber).ToList();
        }
        ValidateText(string.Join('\n', sections.Select(s => s.Text)));
        return sections;
    }

    private ILocalOcrService RequireOcr() => ocr ??
        throw KnowledgeValidation.Invalid("Local OCR is disabled. Enable it to upload images or scanned PDF pages.");

    private List<ExtractedSection> ExtractWord(Stream stream, CancellationToken ct)
    {
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > 2048 || archive.Entries.Any(e => e.Length > 64 * 1024 * 1024) || archive.Entries.Sum(e => e.Length) > 64 * 1024 * 1024)
            throw KnowledgeValidation.Invalid("The DOCX archive exceeds the extraction limits.");
        var entry = archive.GetEntry("word/document.xml")
            ?? throw KnowledgeValidation.Invalid("This file is not a DOCX document.");
        if (entry.Length > 8 * 1024 * 1024) throw KnowledgeValidation.Invalid("The DOCX XML exceeds the extraction limits.");
        using var xmlStream = entry.Open();
        using var xmlReader = XmlReader.Create(xmlStream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8 * 1024 * 1024,
        });
        var xml = XDocument.Load(xmlReader);
        var body = xml.Root?.Element(WordNamespace + "body")
            ?? throw KnowledgeValidation.Invalid("The DOCX document has no text body.");
        var sections = new List<ExtractedSection>();
        string heading = "Document";
        int paragraph = 0;
        int table = 0;
        foreach (var element in body.Elements())
        {
            ct.ThrowIfCancellationRequested();
            if (element.Name == WordNamespace + "p")
            {
                string text = WordText(element);
                if (string.IsNullOrWhiteSpace(text)) continue;
                string? style = (string?)element.Element(WordNamespace + "pPr")?.Element(WordNamespace + "pStyle")?.Attribute(WordNamespace + "val");
                if (style?.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) == true) heading = text[..Math.Min(text.Length, 240)];
                paragraph++;
                sections.AddRange(SplitSection(text, null, $"{heading} · paragraph {paragraph.ToString(CultureInfo.InvariantCulture)}"));
            }
            else if (element.Name == WordNamespace + "tbl")
            {
                table++;
                int row = 0;
                foreach (var tableRow in element.Elements(WordNamespace + "tr"))
                {
                    row++;
                    string text = string.Join(" | ", tableRow.Elements(WordNamespace + "tc").Select(WordText));
                    if (!string.IsNullOrWhiteSpace(text))
                        sections.AddRange(SplitSection(text, null, $"Table {table.ToString(CultureInfo.InvariantCulture)} · row {row.ToString(CultureInfo.InvariantCulture)}"));
                }
            }
        }
        ValidateText(string.Join('\n', sections.Select(s => s.Text)));
        return sections;
    }

    private static string WordText(XElement element) => string.Join('\n', element.DescendantsAndSelf(WordNamespace + "p").Select(p =>
        string.Concat(p.Descendants().Select(e => e.Name.LocalName switch
        {
            "t" when e.Name.Namespace == WordNamespace => e.Value,
            "tab" when e.Name.Namespace == WordNamespace => "\t",
            "br" or "cr" when e.Name.Namespace == WordNamespace => "\n",
            _ => string.Empty,
        }))));

    private static List<ExtractedSection> SplitText(string text, bool markdown)
    {
        if (markdown) return SplitMarkdown(text);
        var sections = new List<ExtractedSection>();
        int paragraph = 0;
        foreach (string block in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string value = block.Trim();
            if (value.Length == 0) continue;
            paragraph++;
            sections.AddRange(SplitSection(value, null, $"Text · paragraph {paragraph.ToString(CultureInfo.InvariantCulture)}"));
        }
        return sections;
    }

    private static List<ExtractedSection> SplitMarkdown(string text)
    {
        var sections = new List<ExtractedSection>();
        var pendingStructure = new List<string>();
        string heading = "Text";
        int paragraph = 0;
        MarkdownFence? fence = null;
        foreach (string block in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            string value = block.Trim();
            if (value.Length == 0) continue;
            paragraph++;
            if (AnalyzeMarkdownBlock(value, ref heading, ref fence))
            {
                pendingStructure.Add(value);
                continue;
            }
            // Structural text remains visible in the source, but a heading or empty anchor no longer
            // consumes a retrieval slot independently of the paragraph/table that it describes.
            pendingStructure.Add(value);
            string content = string.Join("\n\n", pendingStructure);
            sections.AddRange(SplitSection(content, null, $"{heading} · paragraph {paragraph.ToString(CultureInfo.InvariantCulture)}"));
            pendingStructure.Clear();
        }
        // A heading-only document is still faithfully represented; never erase the user's source.
        if (pendingStructure.Count > 0)
            sections.AddRange(SplitSection(string.Join("\n\n", pendingStructure), null,
                $"{heading} · paragraph {paragraph.ToString(CultureInfo.InvariantCulture)}"));
        return sections;
    }

    private static bool AnalyzeMarkdownBlock(string block, ref string heading, ref MarkdownFence? fence)
    {
        bool structural = !fence.HasValue;
        foreach (string line in block.Split('\n'))
        {
            if (UpdateMarkdownFence(line, ref fence))
            {
                structural = false;
                continue;
            }
            if (fence.HasValue)
            {
                structural = false;
                continue;
            }
            if (string.IsNullOrWhiteSpace(line)) continue;
            var title = MarkdownHeadingPattern().Match(line);
            if (structural && title.Success)
            {
                string label = title.Groups[1].Value.Trim();
                if (label.Length > 0) heading = label[..Math.Min(label.Length, 240)];
                continue;
            }
            if (EmptyNamedAnchorPattern().IsMatch(line.Trim())) continue;
            structural = false;
        }
        return structural;
    }

    private static bool UpdateMarkdownFence(string line, ref MarkdownFence? fence)
    {
        string trimmed = line.TrimStart(' ');
        if (line.Length - trimmed.Length > 3 || trimmed.Length < 3 || trimmed[0] is not ('`' or '~')) return false;
        char marker = trimmed[0];
        int length = 0;
        while (length < trimmed.Length && trimmed[length] == marker) length++;
        if (length < 3) return false;
        if (fence is null) fence = new(marker, length);
        else if (fence.Value.Marker == marker && length >= fence.Value.Length && string.IsNullOrWhiteSpace(trimmed[length..])) fence = null;
        return true;
    }

    private readonly record struct MarkdownFence(char Marker, int Length);

    [GeneratedRegex(@"\A {0,3}#{1,6}(?:[ \t]+(.*)|\z)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex MarkdownHeadingPattern();

    [GeneratedRegex("""\A<a[ \t]+(?:id|name)[ \t]*=[ \t]*(?:"[^"]*"|'[^']*')[ \t]*>[ \t]*</a>[ \t]*\z""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex EmptyNamedAnchorPattern();

    internal static IEnumerable<ExtractedSection> SplitSection(string text, int? page, string section)
    {
        const int chunkLength = 1600;
        for (int start = 0; start < text.Length;)
        {
            int length = Math.Min(chunkLength, text.Length - start);
            if (start + length < text.Length)
            {
                int boundary = text.LastIndexOf(' ', start + length - 1, length, StringComparison.Ordinal);
                if (boundary > start + chunkLength / 2) length = boundary - start;
            }
            if (start + length < text.Length && char.IsHighSurrogate(text[start + length - 1]) && char.IsLowSurrogate(text[start + length])) length--;
            string chunk = text.Substring(start, length).Trim();
            if (chunk.Length > 0) yield return new(chunk, page, section);
            start += length;
        }
    }
}

