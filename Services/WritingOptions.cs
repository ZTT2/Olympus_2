namespace Olympus_2.Services;

/// <summary>Settings › Writing aids (Q25 spell check, Q60 term hints, Q61 text shortcuts), kept for this computer in <c>display-settings.json</c>.</summary>
public sealed class WritingOptions
{
    /// <summary>Underline misspelt words in notes and findings (Q25).</summary>
    public bool SpellCheck { get; set; } = true;

    /// <summary>Underline the first physics term of a read-only text and show its meaning on hover (Q60).</summary>
    public bool TermHints { get; set; } = true;

    /// <summary>Expand ";nsf" and the other text shortcuts where prose is typed (Q61).</summary>
    public bool TextShortcuts { get; set; } = true;

    public WritingOptions Copy() => (WritingOptions)MemberwiseClone();
}
