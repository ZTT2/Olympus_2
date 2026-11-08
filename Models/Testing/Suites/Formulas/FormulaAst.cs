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
    Unknown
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

/// <summary>
/// Binary operator: <c>+ - * / ^ and or &lt; &gt; &lt;= &gt;= = !=</c> (word forms are normalised;
/// juxtaposition is <c>*</c>).
/// </summary>
public sealed class BinaryExpr : Expr
{
    public BinaryExpr(string op, Expr left, Expr right, int start, int length) : base(start, length)
    {
        Op = op;
        Left = left;
        Right = right;
    }

    public string Op { get; }
    public Expr Left { get; }
    public Expr Right { get; }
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
