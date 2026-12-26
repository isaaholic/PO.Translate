# PO.Translate

Translates gettext `.po` files with Google Translate, from C# or from the terminal.

- Fills only the empty translations. What a person wrote stays, and so do comments, wrapping and obsolete entries.
- Between any two languages that Google supports.
- Keeps `%s`, `{0}`, `{{name}}` and HTML tags. A translation that breaks one is reported and not written.
- Gives each plural form its own words: Russian gets "2 файла" and "5 файлов".
- Sends texts in groups, and equal texts once.

You need a [Google Cloud API key](https://support.google.com/googleapi/answer/6158862) with the Cloud Translation API turned on. Google [charges by the character](https://cloud.google.com/translate/pricing).

## In the terminal

```bash
dotnet tool install -g isaaholic.POTranslate.Cli
export POTRANSLATE_GOOGLE_KEY=your-key

potranslate az.po                            # the language comes from the file's header
potranslate locales/*.po                     # several files
potranslate messages.pot --to az -o az.po    # a new language from a template
```

| Option | |
| --- | --- |
| `--to` | Language to translate to. Default: the `Language` in the header |
| `--from` | Language of the `msgid` texts. Default: `en` |
| `-o`, `--output` | Write to another file. Default: update the file itself |
| `--overwrite` | Also replace translations that exist, and an output file that exists |

The exit code is 0 when every entry has a translation, 1 when some do not, and 2 for a wrong command.

## In C#

```bash
dotnet add package isaaholic.POTranslate.Core
```

```csharp
using isaaholic.POTranslate.Core;

var po = new PoTranslator(new GoogleTranslator(apiKey));
var result = await po.TranslateFileAsync("az.po", from: "en", to: "az");

Console.WriteLine($"{result.Translated} translated, {result.Skipped} already done");
foreach (var failure in result.Failed)
{
    Console.WriteLine($"line {failure.Line}: {failure.Reason}");
}
```

`TranslateFileAsync` also takes `output`, `overwrite`, `progress` and a `cancellationToken`. When Google returns an error halfway, you get the exception, and the finished part is saved: call it again to continue.

### Another translation service

```csharp
class MyTranslator : ITranslator
{
    public async Task<IReadOnlyList<string>> TranslateAsync(
        IReadOnlyList<string> texts, string from, string to, CancellationToken cancellationToken)
    {
        // Return one translation for each text, in the same order.
    }
}

var po = new PoTranslator(new MyTranslator());
```

## Good to know

- Files must be UTF-8. Convert others with `msgconv --to-code=UTF-8`.
- Entries marked `fuzzy` have a translation, so they are skipped.
- Machine translation makes mistakes. Have someone who speaks the language read the result.

## Moving from 1.x

`Operation` is gone. In place of

```csharp
Operation.CreateClientFromApiKey(apiKey);
Operation.OpenFile("az", folder);
Operation.Translate();
```

write

```csharp
await new PoTranslator(new GoogleTranslator(apiKey))
    .TranslateFileAsync(Path.Combine(folder, "az.po"), to: "az");
```

Also different in 2.0:

- The file itself is updated. 1.x wrote `az_new.po`; pass `output` for that.
- Existing translations are kept. 1.x replaced them; pass `overwrite: true` for that.
- Errors are thrown. 1.x wrote them to a log file, and the package no longer uses Serilog.
- .NET 8 or newer.

## License

[MIT](LICENSE)
