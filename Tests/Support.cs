using System.Diagnostics;

namespace isaaholic.POTranslate.Tests;

/// <summary>Translates with a function and remembers what it was asked.</summary>
internal sealed class FakeTranslator(Func<string, string> translate) : ITranslator
{
    public List<string[]> Calls { get; } = [];
    public string? From { get; private set; }
    public string? To { get; private set; }

    public Task<IReadOnlyList<string>> TranslateAsync(
        IReadOnlyList<string> texts, string from, string to, CancellationToken cancellationToken = default)
    {
        Calls.Add([.. texts]);
        (From, To) = (from, to);
        return Task.FromResult<IReadOnlyList<string>>([.. texts.Select(translate)]);
    }
}

/// <summary>Runs only where the gettext tools are installed.</summary>
internal sealed class MsgfmtFactAttribute : FactAttribute
{
    public MsgfmtFactAttribute()
    {
        if (!(Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .Any(folder => File.Exists(Path.Combine(folder, "msgfmt"))))
        {
            Skip = "msgfmt is not installed";
        }
    }
}

public abstract class FileTest : IDisposable
{
    protected const string Header =
        "msgid \"\"\nmsgstr \"\"\n\"Language: az\\n\"\n\"Content-Type: text/plain; charset=UTF-8\\n\"\n"
        + "\"Plural-Forms: nplurals=2; plural=(n != 1);\\n\"\n\n";

    private readonly string _folder = Directory.CreateTempSubdirectory("potranslate").FullName;

    protected string At(string name) => Path.Combine(_folder, name);

    protected string Write(string text, string name = "a.po")
    {
        File.WriteAllText(At(name), text);
        return At(name);
    }

    protected static async Task<string> Msgfmt(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(
            "msgfmt", ["--check", "--verbose", "-o", "/dev/null", path]) { RedirectStandardError = true })!;
        var text = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        Assert.True(process.ExitCode == 0, text);
        return text;
    }

    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
        GC.SuppressFinalize(this);
    }
}
