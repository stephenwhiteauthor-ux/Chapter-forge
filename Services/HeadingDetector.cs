using System.Text.RegularExpressions;

namespace ChapterForge.Services;

public static class HeadingDetector
{
    // Spec 3.3: chapter-title regex, applied only to paragraphs < 150 chars.
    private static readonly Regex Heading = new(
        @"^((?:Prolog(ue)?|Epilog(ue)?)|(?:Ch(a)?pter\s+(?:\d+|One|Two|Three|Four|Five|Six|Seven|Eight|Nine|Ten|Eleven|Twelve|Thirteen|Fourteen|Fifteen|Sixteen|Seventeen|Eighteen|Nineteen|Twenty|Thirty|Forty|Fifty|Sixty|Seventy|Eighty|Ninety|Hundred)))(\s*[-–—:;,.]\s*.*)?$",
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
