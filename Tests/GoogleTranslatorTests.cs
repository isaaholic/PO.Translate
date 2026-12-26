using Google.Cloud.Translation.V2;

namespace isaaholic.POTranslate.Tests;

public class GoogleTranslatorTests
{
    [Fact]
    public async Task Placeholders_are_marked_and_come_back()
    {
        var google = new FakeGoogle(html => html.Replace("Save", "Yadda saxla").Replace("to", "bura:"));
        var result = await new GoogleTranslator(google).TranslateAsync(["Save %s to <b>{0}</b> & \"é\"&nbsp;"], "en", "az");
        Assert.Equal(
            "Save <span translate=\"no\">%s</span> to <b><span translate=\"no\">{0}</span></b> &amp; \"é\"<span translate=\"no\">&amp;nbsp;</span>",
            Assert.Single(google.Sent));
        Assert.Equal("Yadda saxla %s bura: <b>{0}</b> & \"é\"&nbsp;", Assert.Single(result));
    }

    [Fact]
    public async Task Entities_in_the_answer_are_decoded()
    {
        var google = new FakeGoogle(_ => "It&#39;s &quot;fine&quot;");
        Assert.Equal(["It's \"fine\""], await new GoogleTranslator(google).TranslateAsync(["x"], "az", "en"));
    }

    [Fact]
    public async Task Lines_keep_their_breaks_and_indentation()
    {
        var google = new FakeGoogle(html => $" {html.ToUpperInvariant()} ");
        Assert.Equal(["A:\n\n  - B"], await new GoogleTranslator(google).TranslateAsync(["a:\n\n  - b"], "en", "az"));
    }

    [Fact]
    public async Task Requests_have_at_most_128_texts()
    {
        var google = new FakeGoogle(html => html);
        var lines = string.Join('\n', Enumerable.Range(0, 200).Select(i => $"line {i}"));
        Assert.Equal([lines], await new GoogleTranslator(google).TranslateAsync([lines], "en", "az"));
        Assert.Equal([128, 72], google.Requests);
    }

    [Theory]
    [InlineData("de-DE", "de")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("zh-TW", "zh-TW")]
    [InlineData("nb", "no")]
    [InlineData("az", "az")]
    public void Language_codes_are_the_ones_google_knows(string code, string google) =>
        Assert.Equal(google, GoogleTranslator.ToGoogleCode(code));

    private sealed class FakeGoogle(Func<string, string> translate) : TranslationClient
    {
        public List<string> Sent { get; } = [];
        public List<int> Requests { get; } = [];

        public override Task<IList<TranslationResult>> TranslateHtmlAsync(
            IEnumerable<string> htmlItems, string targetLanguage, string? sourceLanguage = null,
            TranslationModel? model = null, CancellationToken cancellationToken = default)
        {
            var items = htmlItems.ToList();
            Sent.AddRange(items);
            Requests.Add(items.Count);
            return Task.FromResult<IList<TranslationResult>>([.. items.Select(html =>
                new TranslationResult(html, translate(html), sourceLanguage, sourceLanguage, targetLanguage, model, null))]);
        }
    }
}
