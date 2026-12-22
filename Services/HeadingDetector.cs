using System.Text.RegularExpressions;

namespace ChapterForge.Services;

public static class HeadingDetector
{
    // Spec 3.3: chapter-title regex, applied only to paragraphs < 150 chars.
    private static readonly Regex Heading = new(
        @"^((?:Prolog(ue)?|Epilog(ue)?)|(?:Ch(a)?pter\s+(?:\d+|One|Two|Three|Four|Five|Six|Seven|Eight|Nine|Ten|Eleven|Twelve|Thirteen|Fourteen|Fifteen|Sixteen|Seventeen|Eighteen|Nineteen|Twenty|Thirty|Forty|Fifty|Sixty|Seventy|Eighty|Ninety|Hundred)))(\s*[-–—:;,.""'“”‘’]\s*.*)?$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static bool IsHeading(string text)
    {
        var t = text.Trim();
        return t.Length > 0 && t.Length < 150 && Heading.IsMatch(t);
    }

    /// <summary>True when the source paragraph used a Word heading/title style.</summary>
    public static bool IsHeadingStyle(string? styleId)
    {
        if (string.IsNullOrWhiteSpace(styleId)) return false;
        var s = styleId;
        if (s.Contains("subtitle", StringComparison.OrdinalIgnoreCase)) return false;
        return s.Contains("heading", StringComparison.OrdinalIgnoreCase)
            || s.Contains("title", StringComparison.OrdinalIgnoreCase)
            || s.Contains("chapter", StringComparison.OrdinalIgnoreCase);
    }

    // "15"TITLE" / 15 “TITLE” → 15 — TITLE  (digit followed by quote-glued subtitle)
    private static readonly Regex QuoteGluedSubtitle = new(
        @"(\d)\s*[""'“”‘’]{1,2}\s*", RegexOptions.Compiled);

    private static readonly HashSet<string> SmallWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "a","an","the","and","but","or","nor","for","so","yet","at","by","in","of",
        "on","to","up","as","is","it","be","we","he","she","my","his","her","its",
        "our","their","your","from","with","into","over","under","again","once"
    };

    /// <summary>
    /// Normalizes a detected heading for publication: fixes quote-glued subtitles
    /// and converts predominantly ALL-CAPS headings to Title Case.
    /// Mixed-case headings are returned unchanged.
    /// </summary>
    public static string NormalizeHeadingText(string text)
    {
        var t = text.Trim();
        t = QuoteGluedSubtitle.Replace(t, "$1 — ");
        t = Regex.Replace(t, @"\s{2,}", " ");
        t = t.Trim('"', '“', '”'); // stray quotes left by glued subtitles
        if (IsMostlyUpper(t)) t = ToTitleCase(t);
        return t;
    }

    private static bool IsMostlyUpper(string t)
    {
        int upper = 0, lower = 0;
        foreach (var c in t)
        {
            if (char.IsUpper(c)) upper++;
            else if (char.IsLower(c)) lower++;
        }
        return upper >= 2 && upper > lower * 2; // >~67% uppercase
    }

    private static string ToTitleCase(string t)
    {
        var words = t.Split(' ');
        for (var i = 0; i < words.Length; i++)
        {
            var w = words[i];
            if (w.Length == 0) continue;
            // Capitalize the first word, the last word, and the first word after
            // a punctuation-only token (—, :, -) since it opens a new phrase.
            var isEdge = i == 0 || i == words.Length - 1
                || (i > 0 && (words[i - 1].All(c => !char.IsLetterOrDigit(c))
                    || words[i - 1].TrimEnd().EndsWith(':')
                    || words[i - 1].TrimEnd().EndsWith('—')));
            if (!isEdge && SmallWords.Contains(TrimPunct(w))) { words[i] = w.ToLowerInvariant(); continue; }

            // Capitalize first letter of each hyphen-separated part, lowercase the rest.
            var parts = w.Split('-');
            for (var j = 0; j < parts.Length; j++)
                parts[j] = CapitalizeRestLower(parts[j]);
            words[i] = string.Join('-', parts);
        }
        return string.Join(' ', words);
    }

    private static string CapitalizeRestLower(string w)
    {
        var chars = w.ToCharArray();
        var started = false;
        for (var i = 0; i < chars.Length; i++)
        {
            if (char.IsLetter(chars[i]))
            {
                chars[i] = started ? char.ToLowerInvariant(chars[i]) : char.ToUpperInvariant(chars[i]);
                started = true;
            }
        }
        return new string(chars);
    }

    private static string TrimPunct(string w)
        => w.Trim(' ', '—', '-', ':', ';', ',', '.', '"', '\'', '“', '”', '‘', '’', '(', ')');

    /// <summary>Detects a scene-break marker line: * * *, ***, #, *** etc.</summary>
    public static bool IsSceneBreak(string text)
    {
        var t = text.Trim();
        if (t.Length == 0 || t.Length > 12) return false;
        var compact = t.Replace(" ", "");
        if (compact.Length is < 1 or > 8) return false;
        return compact.All(c => c == compact[0]) && compact[0] is '*' or '#' or '-' or '~' or '_';
    }
}
