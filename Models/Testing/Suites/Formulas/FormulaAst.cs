using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>A node of the syntax tree of a formula. <see cref="Start"/> and <see cref="Length"/> index the formula text.</summary>
public abstract class Expr
{
    protected Expr(int start, int length)
    {
        Start = start;
        Length = length;
    }

    public int Start { get; }
    public int Length { get; }
}

public sealed class NumberExpr : Expr
{
    public NumberExpr(double value, int start, int length) : base(start, length) => Value = value;

    public double Value { get; }
}

/// <summary>A <c>"text"</c> literal: a <c>cases</c> label or the text a text unit attribute is compared with.</summary>
public sealed class StringExpr : Expr
{
    public StringExpr(string value, int start, int length) : base(start, length) => Value = value;

    /// <summary>The text between the quotes.</summary>
    public string Value { get; }
}

/// <summary>What a <c>{…}</c> variable refers to (spec §4.3).</summary>
public enum VariableKind
{
    /// <summary><c>{kv80}</c>, <c>{kv80.average}</c>, <c>{kv80.mean}</c>, <c>{kv80.target}</c>.</summary>
    Input,

    /// <summary><c>{const.name}</c>.</summary>
    Const,

    /// <summary><c>{result}</c>.</summary>
    Result,

    /// <summary><c>{test.id.result}</c> (a cross-test result, spec §4.8).</summary>
    Test,

    /// <summary>A shape the grammar accepts but nothing defines (the validator reports it as F201).</summary>
    Unknown,

    /// <summary><c>{unit.key}</c>: a unit attribute (Stage B spec §5). <see cref="VariableExpr.Name"/> is the key.</summary>
    Unit,

    /// <summary><c>{session.overall}</c>: a value of the test session, read only in a report block's <c>when</c> (Stage D spec §3.3). <see cref="VariableExpr.Name"/> is the name after <c>session.</c>.</summary>
    Session,

    /// <summary>An input page item, addressed through data.</summary>
    Data,

    /// <summary>A row statistic inside a calculated column.</summary>
    Row,

    /// <summary>
    /// <c>{fleet.id.mean}</c>: a statistic (mean, min, max, count) of the latest result of test <c>id</c> on the other units
    /// of the same make and model. <see cref="VariableExpr.Name"/> is the test id, <see cref="VariableExpr.Property"/> the statistic.
    /// </summary>
    Fleet,

    /// <summary>
    /// <c>{probe.key}</c>, <c>{detector.key}</c>, <c>{collimator.key}</c>: a field of the component under test in a for-each
    /// test (<see cref="ForEachKinds"/>). <see cref="VariableExpr.Name"/> is the key, <see cref="VariableExpr.Property"/> the prefix.
    /// </summary>
    Component,

    /// <summary><c>{hybrid.key}</c>: a CT or MR field of the reference model the unit's <c>hybridModel</c> names. <see cref="VariableExpr.Name"/> is the key.</summary>
    Hybrid
}

public sealed class VariableExpr : Expr
{
    public VariableExpr(VariableKind kind, string name, string? property, string raw, int start, int length) : base(start, length)
    {
        Kind = kind;
        Name = name;
        Property = property;
        Raw = raw;
    }

    public VariableKind Kind { get; }

    /// <summary>The input id, constant id or test id; "result" for <c>{result}</c>.</summary>
    public string Name { get; }

    /// <summary>The part after the name (<c>average</c>, <c>target</c>, <c>result</c>…), or null.</summary>
    public string? Property { get; }

    /// <summary>The text between the braces.</summary>
    public string Raw { get; }
}

/// <summary>Unary <c>-</c>, <c>+</c> or <c>not</c>.</summary>
public sealed class UnaryExpr : Expr
{
    public UnaryExpr(string op, Expr operand, int start, int length) : base(start, length)
    {
        Op = op;
        Operand = operand;
    }

    public string Op { get; }
    public Expr Operand { get; }
}

/// <summary>How a multiplication was written. Only the typesetter uses it; the evaluator ignores it.</summary>
public enum MultiplySpelling
{
    /// <summary><c>a * b</c>, typeset with no sign.</summary>
    Star,

    /// <summary><c>a times b</c>, typeset ×.</summary>
    Times,

    /// <summary><c>a dot b</c>, typeset ·.</summary>
    Dot,

    /// <summary><c>2 {x}</c>, typeset side by side.</summary>
    Juxtaposition
}

/// <summary>
/// Binary operator: <c>+ - * / ^ and or &lt; &gt; &lt;= &gt;= = !=</c> (word forms are normalised;
/// juxtaposition is <c>*</c>).
/// </summary>
public sealed class BinaryExpr : Expr
{
    public BinaryExpr(string op, Expr left, Expr right, int start, int length, MultiplySpelling spelling = MultiplySpelling.Star) : base(start, length)
    {
        Op = op;
        Left = left;
        Right = right;
        Spelling = spelling;
    }

    public string Op { get; }
    public Expr Left { get; }
    public Expr Right { get; }

    /// <summary>How a <c>*</c> was written; meaningless for any other operator.</summary>
    public MultiplySpelling Spelling { get; }
}

public sealed class CallExpr : Expr
{
    public CallExpr(string name, IReadOnlyList<Expr> args, int start, int length) : base(start, length)
    {
        Name = name;
        Args = args;
    }

    public string Name { get; }
    public IReadOnlyList<Expr> Args { get; }
}

/// <summary>The bracket of a <see cref="GroupExpr"/>.</summary>
public enum BracketKind
{
    /// <summary><c>( … )</c>.</summary>
    Round,

    /// <summary><c>[ … ]</c>.</summary>
    Square
}

/// <summary>
/// A bracketed part of a formula. It has the value of <see cref="Inner"/>; only the typesetter uses the bracket.
/// <see cref="Expr.Start"/> and <see cref="Expr.Length"/> span the brackets.
/// </summary>
public sealed class GroupExpr : Expr
{
    public GroupExpr(Expr inner, BracketKind bracket, int start, int length) : base(start, length)
    {
        Inner = inner;
        Bracket = bracket;
    }

    public Expr Inner { get; }
    public BracketKind Bracket { get; }
}

/// <summary>Which big operator a <see cref="BigOperatorExpr"/> is.</summary>
public enum BigOperatorKind
{
    /// <summary><c>sum_(i=1)^(n) body</c>.</summary>
    Sum,

    /// <summary><c>product_(i=1)^(n) body</c>.</summary>
    Product
}

/// <summary><c>sum_(i=1)^(n) body</c> or <c>product_(i=1)^(n) body</c>.</summary>
public sealed class BigOperatorExpr : Expr
{
    public BigOperatorExpr(BigOperatorKind kind, string indexName, Expr lower, Expr upper, Expr body, int start, int length) : base(start, length)
    {
        Kind = kind;
        IndexName = indexName;
        Lower = lower;
        Upper = upper;
        Body = body;
    }

    public BigOperatorKind Kind { get; }

    /// <summary>The name of the bound index: <c>i</c> in <c>sum_(i=1)</c>.</summary>
    public string IndexName { get; }

    public Expr Lower { get; }
    public Expr Upper { get; }
    public Expr Body { get; }
}

/// <summary>
/// The bare name of the index of an enclosing big operator, such as <c>i</c> in <c>sum_(i=1)^(n) i^2</c>. The form
/// <c>{x.i}</c> stays a <see cref="VariableExpr"/> whose <see cref="VariableExpr.Property"/> is the index name.
/// </summary>
public sealed class BoundIndexExpr : Expr
{
    public BoundIndexExpr(string name, int start, int length) : base(start, length) => Name = name;

    public string Name { get; }
}

/// <summary>
/// The bare <c>n</c> inside a big operator, when <c>n</c> is not the index name: the reading count of the test's first
/// multi-reading input.
/// </summary>
public sealed class ReadingCountExpr : Expr
{
    public ReadingCountExpr(int start, int length) : base(start, length)
    {
    }
}

/// <summary>One branch of a <see cref="CasesExpr"/>: <c>value "if" condition</c>, or <c>value "otherwise"</c>.</summary>
public sealed class CaseBranch
{
    public CaseBranch(Expr value, Expr? condition)
    {
        Value = value;
        Condition = condition;
    }

    public Expr Value { get; }

    /// <summary>The true/false formula after <c>"if"</c>; null for the <c>"otherwise"</c> branch.</summary>
    public Expr? Condition { get; }

    /// <summary>True for the <c>"otherwise"</c> branch.</summary>
    public bool IsOtherwise => Condition is null;
}

/// <summary><c>cases(a "if" c, b "otherwise")</c>: the value of the first branch that applies, or E313 when none does.</summary>
public sealed class CasesExpr : Expr
{
    public CasesExpr(IReadOnlyList<CaseBranch> branches, int start, int length) : base(start, length) => Branches = branches;

    public IReadOnlyList<CaseBranch> Branches { get; }
}

/// <summary>A value with a subscript: <c>linfit(…)_1</c>, or <c>mu_0</c> in a symbol.</summary>
public sealed class SubscriptExpr : Expr
{
    public SubscriptExpr(Expr baseExpr, Expr subscript, int start, int length) : base(start, length)
    {
        Base = baseExpr;
        Subscript = subscript;
    }

    /// <summary>What carries the subscript.</summary>
    public Expr Base { get; }

    /// <summary>What is written after the <c>_</c>.</summary>
    public Expr Subscript { get; }
}

/// <summary>A Greek letter such as <c>pi</c> or <c>mu</c>: for typesetting only. Using one as a value is F103.</summary>
public sealed class SymbolExpr : Expr
{
    public SymbolExpr(string name, int start, int length) : base(start, length) => Name = name;

    /// <summary>The letter's name as written.</summary>
    public string Name { get; }
}
