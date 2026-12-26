using Google;
using isaaholic.POTranslate.Core;

namespace isaaholic.POTranslate.Cli;

internal static class App
{
    public const string KeyVariable = "POTRANSLATE_GOOGLE_KEY";

    private const string Help = $"""
        Fills the empty translations of gettext .po files with Google Translate.

        Usage: potranslate <file.po>... [options]

          --to <language>      Language to translate to, such as az or pt-BR.
                               Default: the Language in the header of the file.
          --from <language>    Language of the msgid texts. Default: en.
          -o, --output <file>  Write to another file. Default: update the file itself.
          --overwrite          Also replace translations that exist, and an output file that exists.
          -h, --help           Show this text.
          --version            Show the version.

        The Google Cloud API key comes from {KeyVariable}. Without it, you are asked for the key.
        """;

    private sealed class Options
    {
        public List<string> Files { get; } = [];
        public string From { get; set; } = "en";
        public string? To { get; set; }
        public string? Output { get; set; }
        public bool Overwrite { get; set; }
    }

    /// <returns>0 when every entry has a translation, 1 when some do not, 2 for a wrong command.</returns>
    public static async Task<int> RunAsync(
        string[] args,
        Func<string, ITranslator> createTranslator,
        Func<string?> readKey,
        TextWriter output,
        TextWriter error,
        CancellationToken cancellationToken = default)
    {
        if (args.Length == 0 || args.Contains("-h") || args.Contains("--help"))
        {
            output.WriteLine(Help);
            return args.Length == 0 ? 2 : 0;
        }
        if (args is ["--version"])
        {
            output.WriteLine(typeof(App).Assembly.GetName().Version!.ToString(3));
            return 0;
        }

        Options options;
        try
        {
            options = Parse(args);
        }
        catch (FormatException e)
        {
            error.WriteLine($"{e.Message} See potranslate --help.");
            return 2;
        }

        if (options.Files.Find(file => !File.Exists(file)) is { } missing)
        {
            error.WriteLine($"{missing} does not exist.");
            return 2;
        }
        var key = readKey();
        if (string.IsNullOrWhiteSpace(key))
        {
            error.WriteLine($"No API key. Set {KeyVariable} to a Google Cloud API key.");
            return 2;
        }

        var translator = new PoTranslator(createTranslator(key));
        var isComplete = true;
        foreach (var file in options.Files)
        {
            try
            {
                var result = await translator.TranslateFileAsync(
                    file, options.From, options.To, options.Output, options.Overwrite,
                    cancellationToken: cancellationToken);
                output.WriteLine(
                    $"{options.Output ?? file}: {result.Translated} translated, {result.Skipped} already done, {result.Failed.Count} failed");
                foreach (var failure in result.Failed)
                {
                    error.WriteLine($"{file}:{failure.Line}: {failure.Reason}");
                }
                isComplete &= result.Failed.Count == 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                error.WriteLine($"{file}: stopped");
                return 1;
            }
            catch (GoogleApiException e)
            {
                // The same key fails for the other files too.
                error.WriteLine($"{file}: Google: {e.Error?.Message ?? e.HttpStatusCode.ToString()}");
                return 1;
            }
            catch (Exception e) when (e is PoFormatException or IOException or UnauthorizedAccessException or HttpRequestException)
            {
                error.WriteLine($"{file}: {e.Message}");
                isComplete = false;
            }
        }
        return isComplete ? 0 : 1;
    }

    private static Options Parse(string[] args)
    {
        var options = new Options();
        for (var i = 0; i < args.Length; i++)
        {
            string Value() => ++i < args.Length ? args[i] : throw new FormatException($"{args[i - 1]} needs a value.");
            switch (args[i])
            {
                case "--to": options.To = Value(); break;
                case "--from": options.From = Value(); break;
                case "-o" or "--output": options.Output = Value(); break;
                case "--overwrite": options.Overwrite = true; break;
                case ['-', ..]: throw new FormatException($"Unknown option {args[i]}.");
                default: options.Files.Add(args[i]); break;
            }
        }
        if (options.Files.Count == 0)
        {
            throw new FormatException("No file given.");
        }
        if (options.Output is not null && options.Files.Count > 1)
        {
            throw new FormatException("--output works with one file.");
        }
        return options;
    }
}
