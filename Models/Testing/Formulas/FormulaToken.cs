namespace Olympus_2.Models.Testing.Formulas;

/// <summary>Lexical category of a <see cref="FormulaToken"/>.</summary>
public enum TokenKind { Number, Word, Symbol, String, Reference, Comment, Whitespace, Error }

/// <summary>Which namespace a <c>{path}</c> reference points into, from its first segment.</summary>
public enum ReferenceKind { Input, Test, Unit, Const }

/// <summary>
/// One token of a formula. <c>Start</c> and <c>Length</c> are 0-based offsets into the normalized
/// source and cover the whole token (braces and quotes included); <c>Text</c> is the token's value
/// (inner path for a Reference, inner content for a String, the raw text otherwise).
/// </summary>
public sealed record FormulaToken(TokenKind Kind, int Start, int Length, string Text,
                                  ReferenceKind? Reference = null, string? Message = null);
