using System.Text;
using System.Text.RegularExpressions;

namespace ChapterForge.Services;

/// <summary>
/// Mechanical text hygiene applied at compile time: invisible characters,
/// markdown artifacts, punctuation normalization, repeated words, and
/// UK→US spelling conversion. All transforms are conservative — anything
/// ambiguous is left for the author's editing pass.
/// </summary>
public static class TextNormalizer
{
    // ---------------- Invisible characters ----------------

    // Zero-width spaces/joiners, directional marks, word joiner, BOM,
    // soft hyphen, and C0/C1 control chars (tab kept — stripped later anyway).
    private static readonly Regex Invisible = new(
        "[\u200B-\u200F\u202A-\u202E\u2060-\u2064\uFEFF\u00AD\x00-\x08\x0B\x0C\x0E-\x1F\x7F-\x9F]",
        RegexOptions.Compiled);

    public static string StripInvisible(string text) => Invisible.Replace(text, "");

    // ---------------- Markdown artifacts ----------------

    // AI output occasionally pastes markdown into docx: **bold**, __bold__,
    // `code`, ## headings, > quotes. Strip the markers, keep the text.
    // Scene-break markers (* * *, ***) are handled separately and survive.
    private static readonly Regex MdBoldItalic = new(@"(\*\*|__)", RegexOptions.Compiled);
    private static readonly Regex MdCode = new(@"`+", RegexOptions.Compiled);
    private static readonly Regex MdHeading = new(@"^\s{0,3}#{1,6}\s+", RegexOptions.Compiled);
    private static readonly Regex MdQuote = new(@"^\s{0,3}>\s?", RegexOptions.Compiled);
    private static readonly Regex MdLink = new(@"\[([^\]]+)\]\([^)]+\)", RegexOptions.Compiled);

    public static string CleanMarkdown(string text)
    {
        // Protect scene-break lines before stripping asterisks.
        var isBreak = HeadingDetector.IsSceneBreak(text);
        if (isBreak) return text;
        text = MdLink.Replace(text, "$1");
        text = MdHeading.Replace(text, "");
        text = MdQuote.Replace(text, "");
        text = MdBoldItalic.Replace(text, "");
        text = MdCode.Replace(text, "");
        return text;
    }

    // ---------------- Punctuation ----------------

    private static readonly Regex EllipsisDots = new(@"\.{3,}", RegexOptions.Compiled);
    private static readonly Regex EllipsisSpaced = new(@"(?:\.\s+){2}\.", RegexOptions.Compiled);
    private static readonly Regex EllipsisRun = new(@"…+", RegexOptions.Compiled);
    private static readonly Regex DoubleSpaceAll = new(@" {2,}", RegexOptions.Compiled);

    /// <summary>Normalizes ellipsis variants to … and optionally curly quotes.</summary>
    public static string NormalizePunctuation(string text, bool smartQuotes)
    {
        text = EllipsisDots.Replace(text, "…");
        text = EllipsisSpaced.Replace(text, "…");
        text = EllipsisRun.Replace(text, "…");
        if (smartQuotes) text = SmartQuotes(text);
        return text;
    }

    private static string SmartQuotes(string text)
    {
        var sb = new StringBuilder(text.Length);
        char prev = '\0';
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                // Open quote after whitespace/start/open-punct; close otherwise.
                var open = prev == '\0' || char.IsWhiteSpace(prev)
                    || prev is '(' or '[' or '{' or '—' or '–' or '“' or '‘';
                sb.Append(open ? '“' : '”');
            }
            else if (c == '\'')
            {
                // Apostrophes in contractions/possessives → ’
                var next = i + 1 < text.Length ? text[i + 1] : '\0';
                var isApostrophe = char.IsLetter(prev) && char.IsLetter(next);
                if (isApostrophe) { sb.Append('’'); }
                else
                {
                    var open = prev == '\0' || char.IsWhiteSpace(prev)
                        || prev is '(' or '[' or '{' or '—' or '–' or '“' or '‘';
                    sb.Append(open ? '‘' : '’');
                }
            }
            else sb.Append(c);
            prev = c;
        }
        return sb.ToString();
    }

    // ---------------- Repeated words ----------------

    private static readonly Regex RepeatedWord = new(
        @"\b([A-Za-z]{2,})[ \t]+\1\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    // Legitimate doubles that must survive.
    private static readonly HashSet<string> AllowedDoubles = new(StringComparer.OrdinalIgnoreCase)
    {
        "had", "that" // "had had", "that that" are valid English
    };

    public static string FixRepeatedWords(string text)
        => RepeatedWord.Replace(text, m =>
            AllowedDoubles.Contains(m.Groups[1].Value) ? m.Value : m.Groups[1].Value);

    // ---------------- AI instruction leakage ----------------

    // Paragraphs that are generation instructions/meta-commentary pasted
    // into the manuscript instead of story prose.
    private static readonly Regex AiInstruction = new(
        @"\b(each chapter is based on|i will generate|i'll generate|as an ai|the outline provided|fully lived scenes?|word count of|do not include|instructions?:|here is the (revised|updated|final)|sure[,!] here|below is the)\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static bool LooksLikeAiInstruction(string text) => AiInstruction.IsMatch(text);

    // ---------------- Duplicate detection ----------------

    private static readonly Regex NonAlnum = new(@"[^a-z0-9 ]", RegexOptions.Compiled);
    private static readonly Regex SpaceRun = new(@" {2,}", RegexOptions.Compiled);

    /// <summary>Stable hash key for paragraph comparison — ignores case/punctuation.</summary>
    public static string ParagraphKey(string text)
    {
        var t = NonAlnum.Replace(text.ToLowerInvariant(), " ");
        t = SpaceRun.Replace(t, " ").Trim();
        return t;
    }

    public static int WordCountOf(string text)
        => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}
