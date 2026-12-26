namespace isaaholic.POTranslate.Tests;

public class PoTranslatorTests : FileTest
{
    private static readonly FakeTranslator Upper = new(text => text.ToUpperInvariant());

    private async Task<(string Text, PoResult Result)> Run(
        string text, Func<string, string> translate, string? to = null, bool overwrite = false)
    {
        var path = Write(text);
        var result = await new PoTranslator(new FakeTranslator(translate))
            .TranslateFileAsync(path, to: to, overwrite: overwrite);
        return (await File.ReadAllTextAsync(path), result);
    }

    // The bugs of 1.1.1.

    [Fact]
    public async Task Text_after_a_multi_line_msgid_is_kept()
    {
        var (text, _) = await Run(
            Header + "msgid \"\"\n\"Hello\\n\"\n\"World\"\nmsgstr \"\"\n\n#: next.c:1\nmsgid \"Next\"\nmsgstr \"\"\n",
            source => source == "Next" ? "Növbəti" : "Salam\nDünya");
        Assert.Equal(
            Header + "msgid \"\"\n\"Hello\\n\"\n\"World\"\nmsgstr \"\"\n\"Salam\\n\"\n\"Dünya\"\n\n#: next.c:1\nmsgid \"Next\"\nmsgstr \"Növbəti\"\n",
            text);
    }

    [Fact]
    public async Task Human_translations_are_kept()
    {
        const string body = "msgid \"Save\"\nmsgstr \"Yadda saxla (insan)\"\n";
        var (text, result) = await Run(Header + body, _ => "MACHINE");
        Assert.Equal(Header + body, text);
        Assert.Equal((0, 1), (result.Translated, result.Skipped));
    }

    [Fact]
    public async Task A_second_file_does_not_contain_the_first()
    {
        var translator = new PoTranslator(Upper);
        var first = Write(Header + "msgid \"one\"\nmsgstr \"\"\n", "1.po");
        var second = Write(Header + "msgid \"two\"\nmsgstr \"\"\n", "2.po");
        await translator.TranslateFileAsync(first);
        await translator.TranslateFileAsync(second);
        Assert.Equal(Header + "msgid \"two\"\nmsgstr \"TWO\"\n", await File.ReadAllTextAsync(second));
    }

    [Fact]
    public async Task Quotes_and_backslashes_are_escaped()
    {
        var (text, _) = await Run(Header + "msgid \"Press “OK”\"\nmsgstr \"\"\n", _ => "\"OK\" \\ “düymə”");
        Assert.EndsWith("msgstr \"\\\"OK\\\" \\\\ “düymə”\"\n", text);
    }

    [Fact]
    public async Task Three_plural_forms_get_the_right_words()
    {
        var russian = Header.Replace("Language: az", "Language: ru").Replace(
            "nplurals=2; plural=(n != 1);",
            "nplurals=3; plural=(n%10==1 && n%100!=11 ? 0 : n%10>=2 && n%10<=4 && (n%100<10 || n%100>=20) ? 1 : 2);");
        var (text, result) = await Run(
            russian + "msgid \"%d file\"\nmsgid_plural \"%d files\"\nmsgstr[0] \"\"\nmsgstr[1] \"\"\nmsgstr[2] \"\"\n",
            source => source switch { "1 file" => "1 файл", "2 files" => "2 файла", "5 files" => "5 файлов", _ => "?" });
        Assert.Empty(result.Failed);
        Assert.EndsWith("msgstr[0] \"%d файл\"\nmsgstr[1] \"%d файла\"\nmsgstr[2] \"%d файлов\"\n", text);
    }

    [Fact]
    public async Task A_missing_file_is_an_error() =>
        await Assert.ThrowsAsync<FileNotFoundException>(() => new PoTranslator(Upper).TranslateFileAsync(At("no.po")));

    // Placeholders.

    [Theory]
    [InlineData("Hi %s", "Salam", "lost %s")]
    [InlineData("Hi {0}", "Salam {1}", "lost {0}")]
    [InlineData("%s has %d", "%d var %s", "order")]
    [InlineData("<b>Hi</b>", "<b>Salam", "lost </b>")]
    [InlineData("Hi", "Salam %s", "added %s")]
    [InlineData("Hi", " ", "empty")]
    public async Task A_broken_translation_is_reported_and_not_written(string source, string translation, string reason)
    {
        var before = Header + $"msgid \"{source}\"\nmsgstr \"\"\n";
        var (text, result) = await Run(before, _ => translation);
        Assert.Equal(before, text);
        var failure = Assert.Single(result.Failed);
        Assert.Contains(reason, failure.Reason);
        Assert.Equal((7, source), (failure.Line, failure.Id));
    }

    [Theory]
    [InlineData("50% off", "50%-dən çox endirim")]
    [InlineData("{0} of {1}", "{1}-dən {0}")]
    [InlineData("%1$s: %2$s", "%2$s: %1$s")]
    [InlineData("a<br/>b", "a<br />b")]
    public async Task A_good_translation_is_accepted(string source, string translation)
    {
        var (_, result) = await Run(Header + $"msgid \"{source}\"\nmsgstr \"\"\n", _ => translation);
        Assert.Equal(1, result.Translated);
    }

    [Fact]
    public async Task Text_without_words_is_copied_and_not_sent()
    {
        var translator = new FakeTranslator(_ => throw new InvalidOperationException());
        var path = Write(Header + "msgid \"%s: %d\"\nmsgstr \"\"\n");
        await new PoTranslator(translator).TranslateFileAsync(path);
        Assert.EndsWith("msgstr \"%s: %d\"\n", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Line_breaks_around_the_text_are_kept()
    {
        var (text, _) = await Run(Header + "msgid \"\\n Done\\n\"\nmsgstr \"\"\n", source =>
        {
            Assert.Equal("Done", source);
            return "Hazırdır ";
        });
        Assert.EndsWith("msgstr \"\"\n\"\\n\"\n\" Hazırdır\\n\"\n", text);
    }

    // Plural forms.

    [Fact]
    public async Task An_unclear_number_is_translated_again_with_its_placeholder()
    {
        var (text, result) = await Run(
            Header + "msgid \"One file\"\nmsgid_plural \"%d files\"\nmsgstr[0] \"\"\nmsgstr[1] \"\"\n",
            source => source switch { "One file" => "Bir fayl", "2 files" => "iki fayl", "%d files" => "%d fayl", _ => "?" });
        Assert.Empty(result.Failed);
        Assert.EndsWith("msgstr[0] \"Bir fayl\"\nmsgstr[1] \"%d fayl\"\n", text);
    }

    [Fact]
    public async Task A_plural_form_that_a_person_wrote_is_kept()
    {
        var (text, _) = await Run(
            Header + "msgid \"%d file\"\nmsgid_plural \"%d files\"\nmsgstr[0] \"insan %d\"\nmsgstr[1] \"\"\n",
            source => source.Replace("files", "fayl"));
        Assert.EndsWith("msgstr[0] \"insan %d\"\nmsgstr[1] \"%d fayl\"\n", text);
    }

    [Theory]
    [InlineData("ru", 3)]
    [InlineData("ja", 1)]
    [InlineData("az", 2)]
    [InlineData("ar", 6)]
    [InlineData("pt_BR", 2)]
    public async Task A_template_gets_the_language_and_as_many_forms_as_it_needs(string to, int forms)
    {
        var (text, result) = await Run(Template, source => source, to);
        Assert.Empty(result.Failed);
        Assert.Contains($"\"Language: {to}\\n\"", text);
        Assert.Contains($"\"Plural-Forms: nplurals={forms};", text);
        Assert.Contains("charset=UTF-8", text);
        Assert.Equal(forms, text.Split("msgstr[").Length - 1);
    }

    [Fact]
    public async Task An_unknown_plural_rule_fails_only_the_plural_entries()
    {
        var (text, result) = await Run(Template, source => source, "tlh");
        Assert.Contains("plural rule", Assert.Single(result.Failed).Reason);
        Assert.Contains("msgstr \"Hello\"", text);
    }

    // Languages.

    [Fact]
    public async Task Two_languages_are_not_mixed()
    {
        var error = await Assert.ThrowsAsync<PoFormatException>(() =>
            Run(Header + "msgid \"a\"\nmsgstr \"b\"\n\nmsgid \"c\"\nmsgstr \"\"\n", source => source, "ru"));
        Assert.Contains("mix", error.Message);
    }

    [Fact]
    public async Task Overwrite_replaces_translations_language_and_plural_rule()
    {
        var (text, result) = await Run(
            Header + "msgid \"%d a\"\nmsgid_plural \"%d b\"\nmsgstr[0] \"x\"\nmsgstr[1] \"y\"\n",
            source => source, "ru", overwrite: true);
        Assert.Equal((1, 0), (result.Translated, result.Skipped));
        Assert.Contains("Language: ru", text);
        Assert.Contains("nplurals=3", text);
        Assert.EndsWith("msgstr[0] \"%d a\"\nmsgstr[1] \"%d b\"\nmsgstr[2] \"%d b\"\n", text);
    }

    [Fact]
    public async Task Language_codes_reach_the_translator_with_a_dash()
    {
        var translator = new FakeTranslator(text => text);
        await new PoTranslator(translator).TranslateFileAsync(Write(Template), to: "pt_BR.UTF-8");
        Assert.Equal(("en", "pt-BR"), (translator.From, translator.To));
    }

    [Fact]
    public async Task The_language_must_be_known()
    {
        var error = await Assert.ThrowsAsync<PoFormatException>(() => Run("msgid \"a\"\nmsgstr \"\"\n", _ => "b"));
        Assert.Contains("Language", error.Message);
    }

    // Files.

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    public async Task Everything_else_stays_as_it_is(string newLine)
    {
        var rest = ("# Translators:   keep\n" + Header
            + "#. note\n#: a.c:1 b.c:2\n#, fuzzy, c-format\n#| msgid \"Old\"\nmsgctxt \"menu\"\nmsgid \"Save\"\nmsgstr \"Yadda saxla\"\n\n"
            + "\tmsgid   \"A long line that is already on one line in the file and is longer than eighty characters\"\n"
            + "msgstr \"{0}\"\n\n#~ msgid \"Gone\"\n#~ msgstr \"Getdi\"").Replace("\n", newLine);
        var path = Write("\uFEFF" + rest.Replace("{0}", ""));
        await new PoTranslator(new FakeTranslator(_ => "Uzun")).TranslateFileAsync(path);
        Assert.Equal("\uFEFF" + rest.Replace("{0}", "Uzun"), System.Text.Encoding.UTF8.GetString(await File.ReadAllBytesAsync(path)));
    }

    [Fact]
    public async Task Output_leaves_the_source_alone_and_does_not_replace_a_file()
    {
        var before = Header + "msgid \"a\"\nmsgstr \"\"\n";
        var path = Write(before);
        var translator = new PoTranslator(Upper);
        await translator.TranslateFileAsync(path, output: At("b.po"));
        Assert.Equal(before, await File.ReadAllTextAsync(path));
        Assert.Equal(Header + "msgid \"a\"\nmsgstr \"A\"\n", await File.ReadAllTextAsync(At("b.po")));
        await Assert.ThrowsAsync<IOException>(() => translator.TranslateFileAsync(path, output: At("b.po")));
    }

    [Theory]
    [InlineData("msgid \"a\"\nmsgstr \"b\n", "Line 2")]
    [InlineData("msgid \"a\"\n\nmsgid \"b\"\nmsgstr \"\"\n", "Line 1")]
    [InlineData("\"a\"\n", "Line 1")]
    [InlineData("msgid \"a\"\nmsgstr \"a \"b\" c\"\n", "Line 2")]
    [InlineData("hello\n", "Line 1")]
    public async Task A_broken_file_is_an_error_with_the_line(string text, string line)
    {
        var error = await Assert.ThrowsAsync<PoFormatException>(() => Run(text, _ => "", "az"));
        Assert.StartsWith(line, error.Message);
    }

    [Fact]
    public async Task Other_encodings_are_refused()
    {
        await File.WriteAllBytesAsync(At("a.po"), [.. "msgid \""u8, 0xE9, .. "\"\nmsgstr \"\"\n"u8]);
        var error = await Assert.ThrowsAsync<PoFormatException>(() =>
            new PoTranslator(Upper).TranslateFileAsync(At("a.po"), to: "az"));
        Assert.Contains("msgconv", error.Message);
    }

    // The service.

    [Fact]
    public async Task Texts_are_sent_once_and_in_groups()
    {
        var translator = new FakeTranslator(text => text);
        var entries = Enumerable.Range(0, 120).Select(i => $"msgctxt \"{i}\"\nmsgid \"word{(char)('a' + i % 60 / 26)}{(char)('a' + i % 60 % 26)}\"\nmsgstr \"\"\n");
        var reports = new List<PoProgress>();
        var result = await new PoTranslator(translator).TranslateFileAsync(
            Write(Header + string.Join('\n', entries)), progress: new Reporter(reports.Add));
        Assert.Equal(120, result.Translated);
        Assert.Equal([50, 10], translator.Calls.Select(call => call.Length));
        Assert.Equal([new PoProgress(100, 120), new PoProgress(120, 120)], reports);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_error_of_the_service_keeps_the_finished_part(bool overwrite)
    {
        var entries = string.Join('\n', Enumerable.Range(0, 60).Select(i => $"msgctxt \"{i}\"\nmsgid \"w{(char)('a' + i / 26)}{(char)('a' + i % 26)}\"\nmsgstr \"\"\n"));
        var calls = 0;
        var path = Write(Header + entries);
        var translator = new PoTranslator(new FakeTranslator(text => ++calls > 50 ? throw new HttpRequestException("down") : "ok"));
        await Assert.ThrowsAsync<HttpRequestException>(() => translator.TranslateFileAsync(path, overwrite: overwrite));
        Assert.Equal(overwrite ? 0 : 50, (await File.ReadAllTextAsync(path)).Split("msgstr \"ok\"").Length - 1);
    }

    [Fact]
    public async Task A_wrong_number_of_results_is_an_error()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new PoTranslator(new Silent()).TranslateFileAsync(Write(Header + "msgid \"a\"\nmsgstr \"\"\n")));
    }

    // The official gettext tool reads the results.

    [MsgfmtFact]
    public async Task Msgfmt_accepts_the_results()
    {
        foreach (var to in new[] { "az", "ru", "ja", "ar", "pl", "sl", "pt_BR", "lv" })
        {
            await Run(Template, source => source.Replace("Hello", "“Sa\"lam”\\"), to);
            Assert.Contains("3 translated messages", await Msgfmt(At("a.po")));
        }
    }

    private const string Template =
        "#, fuzzy\nmsgid \"\"\nmsgstr \"\"\n\"Project-Id-Version: demo\\n\"\n\"PO-Revision-Date: 2026-12-26 12:00+0400\\n\"\n"
        + "\"Last-Translator: a\\n\"\n\"Language-Team: b\\n\"\n\"Language: \\n\"\n\"MIME-Version: 1.0\\n\"\n"
        + "\"Content-Type: text/plain; charset=CHARSET\\n\"\n\"Content-Transfer-Encoding: 8bit\\n\"\n"
        + "\"Plural-Forms: nplurals=INTEGER; plural=EXPRESSION;\\n\"\n\n"
        + "msgid \"Hello\"\nmsgstr \"\"\n\n#, c-format\nmsgid \"%d file\"\nmsgid_plural \"%d files\"\nmsgstr[0] \"\"\nmsgstr[1] \"\"\n\n"
        + "msgid \"First\\n\"\n\"second\\n\"\nmsgstr \"\"\n";

    private sealed class Silent : ITranslator
    {
        public Task<IReadOnlyList<string>> TranslateAsync(
            IReadOnlyList<string> texts, string from, string to, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>>([]);
    }

    private sealed class Reporter(Action<PoProgress> report) : IProgress<PoProgress>
    {
        public void Report(PoProgress value) => report(value);
    }
}
