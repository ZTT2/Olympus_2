namespace Olympus_2.Models.Testing.Formulas;

/// <summary>
/// A problem found in a formula. <c>Start</c> and <c>Length</c> are 0-based offsets into the
/// normalized source (<see cref="FormulaLexer.Normalize"/>); a problem at the end of the input has
/// <c>Start</c> equal to the source length and <c>Length</c> 0. <c>Message</c> is a complete
/// sentence without a trailing period. <c>Replacement</c>, when set, is text that can replace the
/// span to fix the problem; <c>Suggestion</c> is a short hint shown with the message.
/// </summary>
public sealed record FormulaError(int Start, int Length, string Message, string? Suggestion = null,
                                  string? Replacement = null);
