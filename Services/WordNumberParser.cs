namespace ChapterForge.Services;

/// <summary>Parses English number words (One..Hundred, plus composites like TwentyOne) to integers.</summary>
public static class WordNumberParser
{
    private static readonly Dictionary<string, int> Ones = new(StringComparer.OrdinalIgnoreCase)
    {
        ["one"] = 1, ["two"] = 2, ["three"] = 3, ["four"] = 4, ["five"] = 5,
        ["six"] = 6, ["seven"] = 7, ["eight"] = 8, ["nine"] = 9, ["ten"] = 10,
        ["eleven"] = 11, ["twelve"] = 12, ["thirteen"] = 13, ["fourteen"] = 14,
        ["fifteen"] = 15, ["sixteen"] = 16, ["seventeen"] = 17, ["eighteen"] = 18,
        ["nineteen"] = 19
    };

    private static readonly Dictionary<string, int> Tens = new(StringComparer.OrdinalIgnoreCase)
    {
        ["twenty"] = 20, ["thirty"] = 30, ["forty"] = 40, ["fifty"] = 50,
        ["sixty"] = 60, ["seventy"] = 70, ["eighty"] = 80, ["ninety"] = 90
    };

    public static bool TryParse(string text, out int value)
    {
        value = 0;
        var parts = text.Split(new[] { ' ', '-', '_', '.' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        int total = 0;
        foreach (var part in parts)
        {
            var p = part.Trim();
            if (p.Length == 0) continue;

            if (int.TryParse(p, out var n) && n is >= 0 and <= 999999)
            {
                value = n;
                return parts.Length == 1; // a bare integer is a valid standalone number
            }

            var key = char.ToUpperInvariant(p[0]) + p[1..].ToLowerInvariant();
            if (key.Equals("Hundred", StringComparison.OrdinalIgnoreCase)) { total += 100; continue; }
            if (Tens.TryGetValue(key, out var t)) { total += t; continue; }
            if (Ones.TryGetValue(key, out var o)) { total += o; continue; }
            return false;
        }

        if (total <= 0) return false;
        value = total;
        return true;
    }
}
