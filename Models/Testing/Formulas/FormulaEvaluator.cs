using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>
/// Evaluates a parsed formula against an <see cref="IFormulaScope"/>. Every problem is returned as
/// <see cref="FormulaResult.Problem"/>; nothing escapes as an exception.
/// </summary>
public static class FormulaEvaluator
{
    private const string NotANumber = FormulaFunctions.NotANumber;

    /// <summary>Index-variable bindings of the enclosing sum / product operators (innermost first).</summary>
    private sealed record Env(string Name, int Value, Env? Parent)
    {
        public static bool TryLookup(Env? env, string name, out int value)
        {
            for (var e = env; e is not null; e = e.Parent)
            {
                if (e.Name == name)
                {
                    value = e.Value;
                    return true;
                }
            }
            value = 0;
            return false;
        }
    }

    /// <summary>Internal: a problem found while walking the tree; converted to a result at the public edge.</summary>
    private sealed class EvalProblem : Exception
    {
        public EvalProblem(string message) : base(message) { }
    }

    // ------------------------------------------------------------------ public API

    public static FormulaResult Evaluate(FormulaNode node, IFormulaScope scope)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(scope);
        try
        {
            var value = Eval(node, scope, null);
            if (value is NumberValue n && !double.IsFinite(n.Value))
                return Fail(NotANumber);
            return new FormulaResult(value, null);
        }
        catch (EvalProblem p)
        {
            return Fail(p.Message);
        }
        catch (InsufficientExecutionStackException)
        {
            return Fail("The formula is too complex to evaluate");
        }
    }

    public static FormulaResult Evaluate(string source, IFormulaScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        var parsed = FormulaParser.Parse(source);
        if (!parsed.Ok)
            return Fail(parsed.Errors.Count > 0 ? parsed.Errors[0].Message : "The formula could not be read");
        return Evaluate(parsed.Node!, scope);
    }

    /// <summary>The <c>{x.property}</c> semantics, with "input" standing in for the input id in messages.</summary>
    public static FormulaResult Property(InputValues v, string property) => Property(v, property, "input");

    /// <summary>The <c>{x.property}</c> semantics; <paramref name="inputId"/> is used in messages.</summary>
    public static FormulaResult Property(InputValues v, string property, string inputId)
    {
        ArgumentNullException.ThrowIfNull(v);
        ArgumentNullException.ThrowIfNull(property);
        try
        {
            var value = PropertyValue(v, property, inputId);
            return double.IsFinite(value) ? new FormulaResult(new NumberValue(value), null) : Fail(NotANumber);
        }
        catch (EvalProblem p)
        {
            return Fail(p.Message);
        }
    }

    private static FormulaResult Fail(string problem) => new(null, problem);

    // ------------------------------------------------------------------ properties

    private static double PropertyValue(InputValues v, string property, string id)
    {
        var r = v.Readings;
        switch (property)
        {
            case "count":
                return r.Count;
            case "target":
                return v.Target ?? throw new EvalProblem($"\"{id}\" has no target");
        }

        var isIndex = int.TryParse(property, NumberStyles.None, CultureInfo.InvariantCulture, out var index);
        if (!isIndex && !IsKnownProperty(property))
            throw new EvalProblem($"Unknown property \".{property}\" for \"{id}\"");

        if (r.Count == 0)
            throw new EvalProblem($"\"{id}\" has no readings yet");

        if (isIndex)
            return ReadingAt(r, index, id);

        switch (property)
        {
            case "average":
            case "mean":
                return Mean(r);
            case "sd":
                return Sd(r, id);
            case "cov":
            {
                var sd = Sd(r, id);
                var mean = Mean(r);
                if (mean == 0)
                    throw new EvalProblem($"\"{id}\" has a mean of 0, so cov is not a number");
                return sd / mean;
            }
            case "min":
                return r.Min();
            case "max":
                return r.Max();
            case "range":
                return r.Max() - r.Min();
            case "sum":
                return r.Sum();
            case "median":
            {
                var sorted = r.OrderBy(x => x).ToArray();
                var mid = sorted.Length / 2;
                return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
            }
            case "first":
                return r[0];
            case "last":
                return r[r.Count - 1];
            default: // worst
            {
                var worst = r[0];
                for (var k = 1; k < r.Count; k++)
                {
                    if (Math.Abs(r[k]) > Math.Abs(worst)) worst = r[k];
                }
                return worst;
            }
        }
    }

    private static bool IsKnownProperty(string p) =>
        p is "average" or "mean" or "sd" or "cov" or "min" or "max" or "range" or "sum" or "median"
            or "first" or "last" or "worst";

    private static double ReadingAt(IReadOnlyList<double> readings, int oneBased, string id)
    {
        if (oneBased < 1 || oneBased > readings.Count)
        {
            throw new EvalProblem(
                $"\"{id}\" has no reading number {oneBased.ToString(CultureInfo.InvariantCulture)} " +
                $"(it has {readings.Count.ToString(CultureInfo.InvariantCulture)})");
        }
        return readings[oneBased - 1];
    }

    private static double Mean(IReadOnlyList<double> r) => r.Sum() / r.Count;

    private static double Sd(IReadOnlyList<double> r, string id)
    {
        if (r.Count < 2)
            throw new EvalProblem($"\"{id}\" needs at least 2 readings for sd");
        var mean = Mean(r);
        var sumSq = 0.0;
        foreach (var x in r) sumSq += (x - mean) * (x - mean);
        return Math.Sqrt(sumSq / (r.Count - 1));
    }

    // ------------------------------------------------------------------ the walk

    private static FormulaValue Eval(FormulaNode node, IFormulaScope scope, Env? env)
    {
        RuntimeHelpers.EnsureSufficientExecutionStack();
        switch (node)
        {
            case NumberNode n:
                return Num(n.Value);
            case StringNode s:
                return new TextValue(s.Value);
            case ReferenceNode r:
                return EvalReference(r.Path, scope, env);
            case SymbolNode sym:
                return EvalSymbol(sym, scope, env);
            case UnaryNode u:
                return EvalUnary(u, scope, env);
            case BinaryNode b:
                return EvalBinaryChain(b, scope, env);
            case CallNode c:
                return EvaluateCall(c, scope, env);
            case ScriptNode sc:
                return EvalScript(sc, scope, env);
            case BigOperatorNode bo:
                return EvaluateBigOperator(bo, scope, env);
            case CasesNode cs:
                return EvalCases(cs, scope, env);
            default:
                throw new EvalProblem("This kind of formula is not supported");
        }
    }

    private const int MaxBigOperatorTerms = 100000;

    private static FormulaValue EvaluateCall(CallNode node, IFormulaScope scope, Env? env)
    {
        if (!FormulaFunctions.TryGet(node.Name, out _))
            throw new EvalProblem(FormulaFunctions.UnknownFunctionMessage(node.Name));

        var values = new List<FormulaValue>(node.Args.Count);
        var names = new List<string?>(node.Args.Count);
        foreach (var arg in node.Args)
        {
            values.Add(Eval(arg, scope, env));
            names.Add(arg is ReferenceNode { Path: { Kind: ReferenceKind.Input, Property: null } } r ? r.Path.Id : null);
        }

        var result = FormulaFunctions.InvokeNamed(node.Name, values, names);
        if (!result.Ok)
            throw new EvalProblem(result.Problem!);
        return result.Value!;
    }

    private static FormulaValue EvaluateBigOperator(BigOperatorNode node, IFormulaScope scope, Env? env)
    {
        var isSum = node.Name == "sum";
        ScanBigOperator(node, scope, out var inputCount, out var usesN);

        var limitsEnv = env;
        if (usesN)
        {
            if (inputCount is null)
                throw new EvalProblem($"\"n\" needs an input inside the {node.Name}");
            limitsEnv = new Env("n", inputCount.Value, env);
        }

        var first = ToLimit(Eval(node.From, scope, limitsEnv), "start", node.Name);
        var last = ToLimit(Eval(node.To, scope, limitsEnv), "end", node.Name);
        if (last < first)
            return new NumberValue(isSum ? 0 : 1);
        if ((long)last - first + 1 > MaxBigOperatorTerms)
        {
            throw new EvalProblem(
                $"The {node.Name} has too many terms (the limit is {MaxBigOperatorTerms.ToString(CultureInfo.InvariantCulture)})");
        }

        var acc = isSum ? 0.0 : 1.0;
        for (var i = first; i <= last; i++)
        {
            var term = ToNumber(Eval(node.Body, scope, new Env(node.IndexVariable, i, limitsEnv)));
            acc = isSum ? acc + term : acc * term;
            if (!double.IsFinite(acc))
                throw new EvalProblem(NotANumber);
        }
        return new NumberValue(acc);
    }

    private static int ToLimit(FormulaValue value, string which, string operatorName)
    {
        var v = ToNumber(value);
        if (!double.IsFinite(v) || Math.Abs(v) > 1e9 || Math.Abs(v - Math.Round(v)) > 1e-9)
            throw new EvalProblem($"The {which} of the {operatorName} must be a whole number");
        return (int)Math.Round(v);
    }

    /// <summary>
    /// Walks a big operator's body, then its limits, without recursion: finds the first input referenced
    /// (its reading count is what <c>n</c> means) and whether the bare symbol <c>n</c> is used.
    /// </summary>
    private static void ScanBigOperator(BigOperatorNode op, IFormulaScope scope, out int? inputCount, out bool usesN)
    {
        inputCount = null;
        usesN = false;
        var nIsFree = op.IndexVariable != "n";
        var stack = new Stack<FormulaNode>();
        stack.Push(op.To);
        stack.Push(op.From);
        stack.Push(op.Body);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            switch (node)
            {
                case SymbolNode { Name: "n" } when nIsFree:
                    usesN = true;
                    break;
                case ReferenceNode { Path.Kind: ReferenceKind.Input } r when inputCount is null:
                    if (scope.TryGetInput(r.Path.Id, out var input))
                        inputCount = input.Readings.Count;
                    break;
                case UnaryNode u:
                    stack.Push(u.Operand);
                    break;
                case BinaryNode b:
                    stack.Push(b.Right);
                    stack.Push(b.Left);
                    break;
                case CallNode c:
                    for (var k = c.Args.Count - 1; k >= 0; k--) stack.Push(c.Args[k]);
                    break;
                case ScriptNode sc:
                    if (sc.Sup is not null) stack.Push(sc.Sup);
                    if (sc.Sub is not null) stack.Push(sc.Sub);
                    stack.Push(sc.Base);
                    break;
                case BigOperatorNode bo:
                    stack.Push(bo.Body);
                    stack.Push(bo.To);
                    stack.Push(bo.From);
                    break;
                case CasesNode cs:
                    for (var k = cs.Branches.Count - 1; k >= 0; k--)
                    {
                        if (cs.Branches[k].Condition is { } cond) stack.Push(cond);
                        stack.Push(cs.Branches[k].Value);
                    }
                    break;
            }
            if (usesN && inputCount is not null)
                break;
        }
    }

    private static FormulaValue Num(double value)
    {
        if (!double.IsFinite(value)) throw new EvalProblem(NotANumber);
        return new NumberValue(value);
    }

    private static FormulaValue EvalSymbol(SymbolNode sym, IFormulaScope scope, Env? env)
    {
        if (Env.TryLookup(env, sym.Name, out var bound))
            return new NumberValue(bound);
        if (sym.Name is "pi" or "e" || scope.TryGetConstant(sym.Name, out _))
            throw new EvalProblem($"\"{sym.Name}\" has no value; use {{const.{sym.Name}}}");
        throw new EvalProblem($"\"{sym.Name}\" has no value");
    }

    private static FormulaValue EvalReference(ReferencePath path, IFormulaScope scope, Env? env)
    {
        switch (path.Kind)
        {
            case ReferenceKind.Test:
            {
                if (!scope.TryGetTestResult(path.Id, out var result))
                    throw new EvalProblem($"Unknown test \"{path.Id}\"");
                if (result is null)
                    throw new EvalProblem($"Waiting for \"{path.Id}\"");
                return Num(result.Value);
            }
            case ReferenceKind.Unit:
                if (!scope.TryGetUnitAttribute(path.Id, out var attribute))
                    throw new EvalProblem($"Unknown unit attribute \"{path.Id}\"");
                return attribute;
            case ReferenceKind.Const:
            {
                if (!scope.TryGetConstant(path.Id, out var value))
                    throw new EvalProblem($"Unknown constant \"{path.Id}\"");
                return Num(value);
            }
            default:
            {
                if (!scope.TryGetInput(path.Id, out var input))
                    throw new EvalProblem($"Unknown input \"{path.Id}\"");
                if (path.Property is null)
                {
                    if (input.Readings.Count == 0)
                        throw new EvalProblem($"\"{path.Id}\" has no readings yet");
                    return new ListValue(input.Readings);
                }
                if (Env.TryLookup(env, path.Property, out var index))
                {
                    if (input.Readings.Count == 0)
                        throw new EvalProblem($"\"{path.Id}\" has no readings yet");
                    return Num(ReadingAt(input.Readings, index, path.Id));
                }
                if (path.Property == "i")
                    throw new EvalProblem($"\"{{{path.Id}.i}}\" can only be used inside sum or product");
                return Num(PropertyValue(input, path.Property, path.Id));
            }
        }
    }

    private static FormulaValue EvalUnary(UnaryNode u, IFormulaScope scope, Env? env)
    {
        var operand = Eval(u.Operand, scope, env);
        if (u.Op == "not")
        {
            if (operand is BoolValue b) return new BoolValue(!b.Value);
            throw new EvalProblem("\"not\" needs true/false values");
        }
        return Num(-ToNumber(operand));
    }

    /// <summary>
    /// Evaluates a BinaryNode, walking a left-deep spine iteratively so a very long chain such as
    /// <c>1+1+…+1</c> does not overflow the stack.
    /// </summary>
    private static FormulaValue EvalBinaryChain(BinaryNode top, IFormulaScope scope, Env? env)
    {
        var chain = new Stack<BinaryNode>();
        var cur = top;
        while (true)
        {
            chain.Push(cur);
            if (cur.Left is BinaryNode left) cur = left;
            else break;
        }

        var acc = Eval(chain.Peek().Left, scope, env);
        while (chain.Count > 0)
        {
            var node = chain.Pop();
            var right = Eval(node.Right, scope, env);
            acc = Apply(node.Op, acc, right);
        }
        return acc;
    }

    private static FormulaValue Apply(string op, FormulaValue left, FormulaValue right)
    {
        switch (op)
        {
            case "and":
            case "or":
            {
                if (left is not BoolValue l || right is not BoolValue r)
                    throw new EvalProblem($"\"{op}\" needs true/false values");
                return new BoolValue(op == "and" ? l.Value && r.Value : l.Value || r.Value);
            }
            case "=":
            case "!=":
            {
                var eq = AreEqual(left, right);
                return new BoolValue(op == "=" ? eq : !eq);
            }
        }

        if (left is TextValue || right is TextValue)
            throw new EvalProblem("Text can only be compared with = and !=");

        var a = ToNumber(left);
        var b = ToNumber(right);
        switch (op)
        {
            case "+": return Num(a + b);
            case "-": return Num(a - b);
            case "*": return Num(a * b);
            case "/": return Num(a / b);
            case "^": return Num(Math.Pow(a, b));
            case "<": return new BoolValue(a < b);
            case "<=": return new BoolValue(a <= b);
            case ">": return new BoolValue(a > b);
            case ">=": return new BoolValue(a >= b);
            default: throw new EvalProblem($"The operator \"{op}\" is not supported");
        }
    }

    private static bool AreEqual(FormulaValue left, FormulaValue right)
    {
        if (left is TextValue lt && right is TextValue rt)
            return string.Equals(lt.Value, rt.Value, StringComparison.Ordinal);
        if (left is BoolValue lb && right is BoolValue rb)
            return lb.Value == rb.Value;
        if (left is TextValue || right is TextValue)
            throw new EvalProblem("Text can only be compared with other text");
        return ToNumber(left) == ToNumber(right);
    }

    private static double ToNumber(FormulaValue value)
    {
        switch (value)
        {
            case NumberValue n:
                return n.Value;
            case ListValue { Values.Count: 1 } l:
                return l.Values[0];
            case ListValue:
                throw new EvalProblem("A list of readings needs a property such as .average, or an index, to be used as a number");
            case BoolValue:
                throw new EvalProblem("A true/false value cannot be used as a number");
            default:
                throw new EvalProblem("Text cannot be used as a number");
        }
    }

    private static IReadOnlyList<double> ToList(FormulaValue value) => value switch
    {
        ListValue l => l.Values,
        NumberValue n => new[] { n.Value },
        BoolValue => throw new EvalProblem("A true/false value cannot be used as a list"),
        _ => throw new EvalProblem("Text cannot be used as a list")
    };

    private static FormulaValue EvalScript(ScriptNode node, IFormulaScope scope, Env? env)
    {
        var value = Eval(node.Base, scope, env);
        if (node.Sub is not null)
        {
            var list = ToList(value);
            var indexValue = ToNumber(Eval(node.Sub, scope, env));
            if (indexValue != Math.Floor(indexValue) || Math.Abs(indexValue) > int.MaxValue)
                throw new EvalProblem("A subscript must be a whole number");
            var index = (int)indexValue;
            if (index < 1 || index > list.Count)
            {
                throw new EvalProblem(
                    $"There is no element number {index.ToString(CultureInfo.InvariantCulture)} " +
                    $"(the list has {list.Count.ToString(CultureInfo.InvariantCulture)})");
            }
            value = Num(list[index - 1]);
        }
        if (node.Sup is not null)
        {
            var exponent = ToNumber(Eval(node.Sup, scope, env));
            value = Num(Math.Pow(ToNumber(value), exponent));
        }
        return value;
    }

    private static FormulaValue EvalCases(CasesNode node, IFormulaScope scope, Env? env)
    {
        foreach (var (value, condition) in node.Branches)
        {
            if (condition is null)
                return Eval(value, scope, env);
            if (Eval(condition, scope, env) is not BoolValue b)
                throw new EvalProblem("A case condition needs a true/false value");
            if (b.Value)
                return Eval(value, scope, env);
        }
        throw new EvalProblem("No case matched");
    }
}
