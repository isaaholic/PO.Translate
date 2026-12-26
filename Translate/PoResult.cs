namespace isaaholic.POTranslate.Core;

/// <summary>What happened to the entries of a file.</summary>
/// <param name="Translated">Entries that got a translation.</param>
/// <param name="Skipped">Entries that already had one.</param>
/// <param name="Failed">Entries that stay as they were, with the reason.</param>
public sealed record PoResult(int Translated, int Skipped, IReadOnlyList<PoFailure> Failed);

/// <summary>An entry that was not translated.</summary>
/// <param name="Line">Line of its <c>msgid</c> in the file.</param>
/// <param name="Id">Its <c>msgid</c>.</param>
/// <param name="Reason">Why it was not translated.</param>
public sealed record PoFailure(int Line, string Id, string Reason);

/// <summary>How far the translation of a file is.</summary>
/// <param name="Done">Entries that are finished.</param>
/// <param name="Total">Entries that need a translation.</param>
public readonly record struct PoProgress(int Done, int Total);

/// <summary>The file cannot be read as a .po file, or does not fit the request.</summary>
public sealed class PoFormatException(string message) : Exception(message);
