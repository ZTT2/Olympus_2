using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Olympus_2.Models.Testing.Suites.Formulas;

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

    /// <summary>The numeric value, or null when there is none or the value is not a single number.</summary>
    public double? Number => Value is { IsNumber: true } v ? v.Number : null;
}

/// <summary>
/// Evaluates a syntax tree against a <see cref="FormulaScope"/> (spec §4.4, §4.5; Stage B spec §2.2, §2.3). Total: failures
/// become <see cref="EvalResult.Error"/> (E3xx), never an exception, a result is never silently 0, and big operators are
/// capped so an evaluation always ends.
/// </summary>
public static class FormulaEvaluator
{
    /// <summary>Comparison tolerance, as for limits (spec §4.1, §4.4); the comparisons themselves are <see cref="FormulaComparison"/>.</summary>
    public const double Tolerance = 1e-9;

    /// <summary>The most terms all the big operators of one evaluation may run, together.</summary>
    private const int MaxBigOperatorTerms = 100_000;

    /// <summary>The largest magnitude of a big operator's start or end.</summary>
    private const int MaxBigOperatorLimit = 1_000_000_000;

    public static EvalResult Evaluate(string? formula, FormulaScope scope)
    {
        var parsed = FormulaParser.Parse(formula,false,scope.Row is not null);
        return parsed.Root is null ? new EvalResult(null, parsed.Errors[0]) : Evaluate(parsed.Root, scope);
    }

    /// <summary>Evaluates a report block's <c>when</c>: <c>{session.x}</c> reads <see cref="FormulaScope.Session"/>. Never throws, never reads a database.</summary>
    public static EvalResult EvaluateBlockWhen(string? formula, FormulaScope scope)
    {
        var parsed = FormulaParser.Parse(formula, sessionVariables: true);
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
        catch (InsufficientExecutionStackException)
        {
            return new EvalResult(null, new FormulaError("E300", "The formula is too complex to evaluate", root.Start, root.Length));
        }
    }

    private sealed class EvalAbort : Exception
    {
        public EvalAbort(FormulaError error) : base(error.Message) => Error = error;

        public FormulaError Error { get; }
    }

    /// <summary>The value of the index of an enclosing big operator; the innermost comes first.</summary>
    private sealed record Binding(string Name, int Value, Binding? Outer);

    private sealed class Run
    {
        private readonly FormulaScope _scope;
        private readonly CallExpr? _rootCall;
        private Binding? _bindings;
        private long _terms;

        public Run(FormulaScope scope, Expr root)
        {
            _scope = scope;
            _rootCall = Unwrapped(root) as CallExpr;
        }

        public int? RootWorst { get; private set; }

        private static EvalAbort Fail(string code, string message, Expr at, string? suggestion = null) =>
            new(new FormulaError(code, message, at.Start, at.Length, suggestion));

        private static Expr Unwrapped(Expr e)
        {
            while (e is GroupExpr g) e = g.Inner;
            return e;
        }

        public FormulaValue Eval(Expr e)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (e)
            {
                case NumberExpr n:
                    return FormulaValue.Of(n.Value);
                case StringExpr s:
                    return FormulaValue.Of(s.Value);
                case GroupExpr g:
                    return Eval(g.Inner);
                case VariableExpr v:
                    return Variable(v);
                case UnaryExpr u:
                    return Unary(u);
                case BinaryExpr b:
                    return Binary(b);
                case CallExpr c:
                    return Call(c);
                case BigOperatorExpr big:
                    return BigOperator(big);
                case BoundIndexExpr index:
                    return BoundIndexValue(index);
                case ReadingCountExpr count:
                    return ReadingCount(count);
                case CasesExpr cases:
                    return Cases(cases);
                case SubscriptExpr subscript:
                    return Subscript(subscript);
                case SymbolExpr symbol:
                    throw SymbolHasNoValue(symbol);
                default:
                    throw Fail("E300", "This part of the formula can't be evaluated", e);
            }
        }

        // ------------------------------------------------------------------ variables

        private static EvalAbort SymbolHasNoValue(SymbolExpr symbol) =>
            Fail("E300", $"\"{symbol.Name}\" has no value here — use {{const.{symbol.Name}}}", symbol, symbol.Name is "pi" ? $"{{const.{symbol.Name}}}" : null);

        private FormulaValue Variable(VariableExpr v)
        {
            switch (v.Kind)
            {
                case VariableKind.Input:
                    if (_scope.Row is { } row && row.Table.Definition.Columns.Any(c => c.Id == v.Name) && v.Property is null) return PageCellValue(row.Table.Cell(v.Name,row.Row),row.Table,row.Row,v);
                    return Input(v);
                case VariableKind.Data: return PageVariable(v);
                case VariableKind.Row: return RowVariable(v);
                case VariableKind.Const:
                    return FormulaValue.Of(Constant(v));
                case VariableKind.Result:
                    return FormulaValue.Of(_scope.Result ?? throw Fail("E300", "{result} is only available in limits", v));
                case VariableKind.Test when v.Property == "performed" && _scope.TestPerformed is { } performed:
                    return FormulaValue.Of(performed.TryGetValue(v.Name, out var done) && done);
                case VariableKind.Test:
                    return FormulaValue.Of(TestResult(v));
                case VariableKind.Unit:
                    return UnitAttribute(v);
                case VariableKind.Component when v.Property is { } prefix && _scope.Inputs.ContainsKey(prefix):
                case VariableKind.Hybrid when _scope.Inputs.ContainsKey(ForEachKinds.HybridPrefix):
                    // An input named like a prefix ({probe.average}) keeps its meaning.
                    return Input(new VariableExpr(VariableKind.Input, v.Property ?? ForEachKinds.HybridPrefix, v.Name, v.Raw, v.Start, v.Length));
                case VariableKind.Component:
                    if (!_scope.HasComponent) throw Fail("E300", $"{{{v.Raw}}} is only available in a for-each test", v);
                    return Attribute(_scope.Component, v, "This component");
                case VariableKind.Hybrid:
                    return Attribute(_scope.Hybrid, v, "The hybrid reference model");
                case VariableKind.Fleet:
                    return _scope.Unit.TryGetValue(FleetAverages.Key(v.Name, v.Property ?? string.Empty), out var fleet) && fleet.Value is { } fleetValue
                        ? fleetValue
                        : throw Fail("E306", $"No other unit of this make and model has a result for \"{v.Name}\" yet", v);
                case VariableKind.Session:
                    return _scope.Session.TryGetValue(v.Name, out var sessionValue)
                        ? sessionValue
                        : throw Fail("E300", $"No value for {{{v.Raw}}}", v);
                default:
                    throw Fail("E300", $"Unknown variable {{{v.Raw}}}", v);
            }
        }

        private FormulaValue Input(VariableExpr v)
        {
            if (!_scope.Inputs.TryGetValue(v.Name, out var slot))
                throw Fail("E300", $"Unknown variable {{{v.Raw}}}", v);

            var property = v.Property;
            if (property is null)
                return slot.IsMultiReading ? FormulaValue.Of(AllReadings(slot, v)) : FormulaValue.Of(slot.Reading ?? throw EmptyReading(slot, 1, v));
            if (BoundIndex(property) is { } index) return FormulaValue.Of(ReadingAt(slot, index, v));
            if (property.Length > 0 && char.IsAsciiDigit(property[0]))
            {
                var number = int.TryParse(property, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : int.MaxValue;
                return FormulaValue.Of(ReadingAt(slot, number, v));
            }

            switch (property)
            {
                case "average":
                case "mean":
                    return FormulaValue.Of(slot.IsMultiReading ? Result(FormulaMath.Mean(AllReadings(slot, v)), v) : slot.Reading ?? throw EmptyReading(slot, 1, v));
                case "target":
                    return FormulaValue.Of(slot.Target ?? throw Fail("E303", $"No target for \"{slot.Label}\"", v));
                case "count":
                    return FormulaValue.Of((double)slot.Readings.Count);
                case "sd":
                    return FormulaValue.Of(Result(FormulaMath.Sd(AllReadings(slot, v)), v));
                case "cov":
                    return FormulaValue.Of(Result(FormulaMath.Cov(AllReadings(slot, v)), v, divides: true));
                case "min":
                    return FormulaValue.Of(Min(AllReadings(slot, v)));
                case "max":
                    return FormulaValue.Of(Max(AllReadings(slot, v)));
                case "range":
                {
                    var readings = AllReadings(slot, v);
                    return FormulaValue.Of(Finite(Max(readings) - Min(readings), v));
                }
                case "sum":
                    return FormulaValue.Of(Finite(AllReadings(slot, v).Sum(), v));
                case "median":
                    return FormulaValue.Of(Result(FormulaMath.Median(AllReadings(slot, v)), v));
                case "worst":
                    return FormulaValue.Of(Result(FormulaMath.Worst(AllReadings(slot, v)), v));
                case "first":
                case "last":
                    if (slot.Readings.Count == 0) throw EmptyReading(slot, 1, v);
                    return FormulaValue.Of(ReadingAt(slot, property == "first" ? 1 : slot.Readings.Count, v));
                case "i":
                    throw Fail("E300", $"{{{v.Raw}}} is only allowed inside sum or product", v);
                default:
                    throw Fail("E300", $"Unknown property .{property}", v);
            }
        }

        private FormulaValue PageVariable(VariableExpr v, bool rowOnly = false)
        {
            var reference = DataReference.From(v,rowOnly);
            if (!_scope.Pages.TryGetValue(reference.Page,out var page)) throw Fail("E300",$"Unknown variable {{{v.Raw}}}",v);
            if (reference.Table is null)
            {
                if (!page.Cells.TryGetValue(reference.Item,out var cell)) throw Fail("E300",$"Unknown variable {{{v.Raw}}}",v);
                if (rowOnly && cell.Kind == PageColumn.Calculated) return FormulaValue.Of(1.0);
                return PageCellValue(cell,null,null,v);
            }
            if (!page.Tables.TryGetValue(reference.Table,out var table)) throw Fail("E300",$"Unknown variable {{{v.Raw}}}",v);
            var label = table.Definition.Label ?? table.Definition.Id;
            var isColumn = table.Definition.Columns.FirstOrDefault(c => c.Id == reference.Item);
            if (isColumn is null && !reference.IsRow && !reference.IsRows) throw Fail("E300",$"Unknown variable {{{v.Raw}}}",v);
            int Position(string text)
            {
                if (BoundIndex(text) is { } bound) return bound;
                return int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out var n) ? n : -1;
            }
            if (isColumn?.Kind == PageColumn.Choice && reference.Property is { } pick)
                return PageCellValue(table.Cell(isColumn.Id,Position(pick)),table,Position(pick),v);
            if (table.UsedRows.Count == 0) throw new EvalAbort(FormulaError.NoUsedRows(label,v.Start,v.Length));
            if (reference.IsRows) return FormulaValue.Of((double)table.UsedRows.Max);
            if (reference.IsRow)
            {
                var row = Position(reference.Item[1..]);
                if (!table.UsedRows.Contains(row)) throw new EvalAbort(FormulaError.UnusedRow(label,row,v.Start,v.Length));
                if (reference.Property == "count") return FormulaValue.Of((double)table.StatColumns.Count(c => table.Has(c,row)));
                if (rowOnly && reference.Property is not null) return FormulaValue.Of(1.0);
                var present = table.StatColumns.Where(c => table.Has(c,row)).ToList();
                var values = rowOnly ? new double[present.Count] : present.Select(c => AsNumber(PageCellValue(table.Cell(c,row),table,row,v),v)).ToArray();
                return reference.Property is null ? FormulaValue.Of(values) : PageStatistic(reference.Property,values,v);
            }
            if (reference.Property is { } index)
            {
                var row = Position(index);
                if (!table.UsedRows.Contains(row)) throw new EvalAbort(FormulaError.UnusedRow(label,row,v.Start,v.Length));
                if (rowOnly) return FormulaValue.Of(1.0);
                return PageCellValue(table.Cell(reference.Item,row),table,row,v);
            }
            var rows = table.UsedRows.Where(row => table.Has(reference.Item,row)).ToList();
            return FormulaValue.Of(rowOnly ? new double[rows.Count] : rows.Select(row => AsNumber(PageCellValue(table.Cell(reference.Item,row),table,row,v),v)).ToArray());
        }
        private FormulaValue RowVariable(VariableExpr v)
        {
            if (_scope.Row is not { } row) throw Fail("E300","Row variables need a calculated column",v);
            if (v.Property == "n") return FormulaValue.Of((double)row.Row);
            if (v.Property == "count") return FormulaValue.Of((double)row.Table.StatColumns.Count(c => row.Table.Has(c,row.Row)));
            return PageStatistic(v.Property ?? "",row.Table.StatColumns.Where(c => row.Table.Has(c,row.Row)).Select(c => AsNumber(PageCellValue(row.Table.Cell(c,row.Row),row.Table,row.Row,v),v)).ToArray(),v);
        }
        private FormulaValue PageCellValue(CellSlot cell, TableSlots? table, int? row, VariableExpr v)
        {
            if (cell.Kind == PageColumn.Text) throw Fail("E300","A text column cannot be read by a formula",v);
            if (cell.Error is { } error) throw new EvalAbort(cell.Kind == PageColumn.Calculated ? FormulaError.FailedPageCell(cell.Label,row,error,v.Start,v.Length) : error);
            if (cell.Value is { } value) return value.IsNumber ? FormulaValue.Of(Finite(value.Number,v)) : value;
            if (cell.Kind == PageColumn.Choice)
            {
                if (!string.IsNullOrEmpty(cell.Text)) return FormulaValue.Of(cell.Text);
                throw new EvalAbort(FormulaError.EmptyChoice(cell.Label,row ?? 1,v.Start,v.Length));
            }
            if (table is null) throw new EvalAbort(FormulaError.EmptyPageCell(cell.Label,v.Start,v.Length));
            throw new EvalAbort(FormulaError.EmptyTableCell(table.Definition.Label ?? table.Definition.Id,cell.Label,row ?? 1,v.Start,v.Length));
        }
        private FormulaValue PageStatistic(string statistic, double[] values, VariableExpr at)
        {
            var result = statistic switch
            {
                "mean" or "average" => Result(FormulaMath.Mean(values),at),
                "sd" => Result(FormulaMath.Sd(values),at),
                "cov" => Result(FormulaMath.Cov(values),at,divides:true),
                "min" => Min(values), "max" => Max(values), "count" => values.Length,
                "sum" => Finite(values.Sum(),at), "median" => Result(FormulaMath.Median(values),at),
                "range" => Finite(Max(values)-Min(values),at),
                _ => throw Fail("E300","Unknown row statistic ."+statistic,at)
            };
            return FormulaValue.Of(result);
        }

        /// <summary>Every reading of an input, in order: E301 at the first empty one.</summary>
        private static double[] AllReadings(InputSlot slot, Expr at)
        {
            if (slot.Readings.Count == 0) throw EmptyReading(slot, 1, at);
            var values = new double[slot.Readings.Count];
            for (var k = 0; k < values.Length; k++)
                values[k] = Finite(slot.Readings[k] ?? throw EmptyReading(slot, k + 1, at), at);
            return values;
        }

        /// <summary>Reading <paramref name="number"/> of an input, counted from 1: E308 outside its readings, E301 when it is empty.</summary>
        private static double ReadingAt(InputSlot slot, int number, Expr at)
        {
            if (number < 1 || number > slot.Readings.Count)
                throw new EvalAbort(FormulaError.TooFewReadings(slot.Label, slot.Readings.Count, number, at.Start, at.Length));
            return Finite(slot.Readings[number - 1] ?? throw EmptyReading(slot, number, at), at);
        }

        private static EvalAbort EmptyReading(InputSlot slot, int number, Expr at) =>
            Fail("E301", slot.IsMultiReading ? $"Reading {FormulaError.Number(number)} of \"{slot.Label}\" is empty" : $"Reading \"{slot.Label}\" is empty", at);

        private double Constant(VariableExpr v)
        {
            switch (v.Name)
            {
                case "pi": return Math.PI;
                case "e": return Math.E;
            }

            return _scope.Constants.TryGetValue(v.Name, out var constant)
                ? constant
                : throw Fail("E300", $"Unknown constant {{{v.Raw}}}", v);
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
                    throw new EvalAbort(FormulaError.NotPerformed(outcome, v.Start, v.Length));
                case OutcomeState.LeftOut:
                    throw new EvalAbort(FormulaError.LeftOut(outcome, v.Start, v.Length));
                default:
                    throw Fail("E306", $"Needs the result of \"{outcome.Name}\" first", v);
            }
        }

        private FormulaValue UnitAttribute(VariableExpr v)
        {
            if (!_scope.Unit.TryGetValue(v.Name, out var attribute))
                throw new EvalAbort(FormulaError.NoUnitValue(v.Name, v.Start, v.Length));
            return attribute.Value ?? throw new EvalAbort(FormulaError.NoUnitValue(attribute.Label, v.Start, v.Length));
        }

        /// <summary>A component or hybrid field: E310 when it has no value, naming the field.</summary>
        private static FormulaValue Attribute(Dictionary<string, UnitAttributeValue> values, VariableExpr v, string owner)
        {
            if (values.TryGetValue(v.Name, out var attribute) && attribute.Value is { } value) return value;
            var label = attribute?.Label ?? v.Name;
            throw new EvalAbort(new FormulaError("E310", $"{owner} has no value for \"{label}\"", v.Start, v.Length));
        }

        private int? BoundIndex(string name)
        {
            for (var binding = _bindings; binding is not null; binding = binding.Outer)
                if (binding.Name == name) return binding.Value;
            return null;
        }

        private FormulaValue BoundIndexValue(BoundIndexExpr index) =>
            FormulaValue.Of(BoundIndex(index.Name) ?? throw Fail("E300", $"\"{index.Name}\" is only available inside its sum or product", index));

        /// <summary>Bare <c>n</c>: the reading count of the test's first multi-reading input.</summary>
        private FormulaValue ReadingCount(ReadingCountExpr at)
        {
            foreach (var slot in _scope.Inputs.Values)
                if (slot.IsMultiReading) return FormulaValue.Of((double)slot.Readings.Count);
            throw Fail("E308", "\"n\" needs an input with several readings, and this test has none", at);
        }

        // ------------------------------------------------------------------ kinds of value

        private double Number(Expr e) => AsNumber(Eval(e), e);

        private static double AsNumber(FormulaValue value, Expr at)
        {
            if (value.IsBoolean) throw Fail("E300", "Expected a number here, found a true/false value", at);
            if (value.IsList) throw Fail("E300", "Expected a number here, found a list of readings; use a property such as .average or a function such as mean(…)", at);
            if (value.IsText) throw Fail("E300", "Expected a number here, found text", at);
            return value.Number;
        }

        private bool Boolean(Expr e) => AsBoolean(Eval(e), e);

        private static bool AsBoolean(FormulaValue value, Expr at)
        {
            if (!value.IsBoolean) throw Fail("E300", $"Expected a true/false value here, found {(value.IsList ? "a list of readings" : value.IsText ? "text" : "a number")}", at);
            return value.Boolean;
        }

        /// <summary>An argument that takes a list: a single number counts as a list of one.</summary>
        private IReadOnlyList<double> ListArgument(Expr e)
        {
            var value = Eval(e);
            return value.IsList ? value.List : new[] { AsNumber(value, e) };
        }

        private static double Finite(double value, Expr at)
        {
            if (!double.IsFinite(value)) throw Fail("E305", "Result is not a finite number", at);
            return value;
        }

        /// <summary>
        /// The value of a <see cref="FormulaMath"/> helper, or its problem as an error at <paramref name="at"/>. Set
        /// <paramref name="divides"/> when "not a number" can only mean a zero divisor (E302, Stage A spec on <c>cov</c> and
        /// <c>linearity</c>). <paramref name="firstList"/> and <paramref name="secondList"/> name the two inputs of an E312.
        /// </summary>
        private T Result<T>(MathResult<T> result, Expr at, bool divides = false, Expr? firstList = null, Expr? secondList = null)
        {
            switch (result.Problem)
            {
                case MathProblem.None:
                    return result.Value!;
                case MathProblem.TooFewValues:
                    throw Fail("E304", result.Message, at);
                case MathProblem.OutOfRange:
                    throw Fail("E309", result.Message, at);
                case MathProblem.LengthMismatch:
                    if (InputLabel(firstList) is { } first && InputLabel(secondList) is { } second)
                        throw new EvalAbort(FormulaError.ReadingCountsDiffer(first, result.CountA, second, result.CountB, at.Start, at.Length));
                    throw Fail("E312", result.Message, at);
                case MathProblem.NotANumber:
                    throw divides ? Fail("E302", result.Message, at) : Fail("E305", "Result is not a finite number", at);
                default:
                    throw Fail("E305", result.Message, at);
            }
        }

        private string? InputLabel(Expr? e) =>
            e is not null && Unwrapped(e) is VariableExpr { Kind: VariableKind.Input } v && _scope.Inputs.TryGetValue(v.Name, out var slot) ? slot.Label : null;

        // ------------------------------------------------------------------ operators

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

        /// <summary>
        /// Walks the left-leaning spine of a chain such as <c>1 + 1 + … + 1</c> in a loop, so its length costs no stack:
        /// the leftmost operand first, then each operator with its right operand, in order.
        /// </summary>
        private FormulaValue Binary(BinaryExpr top)
        {
            var spine = new List<BinaryExpr>();
            Expr leftmost = top;
            while (leftmost is BinaryExpr chain)
            {
                spine.Add(chain);
                leftmost = chain.Left;
            }

            var value = Eval(leftmost);
            for (var k = spine.Count - 1; k >= 0; k--) value = Apply(spine[k], value);
            return value;
        }

        /// <summary>
        /// One operator of a chain, given the value of its left operand. Under the revised rules <c>and</c> and <c>or</c> stop when the
        /// left side decides (A07-06); the original rules evaluate the right side too, so its error stops the formula.
        /// </summary>
        private FormulaValue Apply(BinaryExpr b, FormulaValue leftValue)
        {
            var shortCircuit = _scope.Rules != FormulaRuleSet.Original;
            switch (b.Op)
            {
                case "and":
                {
                    var left = AsBoolean(leftValue, b.Left);
                    if (shortCircuit && !left) return FormulaValue.Of(false);
                    var right = Boolean(b.Right);
                    return FormulaValue.Of(left && right);
                }
                case "or":
                {
                    var left = AsBoolean(leftValue, b.Left);
                    if (shortCircuit && left) return FormulaValue.Of(true);
                    var right = Boolean(b.Right);
                    return FormulaValue.Of(left || right);
                }
            }

            var isEquality = b.Op is "=" or "!=";
            if (isEquality && leftValue.IsText) return CompareText(b, leftValue, Eval(b.Right));
            var l = AsNumber(leftValue, b.Left);
            var rightValue = Eval(b.Right);
            if (isEquality && rightValue.IsText) return CompareText(b, leftValue, rightValue);
            var r = AsNumber(rightValue, b.Right);
            switch (b.Op)
            {
                case "+": return FormulaValue.Of(Finite(l + r, b));
                case "-": return FormulaValue.Of(Finite(l - r, b));
                case "*": return FormulaValue.Of(Finite(l * r, b));
                case "/": return FormulaValue.Of(Divide(l, r, b));
                case "^": return FormulaValue.Of(Power(l, r, b));
                case "<" or ">" or "<=" or ">=" or "=" or "!=": return FormulaValue.Of(FormulaComparison.Compare(b.Op, l, r, _scope.Rules));
                default: throw Fail("E300", $"Unknown operator {b.Op}", b);
            }
        }

        /// <summary><c>=</c> or <c>!=</c> between a text unit attribute and a <c>"text"</c> literal, ignoring case (Stage B spec §5).</summary>
        private FormulaValue CompareText(BinaryExpr b, FormulaValue left, FormulaValue right)
        {
            var first = Unwrapped(b.Left);
            var second = Unwrapped(b.Right);
            var attributeAndLiteral = (IsComparableText(first) && second is StringExpr) || (first is StringExpr && IsComparableText(second));
            if (!left.IsText || !right.IsText || !attributeAndLiteral)
                throw Fail("E300", "Text can only be compared between a text unit attribute and \"text\"", b);
            var pageChoice = first is VariableExpr { Kind: VariableKind.Data or VariableKind.Input } || second is VariableExpr { Kind: VariableKind.Data or VariableKind.Input };
            var same = pageChoice ? PageClipboard.Normalize(left.Text) == PageClipboard.Normalize(right.Text) : string.Equals(left.Text, right.Text, StringComparison.OrdinalIgnoreCase);
            return FormulaValue.Of(b.Op == "=" ? same : !same);
        }

        private bool IsComparableText(Expr e) => e is VariableExpr { Kind: VariableKind.Unit or VariableKind.Session or VariableKind.Data or VariableKind.Component or VariableKind.Hybrid }
            || e is VariableExpr { Kind: VariableKind.Input } v && _scope.Row?.Table.Definition.Columns.Any(c => c.Id == v.Name && c.Kind == PageColumn.Choice) == true;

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

        // ------------------------------------------------------------------ big operators, cases and subscripts

        private FormulaValue BigOperator(BigOperatorExpr big)
        {
            var isSum = big.Kind == BigOperatorKind.Sum;
            var name = isSum ? "sum" : "product";
            var first = BigOperatorLimit(big.Lower, "start", name);
            var last = BigOperatorLimit(big.Upper, "end", name);
            CheckReadingCountsAgree(big);
            var accumulated = isSum ? 0.0 : 1.0;
            if (last < first) return FormulaValue.Of(accumulated);

            var terms = (long)last - first + 1;
            if (terms > MaxBigOperatorTerms - _terms)
                throw Fail("E305", $"The {name} has too many terms (a formula can run {FormulaError.Number(MaxBigOperatorTerms)} at most)", big);
            _terms += terms;

            var outer = _bindings;
            for (var i = first; i <= last; i++)
            {
                _bindings = new Binding(big.IndexName, i, outer);
                var term = Number(big.Body);
                accumulated = Finite(isSum ? accumulated + term : accumulated * term, big);
            }

            _bindings = outer;
            return FormulaValue.Of(accumulated);
        }

        /// <summary>
        /// For a sum or product up to bare <c>n</c> whose body reads <c>{x.i}</c> of an input with a different number of
        /// readings than <c>n</c>: E312, naming both inputs (a shorter-counted input would otherwise be summed in part).
        /// </summary>
        private void CheckReadingCountsAgree(BigOperatorExpr big)
        {
            if (Unwrapped(big.Upper) is not ReadingCountExpr) return;
            var source = FirstMultiReadingInput();
            if (source is null) return;
            VariableExpr? mismatch = null;
            InputSlot? other = null;
            FormulaWalker.Walk(big.Body, node =>
            {
                if (mismatch is not null || node is not VariableExpr { Kind: VariableKind.Input } v || v.Property != big.IndexName) return;
                if (_scope.Inputs.TryGetValue(v.Name, out var slot) && slot.Readings.Count != source.Readings.Count)
                {
                    mismatch = v;
                    other = slot;
                }
            });
            if (mismatch is not null && other is not null)
                throw new EvalAbort(FormulaError.ReadingCountsDiffer(source.Label, source.Readings.Count, other.Label, other.Readings.Count, mismatch.Start, mismatch.Length));
        }

        private InputSlot? FirstMultiReadingInput()
        {
            foreach (var slot in _scope.Inputs.Values)
                if (slot.IsMultiReading) return slot;
            return null;
        }

        private int BigOperatorLimit(Expr limit, string which, string name)
        {
            var value = Number(limit);
            if (!double.IsFinite(value) || Math.Abs(value - Math.Round(value)) > Tolerance)
                throw Fail("E305", $"The {which} of the {name} must be a whole number", limit);
            if (Math.Abs(value) > MaxBigOperatorLimit)
                throw Fail("E305", $"The {which} of the {name} is too large", limit);
            return (int)Math.Round(value);
        }

        private FormulaValue Cases(CasesExpr cases)
        {
            foreach (var branch in cases.Branches)
                if (branch.Condition is null || Boolean(branch.Condition)) return Eval(branch.Value);
            throw new EvalAbort(FormulaError.NoCaseApplies(cases.Start, cases.Length));
        }

        /// <summary><c>linfit(…)_1</c>, or one item of a list. A subscript on anything else has no value (the validator reports it first).</summary>
        private FormulaValue Subscript(SubscriptExpr s)
        {
            var isLinfit = Unwrapped(s.Base) is CallExpr { Name: "linfit" };
            var value = Eval(s.Base);
            if (!value.IsList) throw Fail("E300", "A subscript is only supported on linfit(…)", s);

            var index = Number(s.Subscript);
            if (index == Math.Floor(index) && index >= 1 && index <= value.List.Count) return FormulaValue.Of(value.List[(int)index - 1]);
            if (isLinfit) throw new EvalAbort(FormulaError.LinfitNeedsSubscript(s.Start, s.Length) with { Code = "E300" });
            throw Fail("E300", $"The subscript must be a whole number from 1 to {FormulaError.Number(value.List.Count)}", s.Subscript);
        }

        // ------------------------------------------------------------------ functions

        private FormulaValue Call(CallExpr c)
        {
            var problem = FormulaFunctions.ArityProblem(c.Name, c.Args.Count);
            if (problem is not null) throw Fail("E300", problem, c);
            if (c.Name == "count" && c.Args.Count == 1 && Unwrapped(c.Args[0]) is VariableExpr countVariable)
            {
                if (countVariable.Kind == VariableKind.Data) { var value = PageVariable(countVariable,true); return FormulaValue.Of(value.IsList ? value.List.Count : 1.0); }
                if (countVariable.Kind == VariableKind.Row && _scope.Row is not null) return FormulaValue.Of(1.0);
                if (countVariable.Kind == VariableKind.Input && countVariable.Property is null && _scope.Row?.Table.Definition.Columns.Any(c => c.Id == countVariable.Name && c.Kind is PageColumn.Reading or PageColumn.Calculated) == true) return FormulaValue.Of(1.0);
            }
            switch (c.Name)
            {
                case "frac": return FormulaValue.Of(Divide(Number(c.Args[0]), Number(c.Args[1]), c));
                case "sqrt": return FormulaValue.Of(Finite(Math.Sqrt(Number(c.Args[0])), c));
                case "root": return FormulaValue.Of(Root(Number(c.Args[0]), Number(c.Args[1]), c));
                case "abs": return FormulaValue.Of(Math.Abs(Number(c.Args[0])));
                case "exp": return FormulaValue.Of(Finite(Math.Exp(Number(c.Args[0])), c));
                case "ln": return FormulaValue.Of(Finite(Math.Log(Number(c.Args[0])), c));
                case "log": return FormulaValue.Of(Finite(Math.Log10(Number(c.Args[0])), c));
                case "floor": return FormulaValue.Of(Result(FormulaMath.Floor(Number(c.Args[0])), c));
                case "ceil": return FormulaValue.Of(Result(FormulaMath.Ceil(Number(c.Args[0])), c));
                case "round": return FormulaValue.Of(Result(FormulaMath.Round(Number(c.Args[0]), Number(c.Args[1])), c));
                case "cov": return FormulaValue.Of(Result(FormulaMath.Cov(ListArgument(c.Args[0])), c, divides: true));
                case "percenterror": return AgainstTarget(c, FormulaMath.PercentError, FormulaMath.PercentError, divides: true);
                case "deviation": return AgainstTarget(c, FormulaMath.Deviation, FormulaMath.Deviation, divides: false);
                case "linearity": return AgainstTarget(c, FormulaMath.Linearity, FormulaMath.Linearity, divides: true);
                case "interpolate":
                    return FormulaValue.Of(Result(FormulaMath.Interpolate(ListArgument(c.Args[0]), ListArgument(c.Args[1]), Number(c.Args[2])), c,
                        firstList: c.Args[0], secondList: c.Args[1]));
                case "halfvalue":
                    return FormulaValue.Of(Result(FormulaMath.HalfValue(ListArgument(c.Args[0]), ListArgument(c.Args[1])), c,
                        firstList: c.Args[0], secondList: c.Args[1]));
                case "linfit":
                {
                    var fit = Result(FormulaMath.LinFit(ListArgument(c.Args[0]), ListArgument(c.Args[1])), c, divides: true, c.Args[0], c.Args[1]);
                    return FormulaValue.Of(new[] { fit.Slope, fit.Intercept, fit.RSquared });
                }
                case "polyval":
                    return FormulaValue.Of(Finite(PolyFit(c).At(Number(c.Args[3])), c));
                case "polyrsq":
                    return FormulaValue.Of(PolyFit(c).RSquared);
                case "polycoef":
                {
                    var fit = PolyFit(c);
                    var power = Number(c.Args[3]);
                    if (power != Math.Floor(power) || power < 0 || power >= fit.Coefficients.Count)
                        throw Fail("E300", $"The power must be a whole number from 0 to {fit.Coefficients.Count - 1}", c.Args[3]);
                    return FormulaValue.Of(fit.Coefficients[(int)power]);
                }
            }

            // A list argument counts as its readings, so max({x}) and max({a}, {b}) are the same function.
            var values = new List<double>(c.Args.Count);
            var owners = new List<int>(c.Args.Count);
            for (var a = 0; a < c.Args.Count; a++)
            {
                foreach (var v in ListArgument(c.Args[a]))
                {
                    values.Add(v);
                    owners.Add(a);
                }
            }

            switch (c.Name)
            {
                case "min": return FormulaValue.Of(Min(values));
                case "max": return FormulaValue.Of(Max(values));
                case "mean":
                case "avg": return FormulaValue.Of(Result(FormulaMath.Mean(values), c));
                case "median": return FormulaValue.Of(Result(FormulaMath.Median(values), c));
                case "count": return FormulaValue.Of(FormulaMath.Count(values));
                case "sd": return FormulaValue.Of(Result(FormulaMath.Sd(values), c));
                case "worst":
                {
                    var winner = 0;
                    for (var i = 1; i < values.Count; i++)
                        if (Math.Abs(values[i]) > Math.Abs(values[winner])) winner = i;
                    if (ReferenceEquals(c, _rootCall)) RootWorst = owners[winner];
                    return FormulaValue.Of(values[winner]);
                }
                default:
                    throw Fail("E300", $"\"{c.Name}\" is not supported in this version", c);
            }
        }

        /// <summary>The fit of <c>polyval</c>, <c>polyrsq</c> or <c>polycoef</c>: x list, y list, degree.</summary>
        private PolyFitValues PolyFit(CallExpr c) =>
            Result(FormulaMath.PolyFit(ListArgument(c.Args[0]), ListArgument(c.Args[1]), Number(c.Args[2])), c, divides: true,
                c.Args[0], c.Args[1])!;

        /// <summary>A helper of the form <c>f(x, t)</c>, whose target is a number or a list of the same length as the readings.</summary>
        private FormulaValue AgainstTarget(
            CallExpr c,
            Func<IReadOnlyList<double>, double, MathResult<double>> withNumber,
            Func<IReadOnlyList<double>, IReadOnlyList<double>, MathResult<double>> withList,
            bool divides)
        {
            var readings = ListArgument(c.Args[0]);
            var target = Eval(c.Args[1]);
            var result = target.IsList ? withList(readings, target.List) : withNumber(readings, AsNumber(target, c.Args[1]));
            return FormulaValue.Of(Result(result, c, divides, c.Args[0], c.Args[1]));
        }

        private static double Min(IReadOnlyList<double> values)
        {
            var best = values[0];
            foreach (var v in values) if (v < best) best = v;
            return best;
        }

        private static double Max(IReadOnlyList<double> values)
        {
            var best = values[0];
            foreach (var v in values) if (v > best) best = v;
            return best;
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
