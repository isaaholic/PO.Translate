using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Google.Cloud.Translation.V2;

namespace isaaholic.POTranslate.Core;

/// <summary>Translates with Google Cloud Translation (Basic).</summary>
public sealed partial class GoogleTranslator : ITranslator
{
    // Google's limit for one request.
    private const int MaxTexts = 128;

    private readonly TranslationClient _client;

    /// <param name="apiKey">A Google Cloud API key for the Cloud Translation API.</param>
    public GoogleTranslator(string apiKey)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);
        _client = TranslationClient.CreateFromApiKey(apiKey);
    }

    /// <param name="client">A client of your own, for example one that signs in with a service account.</param>
    public GoogleTranslator(TranslationClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        _client = client;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> TranslateAsync(
        IReadOnlyList<string> texts,
        string from,
        string to,
        CancellationToken cancellationToken = default)
    {
        // Google reads HTML, which has no line breaks, so each line goes on its own.
        var lines = texts.Select(text => text.Split('\n')).ToList();
        var toSend = lines.SelectMany(parts => parts).Where(Placeholders.HasWords).Distinct().ToList();

        var translated = new Dictionary<string, string>();
        foreach (var chunk in toSend.Chunk(MaxTexts))
        {
            var results = await _client.TranslateHtmlAsync(
                chunk.Select(ToHtml), ToGoogleCode(to), ToGoogleCode(from), null, cancellationToken)
                .ConfigureAwait(false);
            foreach (var (line, result) in chunk.Zip(results))
            {
                translated[line] = Spacing.Copy(line, FromHtml(result.TranslatedText));
            }
        }

        return [.. lines.Select(parts =>
            string.Join('\n', parts.Select(line => translated.GetValueOrDefault(line, line))))];
    }

    internal static string ToHtml(string text)
    {
        var html = new StringBuilder();
        var end = 0;
        foreach (var match in Placeholders.Pattern().Matches(text).Cast<Match>())
        {
            html.Append(Encode(text[end..match.Index]));
            // Google leaves tags alone. Everything else needs a "do not translate" mark.
            html.Append(match.Groups["tag"].Success
                ? match.Value
                : $"<span translate=\"no\">{Encode(match.Value)}</span>");
            end = match.Index + match.Length;
        }
        return html.Append(Encode(text[end..])).ToString();
    }

    // WebUtility.HtmlEncode would also write "é" as "&#233;", and Google charges by the character.
    private static string Encode(string text) =>
        text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

    internal static string FromHtml(string html) =>
        WebUtility.HtmlDecode(KeptPattern().Replace(html, "$1"));

    /// <summary>Google knows "de" and not "de-DE", "no" and not "nb", but tells apart "pt-BR" and "pt-PT".</summary>
    internal static string ToGoogleCode(string language)
    {
        var parts = language.Split('-');
        if (parts[0] == "nb")
        {
            return "no";
        }
        var isRegion = parts.Length == 2 && parts[1].Length is 2 or 3;
        return isRegion && parts[0].ToLowerInvariant() is not ("zh" or "pt" or "fr") ? parts[0] : language;
    }

    [GeneratedRegex("""<span\s+translate=["']?no["']?\s*>(.*?)</span>""", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex KeptPattern();
}
