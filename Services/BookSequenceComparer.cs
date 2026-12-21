using System.IO;
using System.Text.RegularExpressions;
using ChapterForge.Models;

namespace ChapterForge.Services;

/// <summary>
/// Assigns publishing-order weights per spec section 3.1 and detects sequence gaps.
/// </summary>
public static class BookSequenceComparer
{
    private static readonly Regex ChapterNumber = new(@"\d+", RegexOptions.Compiled);
    private static readonly Regex ChapterWord = new(
        @"Chapter\s+([A-Za-z]+|\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex TitleWord = new(@"^[A-Za-z]+", RegexOptions.Compiled);

    private const long PrologueWeight = 0;
    private const long UnclassifiedWeight = 999_998;
    private const long EpilogueWeight = 999_999;
    private const long BackMatterWeight = 1_000_010;

    public static BookRole Classify(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        if (Regex.IsMatch(name, @"^Prolog(ue)?", RegexOptions.IgnoreCase)) return BookRole.Prologue;
        if (Regex.IsMatch(name, @"^Epilog(ue)?", RegexOptions.IgnoreCase)) return BookRole.Epilogue;
        if (Regex.IsMatch(name, @"about\s*(the\s*)?author|back\s*matter", RegexOptions.IgnoreCase)) return BookRole.BackMatter;
        if (Regex.IsMatch(name, @"title|copyright|dedication|foreword|preface|acknowledg", RegexOptions.IgnoreCase)) return BookRole.FrontMatter;
        if (ChapterNumber.IsMatch(name) || ChapterWord.IsMatch(name)) return BookRole.Chapter;
        return BookRole.Unclassified;
    }

    /// <summary>Returns the sort weight for a file, or null if it should not be sequenced.</summary>
    public static long WeightFor(string fileName, BookRole role)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);

        switch (role)
        {
            case BookRole.FrontMatter:
                if (name.Contains("title", StringComparison.OrdinalIgnoreCase)) return -30;
                if (name.Contains("copyright", StringComparison.OrdinalIgnoreCase)) return -20;
                return -10; // dedication etc.
            case BookRole.Prologue: return PrologueWeight;
            case BookRole.Epilogue: return EpilogueWeight;
            case BookRole.BackMatter: return BackMatterWeight;
            case BookRole.Chapter:
                var m = ChapterNumber.Match(name);
                if (m.Success && long.TryParse(m.Value, out var n)) return Math.Clamp(n, 1, 999_998);
                var w = ChapterWord.Match(name);
                if (w.Success)
                {
                    var word = w.Groups[1].Value;
                    if (WordNumberParser.TryParse(word, out var wn)) return Math.Clamp(wn, 1, 999_998);
                }
                return UnclassifiedWeight;
            default: return UnclassifiedWeight;
        }
    }

    /// <summary>Extracts the chapter number (or -1) for gap detection.</summary>
    public static int ChapterNumberOf(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName);
        var m = ChapterNumber.Match(name);
        if (m.Success && int.TryParse(m.Value, out var n)) return n;
        var w = ChapterWord.Match(name);
        if (w.Success && WordNumberParser.TryParse(w.Groups[1].Value, out var wn)) return wn;
        return -1;
    }

    /// <summary>Returns missing chapter numbers between 1 and max for the given chapter files.</summary>
    public static HashSet<int> FindGaps(IEnumerable<ManuscriptItem> chapters)
    {
        var nums = chapters
            .Select(c => ChapterNumberOf(c.FileName))
            .Where(n => n > 0)
            .ToHashSet();
        if (nums.Count == 0) return new HashSet<int>();
        var gaps = new HashSet<int>();
        for (var i = 1; i <= nums.Max(); i++)
            if (!nums.Contains(i)) gaps.Add(i);
        return gaps;
    }
}
