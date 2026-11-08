using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>
/// A node of a parsed formula. <c>Start</c>/<c>Length</c> are 0-based offsets into the normalized
/// source; a parenthesized or bracketed group's node spans its brackets.
/// </summary>
public abstract record FormulaNode(int Start, int Length);

/// <summary>A number literal.</summary>
public sealed record NumberNode(double Value, int Start, int Length) : FormulaNode(Start, Length);

/// <summary>A string literal (inner content, without quotes); only meaningful as a label or comparand.</summary>
public sealed record StringNode(string Value, int Start, int Length) : FormulaNode(Start, Length);

/// <summary>A <c>{path}</c> variable.</summary>
public sealed record ReferenceNode(ReferencePath Path, int Start, int Length) : FormulaNode(Start, Length);

/// <summary>A bare word with no call: <c>pi</c>, <c>alpha</c>, <c>n</c>, <c>i</c>.</summary>
public sealed record SymbolNode(string Name, int Start, int Length) : FormulaNode(Start, Length);

/// <summary>Negation (<c>"-"</c>) or logical not (<c>"not"</c>).</summary>
public sealed record UnaryNode(string Op, FormulaNode Operand, int Start, int Length) : FormulaNode(Start, Length);

/// <summary>
/// A binary operation. <c>Op</c> is one of <c>+ - * / ^ &lt; &lt;= &gt; &gt;= = != and or</c>;
/// <c>Spelling</c> is the source text of the operator (<c>"times"</c>, <c>"dot"</c>, <c>"*"</c>,
/// <c>""</c> for juxtaposition, <c>"lt.eq"</c> …).
/// </summary>
public sealed record BinaryNode(string Op, string Spelling, FormulaNode Left, FormulaNode Right, int Start, int Length)
    : FormulaNode(Start, Length);

/// <summary>A function call <c>name(args…)</c>.</summary>
public sealed record CallNode(string Name, IReadOnlyList<FormulaNode> Args, int Start, int Length)
    : FormulaNode(Start, Length);

/// <summary>
/// Attachments: <c>x_1</c>, <c>linfit(…)_2</c>, and a <c>^</c> that follows a subscript
/// (<c>x_1^2</c>). A <c>^</c> on any other base is a <see cref="BinaryNode"/> power.
/// </summary>
public sealed record ScriptNode(FormulaNode Base, FormulaNode? Sub, FormulaNode? Sup, int Start, int Length)
    : FormulaNode(Start, Length);

/// <summary><c>sum_(i=1)^(n) body</c> or <c>product_(i=1)^(n) body</c>.</summary>
public sealed record BigOperatorNode(string Name, string IndexVariable, FormulaNode From, FormulaNode To,
                                     FormulaNode Body, int Start, int Length) : FormulaNode(Start, Length);

/// <summary><c>cases(a "if" c, b "otherwise")</c>; a null Condition is the <c>"otherwise"</c> branch.</summary>
public sealed record CasesNode(IReadOnlyList<(FormulaNode Value, FormulaNode? Condition)> Branches, int Start, int Length)
    : FormulaNode(Start, Length);

/// <summary>The result of <see cref="FormulaParser.Parse"/>: a tree, or the first error found.</summary>
public sealed record ParseResult(FormulaNode? Node, IReadOnlyList<FormulaError> Errors)
{
    public bool Ok => Node is not null && Errors.Count == 0;
}
