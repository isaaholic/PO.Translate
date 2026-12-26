namespace isaaholic.POTranslate.Core;

internal static class Spacing
{
    /// <summary>Gives a translation the spaces and line breaks around the original text.</summary>
    public static string Copy(string source, string translation)
    {
        var core = source.Trim();
        var start = source.IndexOf(core, StringComparison.Ordinal);
        return source[..start] + translation.Trim() + source[(start + core.Length)..];
    }
}
