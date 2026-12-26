using System.Text.RegularExpressions;

namespace isaaholic.POTranslate.Core;

/// <summary>Finds the parts of a text that a translation must keep as they are.</summary>
internal static partial class Placeholders
{
    // A percent sign after a digit is a percentage: "50%dən" has no %d in it.
    [GeneratedRegex("""
        (?<tag> </?[a-zA-Z][^<>]*> )
        | (?<entity> &(?:[a-zA-Z]+|\#\d+); )
        | (?<brace> \{\{[^{}]*\}\} | \$?\{[^{}]*\} )
        | %%
        | (?<printf> (?<!\d) % (?<order> \d+\$ | \(\w+\) )? (?: [+\#0] | -(?=\d) )* (?:\d+|\*)? (?:\.(?:\d+|\*))?
            (?: hh|h|ll|l|L|z|j|t|q )? (?<type> [diouxXeEfFgGaAcsSpn@] ) )
        | (?<qt> %L?\d{1,2} )
        """, RegexOptions.IgnorePatternWhitespace)]
    public static partial Regex Pattern();

    /// <summary>True when there are words to translate next to the placeholders.</summary>
    public static bool HasWords(string text) => Pattern().Replace(text, "").Any(char.IsLetter);

    /// <summary>
    /// The placeholder for the number in a plural text, or null when it is not clear which one it is.
    /// </summary>
    public static string? FindNumber(string text)
    {
        var matches = Pattern().Matches(text);
        var printf = matches.Where(match => match.Groups["type"].Value is "d" or "i" or "u").ToList();
        var candidates = printf.Count > 0 ? printf : matches.Where(match => match.Groups["brace"].Success).ToList();
        return candidates.Count == 1 ? candidates[0].Value : null;
    }

    /// <summary>Says what is wrong with the placeholders of a translation, or null when they are right.</summary>
    public static string? FindProblem(string source, string translation)
    {
        var expected = Pattern().Matches(source);
        var actual = Pattern().Matches(translation);

        var missing = Names(expected).ToList();
        var extra = new List<string>();
        foreach (var name in Names(actual))
        {
            if (!missing.Remove(name))
            {
                extra.Add(name);
            }
        }
        if (missing.Count > 0)
        {
            return $"the translation lost {string.Join(", ", missing)}";
        }
        if (extra.Count > 0)
        {
            return $"the translation added {string.Join(", ", extra)}";
        }

        // "%s has %d" reads its arguments in order, so another order would print
        // the wrong ones, or crash a C program.
        return InOrder(expected).SequenceEqual(InOrder(actual))
            ? null
            : $"the translation changed the order of {string.Join(", ", InOrder(expected))}";
    }

    private static IEnumerable<string> Names(MatchCollection matches) => matches.Select(match =>
        match.Groups["tag"].Success ? Spaces().Replace(match.Value, "") : match.Value);

    private static IEnumerable<string> InOrder(MatchCollection matches) => matches
        .Where(match => match.Groups["printf"].Success && !match.Groups["order"].Success)
        .Select(match => match.Value);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
