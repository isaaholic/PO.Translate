namespace isaaholic.POTranslate.Tests;

public class PluralRuleTests
{
    [Theory]
    [InlineData("ru", new[] { 1, 2, 5 })]
    [InlineData("ar", new[] { 0, 1, 2, 3, 11, 100 })]
    [InlineData("ro", new[] { 1, 2, 20 })]
    [InlineData("sl", new[] { 1, 2, 3, 5 })]
    [InlineData("az", new[] { 1, 2 })]
    [InlineData("fr", new[] { 1, 2 })]
    [InlineData("ja", new[] { 2 })]
    public void Each_form_has_a_number_that_uses_it(string language, int[] samples)
    {
        var rule = new PluralRule(PluralRule.DefaultFor(language)!);
        Assert.Equal(samples, Enumerable.Range(0, rule.Count).Select(form => rule.SampleFor(form)!.Value));
    }

    [Theory]
    [InlineData("nplurals=2; plural=n%0;")]
    [InlineData("nplurals=2; plural=(n;")]
    [InlineData("nplurals=2; plural=system(n);")]
    [InlineData("nplurals=1; plural=n;")]
    [InlineData("nonsense")]
    public void A_wrong_rule_is_an_error(string header) =>
        Assert.Throws<PoFormatException>(() => new PluralRule(header));
}
