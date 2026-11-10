using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>How a piece of math text is drawn.</summary>
public enum MathStyle { Normal, Italic, Upright, Operator }

/// <summary>The colour role of a piece of math text (a theme resource, chosen by the renderer).</summary>
public enum MathHue { None, Input, Test, Unit, Const, Error }

/// <summary>A node of the layout tree the typesetter produces and the renderer draws.</summary>
public abstract record MathNode;

/// <summary>A run of text in one style and hue.</summary>
public sealed record MathText(string Text, MathStyle Style, MathHue Hue = MathHue.None) : MathNode;

/// <summary>Items laid out left to right on a shared baseline.</summary>
public sealed record MathRow(IReadOnlyList<MathNode> Items) : MathNode;

/// <summary>A stacked fraction.</summary>
public sealed record MathFraction(MathNode Numerator, MathNode Denominator) : MathNode;

/// <summary>A base with an optional subscript and superscript.</summary>
public sealed record MathScripts(MathNode Base, MathNode? Sub, MathNode? Sup) : MathNode;

/// <summary>A radical; a null <c>Index</c> is a square root.</summary>
public sealed record MathRadical(MathNode Radicand, MathNode? Index) : MathNode;

/// <summary>Content between a pair of brackets ("(", ")" | "|", "|" | "⌊", "⌋" …).</summary>
public sealed record MathBracket(string Open, string Close, MathNode Inner) : MathNode;

/// <summary>A bar over its content (the average).</summary>
public sealed record MathOverline(MathNode Inner) : MathNode;

/// <summary>A big operator ("∑", "∏") with limits and a body.</summary>
public sealed record MathBigOperator(string Symbol, MathNode? Below, MathNode? Above, MathNode Body) : MathNode;

/// <summary>A brace with one row per case; a null condition is drawn without one.</summary>
public sealed record MathCases(IReadOnlyList<(MathNode Value, MathNode? Condition)> Rows) : MathNode;
