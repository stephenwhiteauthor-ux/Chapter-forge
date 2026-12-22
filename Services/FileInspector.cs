using System.IO;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using HtmlAgilityPack;
using ChapterForge.Models;

namespace ChapterForge.Services;

public class RunModel
{
    public string Text { get; set; } = "";
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public bool Underline { get; set; }
}

public class ParagraphModel
{
    public List<RunModel> Runs { get; set; } = new();
    public bool PageBreakBefore { get; set; }
    public bool IsExplicitPageBreak { get; set; }
    /// <summary>Word paragraph style id (e.g. "Heading1", "Normal"), if any.</summary>
    public string? StyleId { get; set; }

    public string PlainText => string.Concat(Runs.Select(r => r.Text));
}

public class ExtractedDocument
{
    public List<ParagraphModel> Paragraphs { get; set; } = new();
    public int WordCount { get; set; }
    public IntegrityStatus Integrity { get; set; } = IntegrityStatus.Other;
}

/// <summary>
/// Reads .docx files (real OpenXML packages or disguised HTML) and produces
/// clean intermediate paragraphs per spec section 3.2.
/// </summary>
public static class FileInspector
{
    private static readonly byte[] ZipSignature = { 0x50, 0x4B, 0x03, 0x04 };

    public static async Task<ExtractedDocument> ExtractAsync(string path, CancellationToken ct = default)
    {
        var header = new byte[4];
        await using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            var read = await fs.ReadAsync(header, ct);
            if (read < 4 || !header.SequenceEqual(ZipSignature))
                return await ExtractHtmlAsync(path, ct);
        }

        try
        {
            return ExtractDocx(path);
        }
        catch (Exception)
        {
            // Corrupt/locked package masquerading as zip — fall back to HTML sniffing.
            return await ExtractHtmlAsync(path, ct);
        }
    }

    // ---------------- Real .docx ----------------

    private static ExtractedDocument ExtractDocx(string path)
    {
        var result = new ExtractedDocument { Integrity = IntegrityStatus.ValidDocx };
        using var doc = WordprocessingDocument.Open(path, false);
        var body = doc.MainDocumentPart?.Document?.Body;
        if (body == null) return result;

        var pageBreakPending = false;
        foreach (var child in body.ChildElements)
        {
            // Unwrap content controls (w:sdt) so chapters inside them aren't lost.
            var paragraphs = child is SdtBlock sdt
                ? sdt.Descendants<Paragraph>()
                : child is Paragraph single ? new[] { single } : Enumerable.Empty<Paragraph>();

            foreach (var p in paragraphs)
            {
                var model = new ParagraphModel
                {
                    PageBreakBefore = pageBreakPending,
                    StyleId = p.ParagraphProperties?.ParagraphStyleId?.Val?.Value
                };
                pageBreakPending = false;

                foreach (var run in p.Descendants<Run>())
                {
                    // A page break inside a run becomes an explicit break marker.
                    if (run.Elements<Break>().Any(b => b.Type?.Value == BreakValues.Page))
                    {
                        model.IsExplicitPageBreak = true;
                        continue;
                    }
                    // Walk run children in order: w:t is text, w:noBreakHyphen is a
                    // literal hyphen (non-breaking), w:softHyphen is a discretionary
                    // break hint that must not appear in the manuscript.
                    var sb = new System.Text.StringBuilder();
                    foreach (var el in run.Elements())
                    {
                        if (el is Text t) sb.Append(t.Text);
                        else if (el is NoBreakHyphen) sb.Append('-');
                    }
                    var text = sb.ToString();
                    if (text.Length == 0) continue;

                    var rPr = run.RunProperties;
                    model.Runs.Add(new RunModel
                    {
                        Text = text,
                        Bold = rPr?.Bold != null,
                        Italic = rPr?.Italic != null,
                        Underline = rPr?.Underline != null && rPr.Underline.Val?.Value != UnderlineValues.None
                    });
                }
                result.Paragraphs.Add(model);
            }
        }

        result.WordCount = CountWords(result.Paragraphs);
        return result;
    }

    // ---------------- Disguised HTML ----------------

    private static async Task<ExtractedDocument> ExtractHtmlAsync(string path, CancellationToken ct)
    {
        var result = new ExtractedDocument { Integrity = IntegrityStatus.DisguisedHtml };
        var html = await File.ReadAllTextAsync(path, ct);

        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var root = doc.DocumentNode;
        var current = new ParagraphModel();
        var stack = new Stack<bool>(); // bold/italic context
        var boldDepth = 0;
        var italicDepth = 0;

        void Flush()
        {
            if (current.Runs.Count > 0 || current.IsExplicitPageBreak)
            {
                result.Paragraphs.Add(current);
                current = new ParagraphModel();
            }
        }

        void Walk(HtmlNode node)
        {
            if (node.NodeType == HtmlNodeType.Text)
            {
                var text = HtmlEntity.DeEntitize(node.InnerText);
                if (text.Length > 0)
                {
                    current.Runs.Add(new RunModel
                    {
                        Text = text,
                        Bold = boldDepth > 0,
                        Italic = italicDepth > 0
                    });
                }
                return;
            }

            var name = node.Name.ToLowerInvariant();
            var isBold = name is "b" or "strong";
            var isItalic = name is "i" or "em";
            if (isBold) boldDepth++;
            if (isItalic) italicDepth++;

            if (name == "br")
            {
                Flush();
            }
            else if (name is "h1" or "h2" or "h3" or "h4" or "h5" or "h6")
            {
                Flush();
                current.StyleId = $"Heading{name[1]}";
                foreach (var child in node.ChildNodes) Walk(child);
                Flush();
            }
            else if (name is "p" or "div" or "li" or "tr" or "section" or "article")
            {
                Flush();
                foreach (var child in node.ChildNodes) Walk(child);
                Flush();
            }
            else if (name == "hr")
            {
                Flush();
                current.Runs.Add(new RunModel { Text = "* * *" });
                Flush();
            }
            else
            {
                // script/style/etc: skip entirely
                if (name is "script" or "style" or "head" or "title" or "meta" or "link")
                {
                    // ignore subtree
                }
                else
                {
                    foreach (var child in node.ChildNodes) Walk(child);
                }
            }

            if (isBold) boldDepth--;
            if (isItalic) italicDepth--;
        }

        foreach (var child in root.ChildNodes) Walk(child);
        Flush();

        result.WordCount = CountWords(result.Paragraphs);
        return result;
    }

    private static int CountWords(IEnumerable<ParagraphModel> paragraphs)
    {
        var count = 0;
        foreach (var p in paragraphs)
        {
            var text = p.PlainText;
            var inWord = false;
            foreach (var c in text)
            {
                if (char.IsLetterOrDigit(c))
                {
                    if (!inWord) { count++; inWord = true; }
                }
                else inWord = false;
            }
        }
        return count;
    }
}
