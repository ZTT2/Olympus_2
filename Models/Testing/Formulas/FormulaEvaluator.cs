using System;
using System.Collections.Generic;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>A number or a true/false value.</summary>
public readonly struct FormulaValue
{
    private FormulaValue(double number, bool boolean, bool isBoolean)
    {
        Number = number;
        Boolean = boolean;
        IsBoolean = isBoolean;
    }

    public double Number { get; }
    public bool Boolean { get; }
    public bool IsBoolean { get; }

    public static FormulaValue Of(double number) => new(number, false, false);
    public static FormulaValue Of(bool value) => new(0, value, true);
}

/// <summary>The outcome of evaluating a formula: a value, or the error that stopped it.</summary>
public sealed class EvalResult
{
    public EvalResult(FormulaValue? value, FormulaError? error, int? worstIndex = null)
    {
        Value = value;
        Error = error;
        WorstIndex = worstIndex;
    }

    public FormulaValue? Value { get; }
    public FormulaError? Error { get; }

    /// <summary>When the formula is a <c>worst(…)</c> call: the index of the argument that won.</summary>
    public int? WorstIndex { get; }

    public bool Ok => Error is null && Value is not null;

    /// <summary>The numeric value, or null when there is none or the value is true/false.</summary>
    public double? Number => Value is { IsBoolean: false } v ? v.Number : null;
}

/// <summary>
/// Evaluates a syntax tree against a <see cref="FormulaScope"/> (spec §4.4, §4.5). Total: failures become
/// <see cref="EvalResult.Error"/> (E3xx), never an exception, and a result is never silently 0.
/// </summary>
public static class FormulaEvaluator
{
    /// <summary>Comparison tolerance, as for limits (spec §4.1, §4.4).</summary>
    public const double Tolerance = 1e-9;

    public static EvalResult Evaluate(string? formula, FormulaScope scope)
    {
        var parsed = FormulaParser.Parse(formula);
        return parsed.Root is null ? new EvalResult(null, parsed.Errors[0]) : Evaluate(parsed.Root, scope);
    }

    public static EvalResult Evaluate(Expr root, FormulaScope scope)
    {
        var run = new Run(scope, root);
        try
        {
            var value = run.Eval(root);
            return new EvalResult(value, null, run.RootWorst);
        }
        catch (EvalAbort abort)
        {
            return new EvalResult(null, abort.Error);
        }
    }

    private sealed class EvalAbort : Exception
    {
        public EvalAbort(FormulaError error) : base(error.Message) => Error = error;

        public FormulaError Error { get; }
    }

    private sealed class Run
    {
        private readonly FormulaScope _scope;
        private readonly Expr _root;

        public Run(FormulaScope scope, Expr root)
        {
            _scope = scope;
            _root = root;
        }

        public int? RootWorst { get; private set; }

        private static EvalAbort Fail(string code, string message, Expr at, string? suggestion = null) =>
            new(new FormulaError(code, message, at.Start, at.Length, suggestion));

        public FormulaValue Eval(Expr e)
        {
            switch (e)
            {
                case NumberExpr n:
                    return FormulaValue.Of(n.Value);
                case VariableExpr v:
                    return FormulaValue.Of(Variable(v));
                case UnaryExpr u:
                    return Unary(u);
                case BinaryExpr b:
                    return Binary(b);
                case CallExpr c:
                    return Call(c);
                default:
                    throw Fail("E300", "This part of the formula can't be evaluated", e);
            }
        }

        private double Variable(VariableExpr v)
        {
            switch (v.Kind)
            {
                case VariableKind.Input:
                {
                    if (!_scope.Inputs.TryGetValue(v.Name, out var slot))
                        throw Fail("E300", $"Unknown variable {{{v.Raw}}}", v);
                    switch (v.Property)
                    {
                        case null:
                        case "average":
                        case "mean":
                            return slot.Reading ?? throw Fail("E301", $"Reading \"{slot.Label}\" is empty", v);
                        case "target":
                            return slot.Target ?? throw Fail("E303", $"No target for \"{slot.Label}\"", v);
                        default:
                            throw Fail("E300", $"Unknown property .{v.Property}", v);
                    }
                }
                case VariableKind.Const:
                    return _scope.Constants.TryGetValue(v.Name, out var constant)
                        ? constant
                        : throw Fail("E300", $"Unknown constant {{{v.Raw}}}", v);
                case VariableKind.Result:
                    return _scope.Result ?? throw Fail("E300", "{result} is only available in limits", v);
                case VariableKind.Test:
                    return TestResult(v);
                default:
                    throw Fail("E300", $"Unknown variable {{{v.Raw}}}", v);
            }
        }

        private double TestResult(VariableExpr v)
        {
            if (v.Property != "result") throw Fail("E300", $"Only .result is supported for another test ({{{v.Raw}}})", v);
            if (!_scope.Tests.TryGetValue(v.Name, out var outcome))
                throw Fail("E306", $"Needs the result of \"{v.Name}\" first", v);
            switch (outcome.State)
            {
                case OutcomeState.Value when outcome.Stored is { } stored:
                    return stored;
                case OutcomeState.NotPerformed:
                    throw Fail("E307", $"Not performed: needs \"{outcome.Name}\", which was not performed", v);
                default:
                    throw Fail("E306", $"Needs the result of \"{outcome.Name}\" first", v);
            }
        }

        private double Number(Expr e)
        {
            var value = Eval(e);
            if (value.IsBoolean) throw Fail("E300", "Expected a number here, found a true/false value", e);
            return value.Number;
        }

        private bool Boolean(Expr e)
        {
            var value = Eval(e);
            if (!value.IsBoolean) throw Fail("E300", "Expected a true/false value here, found a number", e);
            return value.Boolean;
        }

        private static double Finite(double value, Expr at)
        {
            if (!double.IsFinite(value)) throw Fail("E305", "Result is not a finite number", at);
            return value;
        }

        private FormulaValue Unary(UnaryExpr u)
        {
            switch (u.Op)
            {
                case "-": return FormulaValue.Of(-Number(u.Operand));
                case "+": return FormulaValue.Of(Number(u.Operand));
                case "not": return FormulaValue.Of(!Boolean(u.Operand));
                default: throw Fail("E300", $"Unknown operator {u.Op}", u);
            }
        }

        private FormulaValue Binary(BinaryExpr b)
        {
            switch (b.Op)
            {
                case "and":
                {
                    var left = Boolean(b.Left);
                    var right = Boolean(b.Right);
                    return FormulaValue.Of(left && right);
                }
                case "or":
                {
                    var left = Boolean(b.Left);
                    var right = Boolean(b.Right);
                    return FormulaValue.Of(left || right);
                }
            }

            var l = Number(b.Left);
            var r = Number(b.Right);
            switch (b.Op)
            {
                case "+": return FormulaValue.Of(Finite(l + r, b));
                case "-": return FormulaValue.Of(Finite(l - r, b));
                case "*": return FormulaValue.Of(Finite(l * r, b));
                case "/": return FormulaValue.Of(Divide(l, r, b));
                case "^": return FormulaValue.Of(Power(l, r, b));
                case "<": return FormulaValue.Of(l < r);
                case ">": return FormulaValue.Of(l > r);
                case "<=": return FormulaValue.Of(l <= r + Tolerance);
                case ">=": return FormulaValue.Of(l >= r - Tolerance);
                case "=": return FormulaValue.Of(AlmostEqual(l, r));
                case "!=": return FormulaValue.Of(!AlmostEqual(l, r));
                default: throw Fail("E300", $"Unknown operator {b.Op}", b);
            }
        }

        private static bool AlmostEqual(double a, double b) =>
            Math.Abs(a - b) <= Tolerance * Math.Max(1, Math.Max(Math.Abs(a), Math.Abs(b)));

        private static double Divide(double a, double b, Expr at)
        {
            if (b == 0) throw Fail("E302", "Division by zero", at);
            return Finite(a / b, at);
        }

        private static double Power(double a, double b, Expr at)
        {
            if (a == 0 && b < 0) throw Fail("E302", "Division by zero", at);
            return Finite(Math.Pow(a, b), at);
        }

        private FormulaValue Call(CallExpr c)
        {
            var problem = FormulaFunctions.ArityProblem(c.Name, c.Args.Count);
            if (problem is not null && !(c.Name == "sd" && c.Args.Count == 1)) throw Fail("E300", problem, c);
            switch (c.Name)
            {
                case "frac": return FormulaValue.Of(Divide(Number(c.Args[0]), Number(c.Args[1]), c));
                case "sqrt": return FormulaValue.Of(Finite(Math.Sqrt(Number(c.Args[0])), c));
                case "root": return FormulaValue.Of(Root(Number(c.Args[0]), Number(c.Args[1]), c));
                case "abs": return FormulaValue.Of(Math.Abs(Number(c.Args[0])));
                case "exp": return FormulaValue.Of(Finite(Math.Exp(Number(c.Args[0])), c));
                case "ln": return FormulaValue.Of(Finite(Math.Log(Number(c.Args[0])), c));
                case "log": return FormulaValue.Of(Finite(Math.Log10(Number(c.Args[0])), c));
            }

            var values = new List<double>(c.Args.Count);
            foreach (var arg in c.Args) values.Add(Number(arg));
            switch (c.Name)
            {
                case "min": return FormulaValue.Of(Min(values));
                case "max": return FormulaValue.Of(Max(values));
                case "mean": return FormulaValue.Of(Finite(Mean(values), c));
                case "sd": return FormulaValue.Of(StandardDeviation(values, c));
                case "worst":
                {
                    var winner = 0;
                    for (var i = 1; i < values.Count; i++)
                        if (Math.Abs(values[i]) > Math.Abs(values[winner])) winner = i;
                    if (ReferenceEquals(c, _root)) RootWorst = winner;
                    return FormulaValue.Of(values[winner]);
                }
                default:
                    throw Fail("E300", $"\"{c.Name}\" is not supported in this version", c);
            }
        }

        private static double Min(List<double> values)
        {
            var best = values[0];
            foreach (var v in values) if (v < best) best = v;
            return best;
        }

        private static double Max(List<double> values)
        {
            var best = values[0];
            foreach (var v in values) if (v > best) best = v;
            return best;
        }

        private static double Mean(List<double> values)
        {
            var sum = 0.0;
            foreach (var v in values) sum += v;
            return sum / values.Count;
        }

        private static double StandardDeviation(List<double> values, Expr at)
        {
            if (values.Count < 2) throw Fail("E304", "sd needs at least 2 values", at);
            var mean = Mean(values);
            var sum = 0.0;
            foreach (var v in values) sum += (v - mean) * (v - mean);
            return Finite(Math.Sqrt(sum / (values.Count - 1)), at);
        }

        private static double Root(double n, double a, Expr at)
        {
            if (n == 0) throw Fail("E302", "Division by zero", at);
            if (a >= 0) return Finite(Math.Pow(a, 1 / n), at);
            var odd = n == Math.Floor(n) && Math.Abs(n % 2) == 1;
            return odd ? Finite(-Math.Pow(-a, 1 / n), at) : throw Fail("E305", "Result is not a finite number", at);
        }
    }
}
