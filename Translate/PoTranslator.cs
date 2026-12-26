using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace isaaholic.POTranslate.Core;

/// <summary>Fills the empty translations of gettext <c>.po</c> files.</summary>
/// <param name="translator">The service that translates the texts.</param>
public sealed partial class PoTranslator(ITranslator translator)
{
    private const int MaxTexts = 50;
    private const int MaxCharacters = 5000;

    private static readonly UTF8Encoding Utf8 = new(false, throwOnInvalidBytes: true);

    private readonly ITranslator _translator = translator ?? throw new ArgumentNullException(nameof(translator));

    /// <summary>
    /// Translates the entries of a <c>.po</c> or <c>.pot</c> file that have no translation yet.
    /// The rest of the file stays as it is.
    /// </summary>
    /// <param name="path">The file to translate.</param>
    /// <param name="from">Language of the <c>msgid</c> texts.</param>
    /// <param name="to">Language to translate to. By default the <c>Language</c> in the header of the file.</param>
    /// <param name="output">Where to write the result. By default the file itself is updated.</param>
    /// <param name="overwrite">Also replaces translations that exist, and an <paramref name="output"/> file that exists.</param>
    /// <param name="progress">Told about each finished group of entries.</param>
    /// <param name="cancellationToken">Stops the translation. What is finished by then is saved.</param>
    /// <exception cref="PoFormatException">The file cannot be read, or its language is not the requested one.</exception>
    /// <remarks>
    /// An error of the translation service ends the call with that exception. What is finished by
    /// then is saved, so a second call continues from there. With <paramref name="overwrite"/>
    /// nothing is saved then, because the file would be part old and part new.
    /// </remarks>
    public async Task<PoResult> TranslateFileAsync(
        string path,
        string from = "en",
        string? to = null,
        string? output = null,
        bool overwrite = false,
        IProgress<PoProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(from);

        var inPlace = output is null || Path.GetFullPath(output) == Path.GetFullPath(path);
        var target = inPlace ? path : output!;
        if (!inPlace && !overwrite && File.Exists(target))
        {
            throw new IOException($"{target} already exists.");
        }

        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var original = Decode(bytes);
        var file = new PoFile(original);

        // Not cancelled: a half-written file would be worse than a late stop.
        Task SaveAsync() => File.WriteAllTextAsync(target, file.ToString(), Utf8, CancellationToken.None);

        var translated = 0;
        try
        {
            var result = await TranslateAsync(
                file, Normalize(from), to is null ? null : Normalize(to), overwrite,
                done => translated = done, progress, cancellationToken).ConfigureAwait(false);
            if (!inPlace || file.ToString() != original)
            {
                await SaveAsync().ConfigureAwait(false);
            }
            return result;
        }
        catch when (translated > 0 && !overwrite)
        {
            await SaveAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<PoResult> TranslateAsync(
        PoFile file,
        string from,
        string? to,
        bool overwrite,
        Action<int> onTranslated,
        IProgress<PoProgress>? progress,
        CancellationToken cancellationToken)
    {
        var entries = file.Entries.Where(entry => !entry.IsHeader).ToList();
        var open = overwrite ? entries : entries.Where(IsOpen).ToList();
        (to, var isNewLanguage) = PrepareHeader(file, to, mixesLanguages: open.Count < entries.Count);
        if (from == to)
        {
            throw new PoFormatException($"The file is already in the language \"{to}\".");
        }

        var failed = new List<PoFailure>();
        var jobs = open.ToDictionary(entry => entry, _ => new Dictionary<int, string>());
        var needed = new Dictionary<PoEntry, int>();
        var pending = new List<Form>();

        var plurals = open.Exists(entry => entry.IdPlural is not null)
            ? PreparePlurals(file, to, isNewLanguage)
            : null;

        void Fail(PoEntry entry, string reason)
        {
            if (jobs.Remove(entry))
            {
                failed.Add(new PoFailure(entry.Line, entry.Id!, reason));
            }
        }

        foreach (var entry in open)
        {
            if (entry.IdPlural is null)
            {
                needed[entry] = 1;
                pending.Add(new Form(entry, 0, entry.Id!, null, null));
            }
            else if (plurals is null)
            {
                Fail(entry, $"the plural rule of \"{to}\" is not known; add a Plural-Forms line to the header");
            }
            else
            {
                needed[entry] = plurals.Count;
                foreach (var form in PluralForms(entry, plurals))
                {
                    var written = entry.Strings.Find(item => item.Index == form.Index)?.Value;
                    if (overwrite || string.IsNullOrEmpty(written))
                    {
                        pending.Add(form);
                    }
                    else
                    {
                        jobs[entry][form.Index] = written;
                    }
                }
            }
        }

        var translated = 0;
        void Finish(Form form, string translation)
        {
            if (!jobs.TryGetValue(form.Entry, out var values))
            {
                return;
            }
            if (Placeholders.FindProblem(form.Source, translation) is { } problem)
            {
                Fail(form.Entry, problem);
                return;
            }
            if (string.IsNullOrWhiteSpace(translation) && !string.IsNullOrWhiteSpace(form.Source))
            {
                Fail(form.Entry, "the translation is empty");
                return;
            }
            values[form.Index] = translation;
            if (values.Count < needed[form.Entry])
            {
                return;
            }
            if (form.Entry.IdPlural is null)
            {
                file.SetTranslation(form.Entry, translation);
            }
            else
            {
                file.SetPlurals(form.Entry, [.. Enumerable.Range(0, values.Count).Select(index => values[index])]);
            }
            jobs.Remove(form.Entry);
            onTranslated(++translated);
        }

        // Nothing to translate in "%s: %d" or "---".
        foreach (var form in pending.Where(form => !Placeholders.HasWords(form.Source)))
        {
            Finish(form, form.Source);
        }
        pending.RemoveAll(form => !Placeholders.HasWords(form.Source));

        while (pending.Count > 0)
        {
            var again = new List<Form>();
            foreach (var batch in Batches(pending.GroupBy(form => form.Text)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var texts = batch.Select(group => group.Key.Trim()).ToList();
                var results = await _translator.TranslateAsync(texts, from, to, cancellationToken).ConfigureAwait(false);
                if (results.Count != texts.Count)
                {
                    throw new InvalidOperationException(
                        $"The translator returned {results.Count} translations for {texts.Count} texts.");
                }

                foreach (var (forms, result) in batch.Zip(results))
                {
                    foreach (var form in forms)
                    {
                        var translation = Spacing.Copy(form.Source, result);
                        if (form.Number is null)
                        {
                            Finish(form, translation);
                        }
                        else if (PutPlaceholderBack(translation, form) is { } restored)
                        {
                            Finish(form, restored);
                        }
                        else
                        {
                            again.Add(form with { Number = null, Placeholder = null });
                        }
                    }
                }
                progress?.Report(new PoProgress(translated + failed.Count, open.Count));
            }
            pending = again;
        }

        failed.Sort((a, b) => a.Line.CompareTo(b.Line));
        return new PoResult(translated, entries.Count - open.Count, failed);
    }

    /// <summary>One text to translate: a <c>msgstr</c>, or one plural form.</summary>
    /// <param name="Entry">The entry it belongs to.</param>
    /// <param name="Index">The number of the plural form.</param>
    /// <param name="Source">The text in the file.</param>
    /// <param name="Number">A number to send in place of the placeholder.</param>
    /// <param name="Placeholder">The placeholder that <paramref name="Number"/> replaces.</param>
    private sealed record Form(PoEntry Entry, int Index, string Source, string? Number, string? Placeholder)
    {
        public string Text => Number is null ? Source : Source.Replace(Placeholder!, Number);
    }

    /// <summary>
    /// Languages with several plural forms choose the word by the number, so the
    /// translator gets "2 files" and "5 files" and not "%d files" twice.
    /// </summary>
    private static IEnumerable<Form> PluralForms(PoEntry entry, PluralRule rule)
    {
        for (var index = 0; index < rule.Count; index++)
        {
            var source = index == rule.Singular && rule.Count > 1 ? entry.Id! : entry.IdPlural!;
            var placeholder = Placeholders.FindNumber(source);
            var number = placeholder is null
                ? null
                : rule.SampleFor(index)?.ToString(CultureInfo.InvariantCulture);
            // Another number in the text would make it unclear which one to replace.
            yield return number is null || Digits().IsMatch(source.Replace(placeholder!, ""))
                ? new Form(entry, index, source, null, null)
                : new Form(entry, index, source, number, placeholder);
        }
    }

    private static string? PutPlaceholderBack(string translation, Form form)
    {
        var numbers = Digits().Matches(translation);
        return numbers.Count == 1 && numbers[0].Value == form.Number
            ? translation.Remove(numbers[0].Index, numbers[0].Length).Insert(numbers[0].Index, form.Placeholder!)
            : null;
    }

    private static IEnumerable<List<IGrouping<string, Form>>> Batches(IEnumerable<IGrouping<string, Form>> groups)
    {
        var batch = new List<IGrouping<string, Form>>();
        var characters = 0;
        foreach (var group in groups)
        {
            if (batch.Count == MaxTexts || batch.Count > 0 && characters + group.Key.Length > MaxCharacters)
            {
                yield return batch;
                batch = [];
                characters = 0;
            }
            batch.Add(group);
            characters += group.Key.Length;
        }
        if (batch.Count > 0)
        {
            yield return batch;
        }
    }

    private static bool IsOpen(PoEntry entry) => entry.Strings.Exists(item => item.Value == "");

    /// <summary>Checks the language of the file and writes it to the header.</summary>
    private static (string To, bool IsNewLanguage) PrepareHeader(PoFile file, string? to, bool mixesLanguages)
    {
        var charset = CharsetPattern().Match(file.GetHeader("Content-Type") ?? "").Groups[1].Value;
        if (charset.Length > 0 && charset.ToUpperInvariant() is not ("UTF-8" or "UTF8" or "ASCII" or "US-ASCII" or "CHARSET"))
        {
            throw NotUtf8();
        }
        if (charset is not ("" or "UTF-8" or "utf-8"))
        {
            file.SetHeader("Content-Type", "text/plain; charset=UTF-8");
        }

        var written = file.GetHeader("Language");
        var current = string.IsNullOrEmpty(written) ? null : Normalize(written);
        if (to is null)
        {
            return (current ?? throw new PoFormatException(
                "The header has no Language, so the language to translate to must be given."), false);
        }
        if (current is not null && mixesLanguages && Primary(current) != Primary(to))
        {
            throw new PoFormatException(
                $"The file has translations in \"{written}\", so adding \"{to}\" would mix two languages.");
        }
        var isOther = current is not null && Primary(current) != Primary(to);
        if (current is null || isOther)
        {
            file.SetHeader("Language", to.Replace('-', '_'));
        }
        return (to, isOther);
    }

    /// <summary>The plural rule of the file, or the usual one of the language, or null when neither is known.</summary>
    private static PluralRule? PreparePlurals(PoFile file, string to, bool isNewLanguage)
    {
        var header = file.GetHeader("Plural-Forms");
        if (!isNewLanguage && !string.IsNullOrEmpty(header) && !header.Contains("INTEGER") && !header.Contains("EXPRESSION"))
        {
            return new PluralRule(header);
        }
        if (PluralRule.DefaultFor(to) is not { } usual)
        {
            return null;
        }
        file.SetHeader("Plural-Forms", usual);
        return new PluralRule(usual);
    }

    private static string Decode(byte[] bytes)
    {
        try
        {
            return Utf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw NotUtf8();
        }
    }

    private static PoFormatException NotUtf8() =>
        new("The file is not UTF-8. Convert it first: msgconv --to-code=UTF-8 file.po -o file.po");

    /// <summary>"az_AZ.UTF-8" and "az-AZ" are the same language.</summary>
    private static string Normalize(string language) =>
        language.Trim().Split('.', '@')[0].Replace('_', '-');

    private static string Primary(string language) => language.Split('-')[0].ToLowerInvariant();

    [GeneratedRegex(@"charset=([^\s;]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CharsetPattern();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();
}
