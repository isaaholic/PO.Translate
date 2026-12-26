using isaaholic.POTranslate.Cli;
using isaaholic.POTranslate.Core;

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    // Lets the translator save what is finished.
    e.Cancel = !stop.IsCancellationRequested;
    stop.Cancel();
};

return await App.RunAsync(args, key => new GoogleTranslator(key), ReadKey, Console.Out, Console.Error, stop.Token);

static string? ReadKey()
{
    if (Environment.GetEnvironmentVariable(App.KeyVariable) is { Length: > 0 } key)
    {
        return key;
    }
    if (Console.IsInputRedirected || Console.IsErrorRedirected)
    {
        return null;
    }

    Console.Error.Write("Google Cloud API key (not shown): ");
    var typed = "";
    while (Console.ReadKey(intercept: true) is var pressed && pressed.Key != ConsoleKey.Enter)
    {
        typed = pressed.Key == ConsoleKey.Backspace
            ? typed[..Math.Max(0, typed.Length - 1)]
            : typed + pressed.KeyChar;
    }
    Console.Error.WriteLine();
    return typed.Trim();
}
