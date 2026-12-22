using System.Text.RegularExpressions;

namespace ChapterForge.Services;

/// <summary>
/// Converts British spellings to American in body text. Dictionary-driven:
/// each entry maps a UK form to its US equivalent; common inflections
/// (plurals, -ed, -ing, -al) are resolved automatically. Capitalization is
/// preserved. Words not in the dictionary are left alone — ambiguous cases
/// are flagged via <see cref="SuspectUkWords"/> for review rather than guessed.
/// </summary>
public static class UkUsSpelling
{
    private static readonly Dictionary<string, string> Map = new(StringComparer.Ordinal)
    {
        // ---- -our → -or ----
        ["colour"] = "color", ["honour"] = "honor", ["flavour"] = "flavor",
        ["behaviour"] = "behavior", ["favour"] = "favor", ["neighbour"] = "neighbor",
        ["labour"] = "labor", ["humour"] = "humor", ["rumour"] = "rumor",
        ["armour"] = "armor", ["odour"] = "odor", ["valour"] = "valor",
        ["vigour"] = "vigor", ["harbour"] = "harbor", ["parlour"] = "parlor",
        ["endeavour"] = "endeavor", ["demeanour"] = "demeanor",
        ["splendour"] = "splendor", ["vapour"] = "vapor", ["candour"] = "candor",
        ["clamour"] = "clamor", ["fervour"] = "fervor", ["saviour"] = "savior",
        ["tumour"] = "tumor", ["rigour"] = "rigor", ["arbour"] = "arbor",

        // ---- -re → -er ----
        ["centre"] = "center", ["theatre"] = "theater", ["litre"] = "liter",
        ["metre"] = "meter", ["fibre"] = "fiber", ["calibre"] = "caliber",
        ["manoeuvre"] = "maneuver", ["spectre"] = "specter", ["lustre"] = "luster",
        ["sabre"] = "saber", ["sombre"] = "somber", ["meagre"] = "meager",
        ["millimetre"] = "millimeter", ["centimetre"] = "centimeter",
        ["kilometre"] = "kilometer", ["millilitre"] = "milliliter",

        // ---- -ogue → -og ----
        ["catalogue"] = "catalog", ["dialogue"] = "dialog", ["analogue"] = "analog",

        // ---- -ise → -ize (verbs) ----
        ["organise"] = "organize", ["recognise"] = "recognize", ["realise"] = "realize",
        ["apologise"] = "apologize", ["analyse"] = "analyze", ["paralyse"] = "paralyze",
        ["emphasise"] = "emphasize", ["criticise"] = "criticize",
        ["characterise"] = "characterize", ["specialise"] = "specialize",
        ["modernise"] = "modernize", ["utilise"] = "utilize", ["finalise"] = "finalize",
        ["initialise"] = "initialize", ["centralise"] = "centralize",
        ["decentralise"] = "decentralize", ["industrialise"] = "industrialize",
        ["summarise"] = "summarize", ["memorise"] = "memorize",
        ["authorise"] = "authorize", ["normalise"] = "normalize",
        ["visualise"] = "visualize", ["familiarise"] = "familiarize",
        ["minimise"] = "minimize", ["maximise"] = "maximize", ["optimise"] = "optimize",
        ["prioritise"] = "prioritize", ["customise"] = "customize",
        ["hypothesise"] = "hypothesize", ["publicise"] = "publicize",
        ["catalyse"] = "catalyze", ["hydrolyse"] = "hydrolyze",
        ["dialyse"] = "dialyze", ["agonise"] = "agonize", ["dramatise"] = "dramatize",
        ["fantasise"] = "fantasize", ["globalise"] = "globalize",
        ["harmonise"] = "harmonize", ["legalise"] = "legalize",
        ["legitimise"] = "legitimize", ["mobilise"] = "mobilize",
        ["moralise"] = "moralize", ["naturalise"] = "naturalize",
        ["neutralise"] = "neutralize", ["oxidise"] = "oxidize",
        ["polarise"] = "polarize", ["popularise"] = "popularize",
        ["randomise"] = "randomize", ["rationalise"] = "rationalize",
        ["sensitise"] = "sensitize", ["socialise"] = "socialize",
        ["standardise"] = "standardize", ["sterilise"] = "sterilize",
        ["symbolise"] = "symbolize", ["synchronise"] = "synchronize",
        ["tantalise"] = "tantalize", ["vandalise"] = "vandalize",
        ["victimise"] = "victimize", ["jeopardise"] = "jeopardize",

        // ---- -isation → -ization (nouns) ----
        ["organisation"] = "organization", ["civilisation"] = "civilization",
        ["realisation"] = "realization", ["specialisation"] = "specialization",
        ["normalisation"] = "normalization", ["visualisation"] = "visualization",
        ["authorisation"] = "authorization", ["utilisation"] = "utilization",
        ["modernisation"] = "modernization", ["nationalisation"] = "nationalization",
        ["characterisation"] = "characterization", ["familiarisation"] = "familiarization",
        ["harmonisation"] = "harmonization", ["legalisation"] = "legalization",
        ["mobilisation"] = "mobilization", ["naturalisation"] = "naturalization",
        ["neutralisation"] = "neutralization", ["popularisation"] = "popularization",
        ["rationalisation"] = "rationalization", ["sensitisation"] = "sensitization",
        ["socialisation"] = "socialization", ["standardisation"] = "standardization",
        ["symbolisation"] = "symbolization", ["victimisation"] = "victimization",
        ["industrialisation"] = "industrialization", ["centralisation"] = "centralization",
        ["decentralisation"] = "decentralization", ["maximisation"] = "maximization",
        ["minimisation"] = "minimization", ["optimisation"] = "optimization",
        ["prioritisation"] = "prioritization", ["customisation"] = "customization",
        ["hypothesisation"] = "hypothesization", ["publicisation"] = "publicization",
        ["globalisation"] = "globalization", ["polarisation"] = "polarization",
        ["dramatisation"] = "dramatization", ["fantasisation"] = "fantasization",
        ["moralisation"] = "moralization", ["oxidisation"] = "oxidization",
        ["randomisation"] = "randomization", ["sterilisation"] = "sterilization",
        ["synchronisation"] = "synchronization", ["tantalisation"] = "tantalization",
        ["vandalisation"] = "vandalization", ["jeopardisation"] = "jeopardization",
        ["agonisation"] = "agonization",

        // ---- -ence / misc ----
        ["defence"] = "defense", ["offence"] = "offense", ["licence"] = "license",
        ["pretence"] = "pretense", ["practise"] = "practice", ["cheque"] = "check",
        ["programme"] = "program", ["grey"] = "gray", ["tyre"] = "tire",
        ["kerb"] = "curb", ["mould"] = "mold", ["moult"] = "molt",
        ["plough"] = "plow", ["sulphur"] = "sulfur", ["sulphate"] = "sulfate",
        ["sulphide"] = "sulfide", ["pyjamas"] = "pajamas",
        ["encyclopaedia"] = "encyclopedia", ["mediaeval"] = "medieval",
        ["anaemia"] = "anemia", ["oesophagus"] = "esophagus", ["foetus"] = "fetus",
        ["aluminium"] = "aluminum", ["whilst"] = "while", ["amongst"] = "among",
        ["amidst"] = "amid", ["learnt"] = "learned", ["spelt"] = "spelled",
        ["dreamt"] = "dreamed", ["spoilt"] = "spoiled", ["knelt"] = "kneeled",
        ["leant"] = "leaned", ["storey"] = "story", ["moustache"] = "mustache",
        ["sceptic"] = "skeptic", ["sceptical"] = "skeptical",
        ["scepticism"] = "skepticism", ["anaesthetic"] = "anesthetic",
        ["oestrogen"] = "estrogen", ["paediatric"] = "pediatric",
        ["haemoglobin"] = "hemoglobin", ["haemophilia"] = "hemophilia",
        ["haemorrhage"] = "hemorrhage",
    };

    // Words ending in these suffixes that are safe to transform wholesale.
    private static readonly (string Suffix, string Replacement)[] SafeSuffixes =
    {
        ("litre", "liter"), ("metre", "meter"), ("centre", "center"),
    };

    private static readonly char[] Apostrophes = { '\'', '’' };

    private static readonly Regex WordToken = new(
        @"[A-Za-z]+(?:['’][A-Za-z]+)?", RegexOptions.Compiled);

    // Patterns that almost always indicate a UK spelling we haven't mapped —
    // reported as warnings instead of silently converted. (-re endings are too
    // ambiguous: store/figure/nature are identical in US English.)
    private static readonly Regex SuspectPattern = new(
        @"^\w*(isation|ogue)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly HashSet<string> SuspectAllow = new(StringComparer.OrdinalIgnoreCase)
    {
        // -ogue words identical in US English
        "prologue", "epilogue", "monologue", "synagogue", "dialogue",
        "catalogue", "analogue", "league", "plague", "vague", "colleague",
        "rogue", "rogues", "vogue", "vogues", "drogue",
        "demagogue", "pedagogue", "synagogues",
        // -isation words identical in US English
        "improvisation", "improvisations", "improvisational"
    };

    /// <summary>Returns UK words in the text that look British but aren't in the map.</summary>
    public static IEnumerable<string> SuspectUkWords(string text)
    {
        foreach (Match m in WordToken.Matches(text))
        {
            var w = m.Value;
            // Strip possessive 's, then a single plural s (not ss/us/is endings).
            if (w.EndsWith("'s") || w.EndsWith("’s")) w = w[..^2];
            else if (w.EndsWith('s') && w.Length > 4
                     && !w.EndsWith("ss") && !w.EndsWith("us") && !w.EndsWith("is"))
                w = w[..^1];
            if (w.Length < 4) continue;
            if (!SuspectPattern.IsMatch(w)) continue;
            if (SuspectAllow.Contains(w)) continue;
            if (Map.ContainsKey(w.ToLowerInvariant())) continue;
            yield return w;
        }
    }

    /// <summary>Converts UK spellings to US in the given text, preserving case.</summary>
    public static string Convert(string text)
        => WordToken.Replace(text, m => ConvertWord(m.Value));

    private static string ConvertWord(string word)
    {
        // Possessives/contractions: convert the stem, keep the apostrophe suffix.
        var apos = word.LastIndexOfAny(Apostrophes);
        if (apos > 0)
        {
            var stem = word[..apos];
            var suffix = word[apos..];
            if (TryLookup(stem.ToLowerInvariant(), out var stemUs))
                return ApplyCase(stem, stemUs) + suffix;
            return word;
        }

        var lower = word.ToLowerInvariant();
        if (TryLookup(lower, out var us)) return ApplyCase(word, us);

        // Safe suffix rules (litre→liter covers millilitre etc.).
        foreach (var (suffix, repl) in SafeSuffixes)
        {
            if (lower.EndsWith(suffix, StringComparison.Ordinal) && lower.Length > suffix.Length)
            {
                var stem = lower[..^suffix.Length];
                return ApplyCase(word, stem + repl);
            }
            if (lower == suffix)
                return ApplyCase(word, repl);
        }

        return word;
    }

    /// <summary>
    /// Dictionary lookup with simple inflection handling:
    /// exact → drop 's' → drop "'s"/"es" → -ed → -ing → -al.
    /// </summary>
    private static bool TryLookup(string w, out string us)
    {
        us = "";
        if (Map.TryGetValue(w, out us!)) return true;

        // Plural / possessive-ish: "colours" → "colour"+s
        if (w.EndsWith('s') && w.Length > 3)
        {
            var stem = w[..^1];
            if (Map.TryGetValue(stem, out us!)) { us += "s"; return true; }
            // "organisations" handled above; "buses"-style es: try dropping "es"
            if (w.EndsWith("es", StringComparison.Ordinal) && w.Length > 4)
            {
                stem = w[..^2];
                if (Map.TryGetValue(stem, out us!)) { us += "es"; return true; }
            }
        }

        // -ed: "coloured" → colour+ed ; "organised" → organise+d
        if (w.EndsWith("ed", StringComparison.Ordinal) && w.Length > 4)
        {
            var stem = w[..^1]; // drop 'd'
            if (Map.TryGetValue(stem, out us!)) { us += "d"; return true; }
            stem = w[..^2]; // drop 'ed'
            if (Map.TryGetValue(stem, out us!)) { us += "ed"; return true; }
            if (Map.TryGetValue(stem + "e", out us!)) { us = us.TrimEnd('e') + "ed"; return true; }
        }

        // -ing: "colouring" → colour+ing ; "organising" → organiz+ing
        if (w.EndsWith("ing", StringComparison.Ordinal) && w.Length > 5)
        {
            var stem = w[..^3];
            if (Map.TryGetValue(stem, out us!)) { us += "ing"; return true; }
            if (Map.TryGetValue(stem + "e", out us!)) { us = us.TrimEnd('e') + "ing"; return true; }
        }

        // -al: "organisational" → organization+al
        if (w.EndsWith("al", StringComparison.Ordinal) && w.Length > 5)
        {
            var stem = w[..^2];
            if (Map.TryGetValue(stem, out us!)) { us += "al"; return true; }
        }

        // -ful: "colourful" → color+ful
        if (w.EndsWith("ful", StringComparison.Ordinal) && w.Length > 5)
        {
            var stem = w[..^3];
            if (Map.TryGetValue(stem, out us!)) { us += "ful"; return true; }
        }

        return false;
    }

    private static string ApplyCase(string original, string us)
    {
        if (original.Length == 0) return us;
        if (original.All(char.IsUpper)) return us.ToUpperInvariant();
        if (char.IsUpper(original[0]))
            return char.ToUpperInvariant(us[0]) + us[1..];
        return us;
    }
}
