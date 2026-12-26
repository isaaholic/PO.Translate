using isaaholic.POTranslate.Cli;

namespace isaaholic.POTranslate.Tests;

public class AppTests : FileTest
{
    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    private Task<int> Run(params string[] args) => Run("key", args);

    private Task<int> Run(string? key, string[] args) => App.RunAsync(
        args, _ => new FakeTranslator(text => text == "bad %s" ? "bad" : text.ToUpperInvariant()), () => key, _output, _error);

    [Fact]
    public async Task Translates_several_files()
    {
        var one = Write(Header + "msgid \"a\"\nmsgstr \"\"\n", "1.po");
        var two = Write(Header + "msgid \"b\"\nmsgstr \"B\"\n", "2.po");
        Assert.Equal(0, await Run(one, two));
        Assert.Contains("1.po: 1 translated, 0 already done, 0 failed", _output.ToString());
        Assert.Contains("2.po: 0 translated, 1 already done, 0 failed", _output.ToString());
    }

    [Fact]
    public async Task Reports_failed_entries_with_their_line()
    {
        var path = Write(Header + "msgid \"bad %s\"\nmsgstr \"\"\n");
        Assert.Equal(1, await Run(path));
        Assert.Contains($"{path}:7: the translation lost %s", _error.ToString());
    }

    [Fact]
    public async Task A_bad_file_does_not_stop_the_next_one()
    {
        var bad = Write("hello\n", "1.po");
        var good = Write(Header + "msgid \"a\"\nmsgstr \"\"\n", "2.po");
        Assert.Equal(1, await Run(bad, good));
        Assert.Contains("2.po: 1 translated", _output.ToString());
    }

    [Theory]
    [InlineData("--wat")]
    [InlineData("--to")]
    [InlineData("--overwrite")]
    [InlineData("missing.po")]
    public async Task Wrong_commands_are_explained(string argument)
    {
        Assert.Equal(2, await Run(argument));
        Assert.NotEmpty(_error.ToString());
    }

    [Fact]
    public async Task The_key_is_required()
    {
        Assert.Equal(2, await Run(null, [Write(Header)]));
        Assert.Contains(App.KeyVariable, _error.ToString());
    }

    [Fact]
    public async Task Shows_the_version()
    {
        Assert.Equal(0, await Run("--version"));
        Assert.Matches(@"^\d+\.\d+\.\d+\s*$", _output.ToString());
    }
}
