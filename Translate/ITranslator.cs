namespace isaaholic.POTranslate.Core;

/// <summary>A translation service. Implement it to use another service than Google.</summary>
public interface ITranslator
{
    /// <summary>
    /// Translates each text and returns the translations in the same order.
    /// A call has at most 50 texts. Placeholders such as <c>%s</c> and <c>{0}</c>
    /// must come back unchanged: <see cref="PoTranslator"/> refuses the translation otherwise.
    /// </summary>
    Task<IReadOnlyList<string>> TranslateAsync(
        IReadOnlyList<string> texts,
        string from,
        string to,
        CancellationToken cancellationToken = default);
}
