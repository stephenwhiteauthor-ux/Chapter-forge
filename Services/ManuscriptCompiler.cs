using System.IO;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using ChapterForge.Models;

namespace ChapterForge.Services;

public class CompileResult
{
    public int WordCount { get; set; }
    public int SectionCount { get; set; }
    public int PageCount => WordCount / 250;
    public List<string> Warnings { get; set; } = new();
}

/// <summary>
/// Builds a clean .docx package in memory per spec section 3.4:
/// injected StyleDefinitionsPart, 1" margins, page breaks between sections,
/// optional TOC, running headers, and front/back matter slots.
/// </summary>
public class ManuscriptCompiler
{
    private static readonly Regex DoubleSpace = new(@"([.!?…]) {2,}", RegexOptions.Compiled);
    // Em dash (U+2014) and horizontal bar (U+2015) only — en dashes in titles
    // like "Chapter 01 – Subtitle" must survive untouched.
    private static readonly Regex EmDash = new(@"\s*[—―]\s*", RegexOptions.Compiled);
    private static readonly Regex DashCommaArtifact = new(@",\s*,+\s*", RegexOptions.Compiled);
    private static readonly Regex CommaBeforePeriod = new(@",\s*\.", RegexOptions.Compiled);
    private static readonly Regex HeadingChapterNum = new(
        @"Chapter\s+(\d+|[A-Za-z]+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private int _bookmarkSeq = 100;

    private record SanitizedParagraph(ParagraphModel Model, bool IsHeading, bool IsSubtitle, bool IsSceneBreak);
    private record PreparedSection(string Title, List<SanitizedParagraph> Paragraphs);

    public async Task<CompileResult> CompileAsync(
        ProjectProfile profile,
        IEnumerable<ManuscriptItem> items,
        IProgress<string>? log = null,
        CancellationToken ct = default)
    {
        var typo = profile.Typography;
        var result = new CompileResult();
        var bodySections = new List<PreparedSection>();
        var tocEntries = new List<(string Title, string Bookmark)>();

        void Log(string msg) => log?.Report(msg);

        // ---- Pass 1: extract + sanitize every included section ----
        var included = items.Where(i => !i.Excluded).OrderBy(i => i.Sequence).ToList();

        // Pre-merge duplicate detection: index every substantial body paragraph
        // so repeats across files are reported before the book is assembled.
        var paraIndex = new Dictionary<string, List<(string File, string Preview)>>(StringComparer.Ordinal);
        var fileContentKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in included)
        {
            ct.ThrowIfCancellationRequested();
            Log($"Inspecting {item.FileName}...");
            try
            {
                var doc = await FileInspector.ExtractAsync(item.FilePath, ct);
                item.WordCount = doc.WordCount;
                item.Integrity = doc.Integrity;
                result.WordCount += doc.WordCount;

                var ukSuspects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var sanitized = Sanitize(doc.Paragraphs, typo, ukSuspects);
                if (sanitized.Count == 0)
                {
                    result.Warnings.Add($"{item.FileName}: no readable paragraphs.");
                    continue;
                }

                if (ukSuspects.Count > 0)
                    result.Warnings.Add($"{item.FileName}: possible UK spellings not auto-converted: " +
                        string.Join(", ", ukSuspects.Take(10)));

                IndexParagraphs(item.FileName, sanitized, paraIndex, fileContentKeys);
                var headingCount = sanitized.Count(s => s.IsHeading);
                if (headingCount == 0)
                {
                    // Prologue/Epilogue files often contain only body text —
                    // inject the section title so it gets a Heading2 + TOC entry.
                    var injected = item.Role switch
                    {
                        BookRole.Prologue => "Prologue",
                        BookRole.Epilogue => "Epilogue",
                        _ => null
                    };
                    if (injected != null)
                    {
                        var titlePara = new ParagraphModel();
                        titlePara.Runs.Add(new RunModel { Text = injected });
                        sanitized.Insert(0, new SanitizedParagraph(titlePara, true, false, false));
                        headingCount = 1;
                    }
                    else
                    {
                        result.Warnings.Add($"{item.FileName}: no heading detected — output will have no chapter title.");
                    }
                }
                var headingTexts = sanitized.Where(s => s.IsHeading)
                    .Select(s => s.Model.PlainText.Trim())
                    .Take(8)
                    .ToList();
                if (headingTexts.Count > 0)
                    Log($"  {item.FileName} headings: {string.Join("  ⏐  ", headingTexts)}");

                CheckChapterNumber(item, headingTexts, result.Warnings);
                CheckAiInstructions(item.FileName, sanitized, result.Warnings);
                bodySections.Add(new PreparedSection(item.FileName, sanitized));
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{item.FileName}: {ex.Message}");
                Log($"  ! Failed: {ex.Message}");
            }
        }

        async Task<PreparedSection?> PrepareSlotAsync(string? path, string label)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
            try
            {
                var doc = await FileInspector.ExtractAsync(path, ct);
                var sanitized = Sanitize(doc.Paragraphs, typo);
                return sanitized.Count > 0 ? new PreparedSection(label, sanitized) : null;
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"{label}: {ex.Message}");
                return null;
            }
        }

        var titlePage = await PrepareSlotAsync(typo.TitlePagePath, "Title Page");
        var copyright = await PrepareSlotAsync(typo.CopyrightPagePath, "Copyright");
        var aboutAuthor = await PrepareSlotAsync(typo.AboutAuthorPath, "About the Author");

        ReportDuplicates(paraIndex, fileContentKeys, result.Warnings);

        // ---- Pass 2: build the package ----
        Log("Building .docx package...");
        using var ms = new MemoryStream();
        using (var wordDoc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document))
        {
            var mainPart = wordDoc.AddMainDocumentPart();
            mainPart.Document = new Document(new Body());
            var body = mainPart.Document.Body!;

            var stylesPart = mainPart.AddNewPart<StyleDefinitionsPart>();
            stylesPart.Styles = BuildStyles(typo);
            stylesPart.Styles.Save();

            // Headers (optional)
            HeaderPart? defaultHeader = null;
            HeaderPart? firstHeader = null;
            if (typo.RunningHeaders)
            {
                defaultHeader = mainPart.AddNewPart<HeaderPart>();
                defaultHeader.Header = BuildRunningHeader(profile, typo);
                defaultHeader.Header.Save();

                firstHeader = mainPart.AddNewPart<HeaderPart>();
                firstHeader.Header = new Header(new Paragraph());
                firstHeader.Header.Save();
            }

            // Assign bookmarks to heading paragraphs for TOC anchors.
            var headingBookmarks = new Dictionary<ParagraphModel, (string Name, int Id)>();
            foreach (var section in bodySections)
            {
                foreach (var sp in section.Paragraphs)
                {
                    if (sp.IsHeading)
                    {
                        var name = $"bm_{_bookmarkSeq}";
                        var id = _bookmarkSeq++;
                        headingBookmarks[sp.Model] = (name, id);
                        tocEntries.Add((sp.Model.PlainText.Trim(), name));
                        break; // one bookmark per section is enough for TOC
                    }
                }
            }

            bool needsPageBreak = false;
            void AppendSection(PreparedSection section)
            {
                if (needsPageBreak) body.Append(MakePageBreakParagraph());
                needsPageBreak = true;
                foreach (var sp in section.Paragraphs)
                {
                    string? bmName = null; int bmId = 0;
                    if (headingBookmarks.TryGetValue(sp.Model, out var bm)) { bmName = bm.Name; bmId = bm.Id; }
                    body.Append(BuildParagraph(sp, typo, bmName, bmId));
                }
            }

            // Order: Title Page → Copyright → TOC → body sections → About the Author.
            if (titlePage != null) AppendSection(titlePage);
            if (copyright != null) AppendSection(copyright);

            if (typo.GenerateToc && tocEntries.Count > 0)
            {
                body.Append(MakePageBreakParagraph());
                needsPageBreak = true;
                body.Append(BuildTocHeading());
                foreach (var (title, anchor) in tocEntries)
                    body.Append(BuildTocEntry(title, anchor));
            }

            foreach (var section in bodySections) AppendSection(section);
            if (aboutAuthor != null) AppendSection(aboutAuthor);

            // Section properties: 1" margins + optional header references.
            var sectPr = new SectionProperties(
                new PageMargin
                {
                    Top = 1440, Bottom = 1440, Left = 1440, Right = 1440,
                    Header = 720, Footer = 720, Gutter = 0
                },
                new DocGrid { LinePitch = 360 });

            if (typo.RunningHeaders && defaultHeader != null && firstHeader != null)
            {
                sectPr.InsertAt(new HeaderReference { Type = HeaderFooterValues.Default, Id = mainPart.GetIdOfPart(defaultHeader) }, 0);
                sectPr.InsertAt(new HeaderReference { Type = HeaderFooterValues.First, Id = mainPart.GetIdOfPart(firstHeader) }, 0);
                sectPr.Append(new TitlePage()); // suppress header on the title page (page 1)
            }

            body.Append(sectPr);
            mainPart.Document.Save();
        }

        var output = profile.OutputPath;
        if (string.IsNullOrWhiteSpace(output))
            throw new InvalidOperationException("No output path configured.");

        // Atomic write: build in temp file, then replace — a failed compile
        // can never leave a half-written .docx behind.
        var tmp = output + ".tmp";
        await File.WriteAllBytesAsync(tmp, ms.ToArray(), ct);
        File.Move(tmp, output, overwrite: true);

        result.SectionCount = bodySections.Count;
        Log($"Wrote {output} — {result.WordCount:N0} words, ~{result.PageCount} pages.");
        return result;
    }

    // ---------------- Pre-merge checks ----------------

    /// <summary>Indexes substantial body paragraphs for cross-file duplicate detection.</summary>
    private static void IndexParagraphs(
        string fileName, List<SanitizedParagraph> sanitized,
        Dictionary<string, List<(string File, string Preview)>> paraIndex,
        Dictionary<string, string> fileContentKeys)
    {
        var fileKey = new System.Text.StringBuilder();
        foreach (var sp in sanitized)
        {
            if (sp.IsHeading || sp.IsSubtitle || sp.IsSceneBreak) continue;
            var text = sp.Model.PlainText.Trim();
            if (TextNormalizer.WordCountOf(text) < 6) continue;
            var key = TextNormalizer.ParagraphKey(text);
            if (key.Length < 30) continue;
            fileKey.Append(key).Append('|');
            if (!paraIndex.TryGetValue(key, out var list))
                paraIndex[key] = list = new List<(string, string)>();
            list.Add((fileName, text.Length > 90 ? text[..90] + "…" : text));
        }
        // Whole-file fingerprint: identical content in two files = duplicated chapter.
        if (fileKey.Length > 0)
            fileContentKeys[fileName] = fileKey.ToString();
    }

    private static void ReportDuplicates(
        Dictionary<string, List<(string File, string Preview)>> paraIndex,
        Dictionary<string, string> fileContentKeys,
        List<string> warnings)
    {
        // Whole-file duplicates first — the most actionable finding.
        var byContent = fileContentKeys
            .GroupBy(kv => kv.Value, StringComparer.Ordinal)
            .Where(g => g.Count() > 1);
        foreach (var g in byContent)
            warnings.Add($"Possible duplicate chapter file(s): {string.Join(", ", g.Select(x => x.Key))} " +
                         "contain identical content — regenerate or exclude one.");

        var reported = 0;
        foreach (var kv in paraIndex.Where(kv => kv.Value.Count >= 2)
                     .OrderBy(kv => kv.Value[0].File, StringComparer.OrdinalIgnoreCase))
        {
            if (reported++ >= 15) { warnings.Add("…further duplicate paragraphs omitted."); break; }
            var files = string.Join(", ", kv.Value.Select(v => v.File)
                .Distinct(StringComparer.OrdinalIgnoreCase));
            warnings.Add($"Duplicate paragraph in {files}: \"{kv.Value[0].Preview}\"");
        }
    }

    /// <summary>Warns when a chapter heading's number disagrees with the filename.</summary>
    private static void CheckChapterNumber(
        ManuscriptItem item, List<string> headingTexts, List<string> warnings)
    {
        if (item.Role != BookRole.Chapter) return;
        var fileNum = BookSequenceComparer.ChapterNumberOf(item.FileName);
        if (fileNum <= 0 || headingTexts.Count == 0) return;

        var m = HeadingChapterNum.Match(headingTexts[0]);
        if (!m.Success) return;
        var token = m.Groups[1].Value;
        int? headingNum = int.TryParse(token, out var n) ? n
            : WordNumberParser.TryParse(token, out var wn) ? wn : null;
        if (headingNum is > 0 && headingNum != fileNum)
            warnings.Add($"{item.FileName}: heading says \"{headingTexts[0]}\" " +
                         $"but filename indicates Chapter {fileNum}.");
    }

    /// <summary>Flags paragraphs that look like AI generation instructions, not prose.</summary>
    private static void CheckAiInstructions(string fileName, List<SanitizedParagraph> sanitized, List<string> warnings)
    {
        var hits = sanitized
            .Where(sp => !sp.IsHeading && !sp.IsSubtitle && !sp.IsSceneBreak)
            .Select(sp => sp.Model.PlainText.Trim())
            .Where(t => TextNormalizer.WordCountOf(t) >= 8 && TextNormalizer.LooksLikeAiInstruction(t))
            .Take(4)
            .ToList();
        if (hits.Count == 0) return;
        var preview = hits[0];
        if (preview.Length > 90) preview = preview[..90] + "…";
        warnings.Add($"{fileName}: possible AI instruction/meta text " +
                     $"({hits.Count} paragraph{(hits.Count > 1 ? "s" : "")}): \"{preview}\"");
    }

    // ---------------- Sanitization ----------------

    private static List<SanitizedParagraph> Sanitize(
        List<ParagraphModel> paragraphs, TypographySettings typo,
        ISet<string>? ukSuspects = null)
    {
        var output = new List<SanitizedParagraph>();
        var pendingSubtitle = false;
        var prevWasHeading = false;

        foreach (var p in paragraphs)
        {
            var plain = p.PlainText.Trim();
            if (plain.Length == 0 && !p.IsExplicitPageBreak) continue; // strip blank lines

            var regexHeading = !p.IsExplicitPageBreak && HeadingDetector.IsHeading(plain);
            var styleHeading = !p.IsExplicitPageBreak && plain.Length > 0 && plain.Length < 300 &&
                               HeadingDetector.IsHeadingStyle(p.StyleId);
            var isHeading = regexHeading || styleHeading;
            var isSceneBreak = typo.NormalizeSceneBreaks && !isHeading && HeadingDetector.IsSceneBreak(plain);
            var isSubtitle = false;

            if (isHeading)
            {
                // A styled heading line that does NOT itself look like "Chapter N"
                // and directly follows a chapter heading is the title/subtitle line,
                // not a second chapter.
                if (prevWasHeading && styleHeading && !regexHeading)
                {
                    isHeading = false;
                    isSubtitle = true;
                    pendingSubtitle = false;
                }
                else
                {
                    pendingSubtitle = typo.SubtitleUnderHeading;
                }
            }
            else if (pendingSubtitle && plain.Length > 0 && plain.Length < 150)
            {
                isSubtitle = true;
                pendingSubtitle = false;
            }
            else
            {
                pendingSubtitle = false;
            }

            // Normalize heading text (title case + quote-glue fix) — headings
            // are rebuilt as a single run anyway since run overrides are stripped.
            if (isHeading && typo.NormalizeHeadingCase)
            {
                var normalized = HeadingDetector.NormalizeHeadingText(plain);
                if (!string.Equals(normalized, plain, StringComparison.Ordinal))
                {
                    p.Runs.Clear();
                    p.Runs.Add(new RunModel { Text = normalized });
                }
            }

            // Text mutations run AFTER classification so heading detection sees
            // the original text. Hygiene transforms apply to every paragraph;
            // content transforms (spelling, repeated words, em dashes) skip
            // headings/subtitles — titles legitimately keep their punctuation.
            var isProtected = isHeading || isSubtitle;

            foreach (var r in p.Runs)
                r.Text = TextNormalizer.StripInvisible(r.Text);
            if (typo.CleanMarkdownArtifacts)
                foreach (var r in p.Runs)
                    r.Text = TextNormalizer.CleanMarkdown(r.Text);
            if (typo.NormalizePunctuation)
                foreach (var r in p.Runs)
                    r.Text = TextNormalizer.NormalizePunctuation(r.Text, typo.SmartQuotes);
            if (typo.CollapseDoubleSpaces)
                foreach (var r in p.Runs)
                    r.Text = DoubleSpace.Replace(r.Text, "$1 ");

            if (!isProtected)
            {
                if (typo.FixRepeatedWords)
                    foreach (var r in p.Runs)
                        r.Text = TextNormalizer.FixRepeatedWords(r.Text);

                if (typo.ConvertUkToUs)
                {
                    if (ukSuspects != null)
                        foreach (var r in p.Runs)
                            foreach (var w in UkUsSpelling.SuspectUkWords(r.Text))
                                ukSuspects.Add(w);
                    foreach (var r in p.Runs)
                        r.Text = UkUsSpelling.Convert(r.Text);
                }

                if (typo.ReplaceEmDashes)
                {
                    foreach (var r in p.Runs)
                        r.Text = CommaBeforePeriod.Replace(
                            DashCommaArtifact.Replace(EmDash.Replace(r.Text, ", "), ", "), ".");

                    // A dash at the very end of a paragraph would leave a dangling comma.
                    var last = p.Runs.Count > 0 ? p.Runs[^1] : null;
                    if (last != null)
                    {
                        last.Text = last.Text.TrimEnd();
                        if (last.Text.EndsWith(','))
                            last.Text = last.Text[..^1].TrimEnd();
                    }
                }
            }

            // Strip stray leading/trailing whitespace (tabs, NBSP) that source
            // files carry into paragraph starts — it pushes text right.
            if (p.Runs.Count > 0)
            {
                p.Runs[0].Text = p.Runs[0].Text.TrimStart(' ', '\t', '\u00A0');
                p.Runs[^1].Text = p.Runs[^1].Text.TrimEnd(' ', '\t', '\u00A0');
            }

            prevWasHeading = isHeading;
            output.Add(new SanitizedParagraph(p, isHeading, isSubtitle, isSceneBreak));
        }
        return output;
    }

    // ---------------- Paragraph building ----------------

    private static Paragraph BuildParagraph(SanitizedParagraph sp, TypographySettings typo,
        string? bookmarkName, int bookmarkId)
    {
        var p = new Paragraph();
        var pPr = new ParagraphProperties();

        if (sp.IsHeading)
        {
            pPr.Append(new ParagraphStyleId { Val = "Heading2" });
        }
        else
        {
            pPr.Append(new ParagraphStyleId { Val = "Normal" });
            if (sp.IsSubtitle || sp.IsSceneBreak)
            {
                // Subtitle / scene break: centered, no first-line indent.
                pPr.Append(new Justification { Val = JustificationValues.Center });
                pPr.Append(new Indentation { FirstLine = "0" });
                if (sp.IsSubtitle)
                    pPr.Append(new SpacingBetweenLines { Before = "120", After = "120" });
            }
        }

        if (sp.Model.PageBreakBefore || sp.Model.IsExplicitPageBreak)
            pPr.Append(new PageBreakBefore());

        if (bookmarkName != null)
        {
            p.InsertAt(new BookmarkStart { Id = bookmarkId.ToString("X"), Name = bookmarkName }, 0);
            p.Append(new BookmarkEnd { Id = bookmarkId.ToString("X") });
        }

        p.Append(pPr);

        foreach (var run in sp.Model.Runs)
        {
            var wRun = new Run();
            if (!sp.IsHeading)
            {
                var rPr = new RunProperties();
                if (run.Bold) rPr.Append(new Bold());
                if (run.Italic) rPr.Append(new Italic());
                if (run.Underline) rPr.Append(new Underline { Val = UnderlineValues.Single });
                if (rPr.HasChildren) wRun.Append(rPr);
            }
            // Headings: strip ALL run-level overrides — the style controls appearance.

            wRun.Append(new Text(run.Text) { Space = SpaceProcessingModeValues.Preserve });
            p.Append(wRun);
        }

        if (sp.Model.Runs.Count == 0)
            p.Append(new Run(new Text(" ") { Space = SpaceProcessingModeValues.Preserve }));

        return p;
    }

    private static Paragraph MakePageBreakParagraph()
        => new(new Run(new Break { Type = BreakValues.Page }));

    // ---------------- Styles ----------------

    private static Styles BuildStyles(TypographySettings typo)
    {
        var line = (int)Math.Round((typo.DoubleSpaced ? typo.LineSpacingDouble : typo.LineSpacing) * 240);
        var bodySz = PtToHalfPoints(typo.BodySizePt);
        var headSz = PtToHalfPoints(typo.HeadingSizePt);
        var bodyColor = typo.BodyColor.TrimStart('#');
        var headColor = typo.HeadingColor.TrimStart('#');

        var normalPPr = new ParagraphProperties(
            new SpacingBetweenLines
            {
                Before = "0",
                After = PtToTwips(typo.ParagraphSpaceAfterPt).ToString(),
                Line = line.ToString(), LineRule = LineSpacingRuleValues.Auto
            },
            new Indentation { FirstLine = typo.FirstLineIndentTwips.ToString("0") },
            new Justification { Val = typo.JustifyBody ? JustificationValues.Both : JustificationValues.Left });

        var normalRPr = new RunProperties(
            new RunFonts { Ascii = typo.BodyFont, HighAnsi = typo.BodyFont },
            new Color { Val = bodyColor },
            new FontSize { Val = bodySz },
            new FontSizeComplexScript { Val = bodySz },
            new Languages { Val = "en-US" });

        var normal = new Style { Type = StyleValues.Paragraph, StyleId = "Normal", Default = true };
        normal.Append(new StyleName { Val = "Normal" });
        normal.Append(new PrimaryStyle());
        normal.Append(new UIPriority { Val = 0 });
        normal.Append(normalPPr);
        normal.Append(normalRPr);

        var headPPr = new ParagraphProperties(
            new KeepNext(),
            new KeepLines(),
            new SpacingBetweenLines
            {
                Before = PtToTwips(typo.HeadingSpaceBeforePt).ToString(),
                After = PtToTwips(typo.HeadingSpaceAfterPt).ToString(),
                Line = "240", LineRule = LineSpacingRuleValues.Auto
            },
            new Justification { Val = JustificationValues.Center },
            new Indentation { FirstLine = "0" },
            new OutlineLevel { Val = 1 });

        var headRPr = new RunProperties();
        if (typo.HeadingBold) headRPr.Append(new Bold());
        headRPr.Append(
            new RunFonts { Ascii = typo.HeadingFont, HighAnsi = typo.HeadingFont },
            new Color { Val = headColor },
            new FontSize { Val = headSz },
            new FontSizeComplexScript { Val = headSz });

        var heading = new Style { Type = StyleValues.Paragraph, StyleId = "Heading2" };
        heading.Append(new StyleName { Val = "heading 2" });
        heading.Append(new BasedOn { Val = "Normal" });
        heading.Append(new NextParagraphStyle { Val = "Normal" });
        heading.Append(new UIPriority { Val = 9 });
        heading.Append(headPPr);
        heading.Append(headRPr);

        return new Styles(normal, heading);
    }

    // ---------------- TOC & Headers ----------------

    private static Paragraph BuildTocHeading()
        => new(
            new ParagraphProperties(new ParagraphStyleId { Val = "Heading2" }),
            new Run(new Text("Contents") { Space = SpaceProcessingModeValues.Preserve }));

    private static Paragraph BuildTocEntry(string title, string anchor)
    {
        var hyperlink = new Hyperlink { Anchor = anchor, History = true };

        var titleRun = new Run(
            new RunProperties(
                new RunFonts { Ascii = "Times New Roman", HighAnsi = "Times New Roman" },
                new Color { Val = "0563C1" },
                new Underline { Val = UnderlineValues.Single }),
            new Text(title) { Space = SpaceProcessingModeValues.Preserve });
        hyperlink.Append(titleRun);

        var tabRun = new Run(new TabChar());
        hyperlink.Append(tabRun);

        // PAGE field inside the hyperlink for right-aligned page numbers.
        var fldBegin = new Run(new FieldChar { FieldCharType = FieldCharValues.Begin });
        var fldCode = new Run(new FieldCode { Text = " PAGE " });
        var fldEnd = new Run(new FieldChar { FieldCharType = FieldCharValues.End });
        hyperlink.Append(fldBegin, fldCode, fldEnd);

        return new Paragraph(
            new ParagraphProperties(
                new ParagraphStyleId { Val = "Normal" },
                new Tabs(new TabStop { Val = TabStopValues.Right, Position = 9360 })),
            hyperlink);
    }

    private static Header BuildRunningHeader(ProjectProfile profile, TypographySettings typo)
    {
        var surname = profile.AuthorSurname ?? "";
        var title = profile.BookTitle ?? "";
        var left = string.IsNullOrWhiteSpace(surname) && string.IsNullOrWhiteSpace(title)
            ? ""
            : $"{surname} / {title}";

        var para = new Paragraph(
            new ParagraphProperties(new Justification { Val = JustificationValues.Right }),
            new Run(
                new RunProperties(
                    new RunFonts { Ascii = typo.BodyFont, HighAnsi = typo.BodyFont },
                    new FontSize { Val = "18" },
                    new Color { Val = typo.BodyColor.TrimStart('#') }),
                new Text(left + (left.Length > 0 ? "    " : "")) { Space = SpaceProcessingModeValues.Preserve }),
            new Run(
                new RunProperties(
                    new RunFonts { Ascii = typo.BodyFont, HighAnsi = typo.BodyFont },
                    new FontSize { Val = "18" }),
                new FieldChar { FieldCharType = FieldCharValues.Begin }),
            new Run(new FieldCode { Text = " PAGE " }),
            new Run(new FieldChar { FieldCharType = FieldCharValues.End }));

        return new Header(para);
    }

    private static int PtToTwips(double pt) => (int)Math.Round(pt * 20);
    private static string PtToHalfPoints(double pt) => ((int)Math.Round(pt * 2)).ToString();
}
