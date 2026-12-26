using System.Globalization;
using System.Text.RegularExpressions;

namespace isaaholic.POTranslate.Core;

/// <summary>The <c>Plural-Forms</c> of a language: how many forms, and which numbers use each.</summary>
internal sealed partial class PluralRule
{
    private const string One = "nplurals=1; plural=0;";
    private const string NotOne = "nplurals=2; plural=(n != 1);";
    private const string MoreThanOne = "nplurals=2; plural=(n > 1);";
    private const string Slavic = "nplurals=3; plural=(n%10==1 && n%100!=11 ? 0 : n%10>=2 && n%10<=4 && (n%100<10 || n%100>=20) ? 1 : 2);";
    private const string Czech = "nplurals=3; plural=(n==1) ? 0 : (n>=2 && n<=4) ? 1 : 2;";

    // For files without a rule of their own. Mostly the rules that gettext's msginit writes.
    private static readonly Dictionary<string, string> Defaults = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ar"] = "nplurals=6; plural=(n==0 ? 0 : n==1 ? 1 : n==2 ? 2 : n%100>=3 && n%100<=10 ? 3 : n%100>=11 ? 4 : 5);",
        ["cs"] = Czech,
        ["sk"] = Czech,
        ["ga"] = "nplurals=3; plural=n==1 ? 0 : n==2 ? 1 : 2;",
        ["lt"] = "nplurals=3; plural=(n%10==1 && n%100!=11 ? 0 : n%10>=2 && (n%100<10 || n%100>=20) ? 1 : 2);",
        ["lv"] = "nplurals=3; plural=(n%10==1 && n%100!=11 ? 0 : n != 0 ? 1 : 2);",
        ["pl"] = "nplurals=3; plural=(n==1 ? 0 : n%10>=2 && n%10<=4 && (n%100<10 || n%100>=20) ? 1 : 2);",
        ["ro"] = "nplurals=3; plural=n==1 ? 0 : (n==0 || (n%100 > 0 && n%100 < 20)) ? 1 : 2;",
        ["sl"] = "nplurals=4; plural=(n%100==1 ? 0 : n%100==2 ? 1 : n%100==3 || n%100==4 ? 2 : 3);",
        ["fr"] = MoreThanOne,
        ["pt-BR"] = MoreThanOne,
    };

    static PluralRule()
    {
        foreach (var language in "be bs hr ru sr uk".Split(' '))
        {
            Defaults[language] = Slavic;
        }
        foreach (var language in "id ja km ko lo ms my th vi zh".Split(' '))
        {
            Defaults[language] = One;
        }
        foreach (var language in ("af az bg bn ca da de el en eo es et eu fi gl he hi hu hy it ka kk ky mn nb "
            + "ne nl nn no pt sq sv sw ta te tk tr ur uz").Split(' '))
        {
            Defaults[language] = NotOne;
        }
    }

    private const int Highest = 1000;
    private readonly int[] _formOf;

    public int Count { get; }

    /// <summary>The form for exactly one.</summary>
    public int Singular => _formOf[1];

    /// <exception cref="PoFormatException">The rule cannot be read.</exception>
    public PluralRule(string header)
    {
        var match = HeaderPattern().Match(header);
        if (!match.Success)
        {
            throw Error(header);
        }
        Count = int.Parse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
        try
        {
            var form = new Parser(match.Groups[2].Value).Parse();
            _formOf = [.. Enumerable.Range(0, Highest + 1).Select(n => (int)form(n))];
        }
        catch (Exception e) when (e is FormatException or OverflowException or DivideByZeroException)
        {
            throw Error(header);
        }
        if (_formOf.Any(form => form < 0 || form >= Count))
        {
            throw Error(header);
        }
    }

    /// <summary>The usual rule of a language, or null when it is not known.</summary>
    public static string? DefaultFor(string language) =>
        Defaults.GetValueOrDefault(language) ?? Defaults.GetValueOrDefault(language.Split('-')[0]);

    /// <summary>
    /// A number that uses this form, to translate "5 files" in place of "%d files".
    /// Null when no small number does.
    /// </summary>
    public int? SampleFor(int form)
    {
        if (form == Singular && Count > 1)
        {
            return 1;
        }
        var sample = Array.IndexOf(_formOf, form, 2);
        return sample >= 0 ? sample : _formOf[0] == form ? 0 : null;
    }

    private static PoFormatException Error(string header) => new($"Cannot read the plural rule \"{header}\".");

    [GeneratedRegex(@"^\s*nplurals\s*=\s*([1-9])\s*;\s*plural\s*=\s*([^;]+);?\s*$")]
    private static partial Regex HeaderPattern();

    /// <summary>Reads the C expression of a rule.</summary>
    private sealed partial class Parser(string text)
    {
        private static readonly string[][] Levels =
        [
            ["||"], ["&&"], ["==", "!="], ["<=", ">=", "<", ">"], ["+", "-"], ["*", "/", "%"],
        ];

        private readonly string[] _tokens = [.. TokenPattern().Matches(text).Select(match => match.Value)];
        private int _next;

        public Func<long, long> Parse()
        {
            var result = Conditional();
            return _next == _tokens.Length ? result : throw new FormatException();
        }

        private Func<long, long> Conditional()
        {
            var condition = Binary(0);
            if (!Take("?"))
            {
                return condition;
            }
            var yes = Conditional();
            Expect(":");
            var no = Conditional();
            return n => condition(n) != 0 ? yes(n) : no(n);
        }

        private Func<long, long> Binary(int level)
        {
            if (level == Levels.Length)
            {
                return Unary();
            }
            var left = Binary(level + 1);
            while (Array.Find(Levels[level], Take) is { } op)
            {
                left = Combine(op, left, Binary(level + 1));
            }
            return left;
        }

        private Func<long, long> Unary()
        {
            if (Take("!"))
            {
                var value = Unary();
                return n => value(n) == 0 ? 1 : 0;
            }
            if (Take("("))
            {
                var value = Conditional();
                Expect(")");
                return value;
            }
            if (Take("n"))
            {
                return n => n;
            }
            var number = _next < _tokens.Length
                ? long.Parse(_tokens[_next++], NumberStyles.None, CultureInfo.InvariantCulture)
                : throw new FormatException();
            return _ => number;
        }

        private static Func<long, long> Combine(string op, Func<long, long> a, Func<long, long> b) => op switch
        {
            "||" => n => a(n) != 0 || b(n) != 0 ? 1 : 0,
            "&&" => n => a(n) != 0 && b(n) != 0 ? 1 : 0,
            "==" => n => a(n) == b(n) ? 1 : 0,
            "!=" => n => a(n) != b(n) ? 1 : 0,
            "<=" => n => a(n) <= b(n) ? 1 : 0,
            ">=" => n => a(n) >= b(n) ? 1 : 0,
            "<" => n => a(n) < b(n) ? 1 : 0,
            ">" => n => a(n) > b(n) ? 1 : 0,
            "+" => n => a(n) + b(n),
            "-" => n => a(n) - b(n),
            "*" => n => a(n) * b(n),
            "/" => n => a(n) / b(n),
            _ => n => a(n) % b(n),
        };

        private bool Take(string token)
        {
            if (_next < _tokens.Length && _tokens[_next] == token)
            {
                _next++;
                return true;
            }
            return false;
        }

        private void Expect(string token)
        {
            if (!Take(token))
            {
                throw new FormatException();
            }
        }

        [GeneratedRegex(@"\d+|\|\||&&|[=!<>]=|\S")]
        private static partial Regex TokenPattern();
    }
}
