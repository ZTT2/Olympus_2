using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>
/// Checks a formula against a <see cref="FormulaSchema"/> without evaluating it: unknown names (with
/// "did you mean" suggestions and a <see cref="FormulaError.Replacement"/>), properties, indexes,
/// bare words, function arity and the result type. All problems are collected in one walk. The walk
/// uses an explicit stack, so a very long flat formula cannot overflow the call stack.
/// </summary>
public static class FormulaValidator
{
    private enum ResultType { Number, Bool, List, Text, Unknown }

    /// <summary>The input properties, in the order of the guide (§2.1).</summary>
    public static IReadOnlyList<string> InputProperties { get; } = new[]
    {
        "average", "mean", "sd", "cov", "min", "max", "range", "sum", "count", "median", "first", "last",
        "worst", "target",
    };

    // Common wrong spellings that edit distance would not find.
    private static readonly Dictionary<string, string> PropertyAliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["avg"] = "average", ["ave"] = "average", ["stdev"] = "sd", ["std"] = "sd", ["stddev"] = "sd",
        ["med"] = "median", ["total"] = "sum", ["len"] = "count", ["length"] = "count", ["n"] = "count",
        ["lowest"] = "min", ["highest"] = "max", ["cv"] = "cov", ["setpoint"] = "target",
    };

    private static readonly string[] BuiltInConstants = { "pi", "e" };

    /// <summary>
    /// Parses and checks <paramref name="source"/>. Parse errors are returned unchanged and stop
    /// further checks; otherwise every problem found is returned in source order.
    /// </summary>
    public static IReadOnlyList<FormulaError> Validate(string source, FormulaSchema schema, FormulaKind expected)
    {
        var parsed = FormulaParser.Parse(source);
        if (parsed.Errors.Count > 0) return parsed.Errors;
        if (parsed.Node is null) return new[] { new FormulaError(0, 0, "The formula is empty") };

        var walker = new Walker(schema ?? FormulaSchema.Empty);
        walker.Walk(parsed.Node);

        var type = TypeOf(parsed.Node, walker.Inputs);
        var typeError = ResultTypeError(parsed.Node, type, expected);
        if (typeError is not null) walker.Errors.Add(typeError);

        // OrderBy is stable, so errors at the same position keep the order they were found in.
        return walker.Errors.OrderBy(e => e.Start).ToList();
    }

    /// <summary>
    /// Every distinct reference in the formula (by kind, id and property), in source order, each with
    /// the position of its first occurrence.
    /// </summary>
    public static IReadOnlyList<ReferencePath> ReferencesOf(FormulaNode node)
    {
        var found = new List<ReferencePath>();
        if (node is null) return found;

        var seen = new HashSet<(ReferenceKind, string, string?)>();
        var stack = new Stack<(FormulaNode Node, Ctx? Ctx)>();
        stack.Push((node, null));
        while (stack.Count > 0)
        {
            var (current, ctx) = stack.Pop();
            if (current is ReferenceNode r && seen.Add((r.Path.Kind, r.Path.Id, r.Path.Property)))
                found.Add(r.Path);
            PushChildren(stack, current, ctx);
        }
        return found;
    }

    // ------------------------------------------------------------------ scope and traversal

    /// <summary>One enclosing big operator; <c>Variable</c> is null while inside its limits.</summary>
    private sealed record Ctx(Ctx? Parent, string? Variable);

    private static bool IsBound(Ctx? ctx, string name)
    {
        for (var c = ctx; c is not null; c = c.Parent)
        {
            if (c.Variable == name) return true;
        }
        return false;
    }

    private static void PushChildren(Stack<(FormulaNode Node, Ctx? Ctx)> stack, FormulaNode node, Ctx? ctx)
    {
        switch (node)
        {
            case UnaryNode u:
                stack.Push((u.Operand, ctx));
                break;
            case BinaryNode b:
                stack.Push((b.Right, ctx));
                stack.Push((b.Left, ctx));
                break;
            case CallNode c:
                for (var i = c.Args.Count - 1; i >= 0; i--) stack.Push((c.Args[i], ctx));
                break;
            case ScriptNode s:
                // A bare word in a sub- or superscript is typesetting (mu_0), not a value.
                if (s.Sup is not null and not SymbolNode) stack.Push((s.Sup, ctx));
                if (s.Sub is not null and not SymbolNode) stack.Push((s.Sub, ctx));
                stack.Push((s.Base, ctx));
                break;
            case BigOperatorNode o:
                stack.Push((o.Body, new Ctx(ctx, o.IndexVariable)));
                stack.Push((o.To, new Ctx(ctx, null)));
                stack.Push((o.From, new Ctx(ctx, null)));
                break;
            case CasesNode cs:
                for (var i = cs.Branches.Count - 1; i >= 0; i--)
                {
                    var (value, condition) = cs.Branches[i];
                    if (condition is not null) stack.Push((condition, ctx));
                    stack.Push((value, ctx));
                }
                break;
        }
    }

    // ------------------------------------------------------------------ result type

    private static ResultType TypeOf(FormulaNode node, IReadOnlyDictionary<string, InputSchema> inputs)
    {
        // No recursion: only the base of a script and the first branch of cases are followed, in a loop.
        var subscripted = false;
        var current = node;
        while (true)
        {
            switch (current)
            {
                case ScriptNode s:
                    subscripted |= s.Sub is not null;
                    current = s.Base;
                    continue;
                case CasesNode { Branches.Count: > 0 } cs:
                    current = cs.Branches[0].Value;
                    continue;
            }
            break;
        }

        var type = current switch
        {
            NumberNode => ResultType.Number,
            StringNode => ResultType.Text,
            ReferenceNode r => TypeOfReference(r.Path, inputs),
                        UnaryNode u => u.Op == "not" ? ResultType.Bool : ResultType.Number,
            BinaryNode b => b.Op is "+" or "-" or "*" or "/" or "^" ? ResultType.Number : ResultType.Bool,
            CallNode c => c.Name == "linfit" ? ResultType.List : ResultType.Number,
            BigOperatorNode => ResultType.Number,
            _ => ResultType.Unknown,
        };
        return subscripted && type == ResultType.List ? ResultType.Number : type;
    }

    private static ResultType TypeOfReference(ReferencePath path, IReadOnlyDictionary<string, InputSchema> inputs)
    {
        switch (path.Kind)
        {
            case ReferenceKind.Unit:
                return ResultType.Unknown;
            case ReferenceKind.Input when path.Property is null:
                if (!inputs.TryGetValue(path.Id, out var input)) return ResultType.Unknown;
                return input.Readings == "1" ? ResultType.Number : ResultType.List;
            default:
                return ResultType.Number;
        }
    }

    private static FormulaError? ResultTypeError(FormulaNode node, ResultType type, FormulaKind expected)
    {
        if (type == ResultType.Unknown) return null;
        if (expected == FormulaKind.Number)
        {
            return type switch
            {
                ResultType.Bool => new FormulaError(node.Start, node.Length, "This formula gives true/false, not a number"),
                ResultType.List => new FormulaError(node.Start, node.Length,
                    "This formula gives a list of readings, not a number; use a property such as .average"),
                ResultType.Text => new FormulaError(node.Start, node.Length, "This formula gives text, not a number"),
                _ => null,
            };
        }
        return type switch
        {
            ResultType.Number => new FormulaError(node.Start, node.Length, "This formula gives a number, not true/false"),
            ResultType.List => new FormulaError(node.Start, node.Length, "This formula gives a list of readings, not true/false"),
            ResultType.Text => new FormulaError(node.Start, node.Length, "This formula gives text, not true/false"),
            _ => null,
        };
    }

    // ------------------------------------------------------------------ the walk

    private sealed class Walker
    {
        private readonly Dictionary<string, InputSchema> _inputs = new(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, InputSchema> Inputs => _inputs;
        private readonly HashSet<string> _earlierTests;
        private readonly HashSet<string> _unitAttributes;
        private readonly HashSet<string> _constants;

        public Walker(FormulaSchema schema)
        {
            foreach (var input in schema.Inputs ?? Array.Empty<InputSchema>())
            {
                if (input is not null) _inputs.TryAdd(input.Id, input);
            }
            _earlierTests = new HashSet<string>(schema.EarlierTestIds ?? Array.Empty<string>(), StringComparer.Ordinal);
            _unitAttributes = new HashSet<string>(schema.UnitAttributes ?? Array.Empty<string>(), StringComparer.Ordinal);
            _constants = new HashSet<string>(schema.Constants ?? Array.Empty<string>(), StringComparer.Ordinal);
            foreach (var builtIn in BuiltInConstants) _constants.Add(builtIn);
        }

        public List<FormulaError> Errors { get; } = new();


        public void Walk(FormulaNode root)
        {
            var stack = new Stack<(FormulaNode Node, Ctx? Ctx)>();
            stack.Push((root, null));
            while (stack.Count > 0)
            {
                var (node, ctx) = stack.Pop();
                switch (node)
                {
                    case ReferenceNode r:
                        CheckReference(r.Path, ctx);
                        break;
                    case SymbolNode s:
                        CheckSymbol(s, ctx);
                        break;
                    case CallNode c:
                        CheckCall(c);
                        break;
                }
                PushChildren(stack, node, ctx);
            }
        }

        // -------------------------------------------------------------- references

        private void CheckReference(ReferencePath p, Ctx? ctx)
        {
            switch (p.Kind)
            {
                case ReferenceKind.Input:
                    CheckInput(p, ctx);
                    break;

                case ReferenceKind.Test:
                    if (_earlierTests.Contains(p.Id)) break;
                    var test = Suggest(p.Id, _earlierTests);
                    if (test is not null)
                        Report(p, $"Unknown test \"{p.Id}\" — did you mean \"{test}\"?", test, RefText(p.Kind, test, p.Property));
                    else
                        Report(p, $"\"{p.Id}\" must come earlier in the suite");
                    break;

                case ReferenceKind.Unit:
                    if (_unitAttributes.Contains(p.Id)) break;
                    var attribute = Suggest(p.Id, _unitAttributes);
                    if (attribute is not null)
                        Report(p, $"Unknown unit attribute \"{p.Id}\" — did you mean \"{attribute}\"?", attribute,
                            RefText(p.Kind, attribute, null));
                    else
                        Report(p, $"Unknown unit attribute \"{p.Id}\"");
                    break;

                default:
                    if (_constants.Contains(p.Id)) break;
                    var constant = Suggest(p.Id, _constants);
                    if (constant is not null)
                        Report(p, $"Unknown constant \"{p.Id}\" — did you mean \"{constant}\"?", constant,
                            RefText(p.Kind, constant, null));
                    else
                        Report(p, $"Unknown constant \"{p.Id}\"");
                    break;
            }
        }

        private void CheckInput(ReferencePath p, Ctx? ctx)
        {
            if (!_inputs.TryGetValue(p.Id, out var input))
            {
                var id = Suggest(p.Id, _inputs.Keys);
                if (id is not null)
                    Report(p, $"Unknown input \"{p.Id}\" — did you mean \"{id}\"?", id, RefText(p.Kind, id, p.Property));
                else
                    Report(p, $"Unknown input \"{p.Id}\"");
                return;
            }

            var property = p.Property;
            if (property is null) return;

            if (property.Length > 0 && property.All(char.IsAsciiDigit))
            {
                var index = int.TryParse(property, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : int.MaxValue;
                if (index == 0)
                {
                    Report(p, $"Readings are counted from 1, so \".{property}\" is not a reading of \"{p.Id}\"");
                }
                else if (int.TryParse(input.Readings, NumberStyles.None, CultureInfo.InvariantCulture, out var fixedCount)
                         && index > fixedCount)
                {
                    Report(p, $"\"{p.Id}\" has {Count(fixedCount, "reading")}, so \".{property}\" does not exist");
                }
                return;
            }

            if (IsBound(ctx, property)) return;

            if (property == "i")
            {
                Report(p, "\".i\" only works inside sum or product");
                return;
            }

            if (InputProperties.Contains(property))
            {
                if (property == "target" && !input.HasTarget)
                    Report(p, $"\"{p.Id}\" has no target");
                else if (property is "sd" or "cov" && input.Readings == "1")
                    Report(p, OneReading(p.Id, property));
                return;
            }

            var suggestion = SuggestProperty(property);
            if (suggestion is not null)
                Report(p, $"Unknown property \".{property}\" — did you mean \".{suggestion}\"?", suggestion,
                    RefText(p.Kind, p.Id, suggestion));
            else
                Report(p, $"Unknown property \".{property}\" for \"{p.Id}\"");
        }

        private static string? SuggestProperty(string property)
        {
            if (PropertyAliases.TryGetValue(property, out var alias)) return alias;
            return Suggest(property, InputProperties);
        }

        // -------------------------------------------------------------- bare words

        private void CheckSymbol(SymbolNode s, Ctx? ctx)
        {
            var name = s.Name;
            if (IsBound(ctx, name) || (name == "n" && ctx is not null)) return;

            if (name == "n")
            {
                Report(s, "\"n\" is only valid inside sum or product");
            }
            else if (_constants.Contains(name))
            {
                Report(s, $"\"{name}\" has no value; use {{const.{name}}}", null, $"{{const.{name}}}");
            }
            else if (FormulaFunctions.GreekSymbols.Contains(name))
            {
                Report(s, $"\"{name}\" has no value; define a constant and use {{const.{name}}}");
            }
            else if (name.Length > 1)
            {
                Report(s, $"\"{name}\" is not a function or symbol; variables need braces: {{{name}}}");
            }
            else
            {
                Report(s, $"\"{name}\" has no value; variables need braces: {{{name}}}");
            }
        }

        // -------------------------------------------------------------- calls

        private void CheckCall(CallNode call)
        {
            if (!FormulaFunctions.TryGet(call.Name, out var info))
            {
                var best = FormulaFunctions.NearestName(call.Name, FormulaFunctions.All.Select(f => f.Name));
                Errors.Add(new FormulaError(call.Start, call.Name.Length, FormulaFunctions.UnknownFunctionMessage(call.Name),
                    best, best));
                return;
            }

            var count = call.Args.Count;
            if (count < info.MinArgs || count > info.MaxArgs)
            {
                var message = info.MaxArgs == int.MaxValue
                    ? $"\"{call.Name}\" needs at least {Count(info.MinArgs, "argument")}, not {count.ToString(CultureInfo.InvariantCulture)}"
                    : info.MinArgs == info.MaxArgs
                        ? $"\"{call.Name}\" takes {Count(info.MinArgs, "argument")}, not {count.ToString(CultureInfo.InvariantCulture)}"
                        : $"\"{call.Name}\" takes {info.MinArgs.ToString(CultureInfo.InvariantCulture)} to " +
                          $"{info.MaxArgs.ToString(CultureInfo.InvariantCulture)} arguments, not {count.ToString(CultureInfo.InvariantCulture)}";
                Errors.Add(new FormulaError(call.Start, call.Length, message));
            }

            // sd and cov of one reading are always undefined (a lone argument); linfit needs at least two points.
            var checksReadings = call.Name == "linfit" || (call.Name is "sd" or "cov" && count == 1);
            if (!checksReadings) return;
            foreach (var arg in call.Args)
            {
                if (arg is ReferenceNode { Path: { Kind: ReferenceKind.Input, Property: null } path }
                    && _inputs.TryGetValue(path.Id, out var input) && input.Readings == "1")
                {
                    Errors.Add(new FormulaError(path.Start, path.Length, OneReading(path.Id, call.Name)));
                }
            }
        }

        // -------------------------------------------------------------- helpers

        private void Report(ReferencePath p, string message, string? suggestion = null, string? replacement = null) =>
            Errors.Add(new FormulaError(p.Start, p.Length, message, suggestion, replacement));

        private void Report(FormulaNode node, string message, string? suggestion = null, string? replacement = null) =>
            Errors.Add(new FormulaError(node.Start, node.Length, message, suggestion, replacement));
    }

    private static string OneReading(string id, string what) =>
        $"\"{id}\" has one reading, so {what} is always undefined";

    private static string Count(int n, string noun) =>
        $"{n.ToString(CultureInfo.InvariantCulture)} {noun}{(n == 1 ? string.Empty : "s")}";

    /// <summary>The reference as source text; for a test the property is always "result".</summary>
    private static string RefText(ReferenceKind kind, string id, string? property) => kind switch
    {
        ReferenceKind.Test => $"{{test.{id}.result}}",
        ReferenceKind.Unit => $"{{unit.{id}}}",
        ReferenceKind.Const => $"{{const.{id}}}",
        _ => property is null ? $"{{{id}}}" : $"{{{id}.{property}}}",
    };

    /// <summary>A case-only difference first, then the nearest name within the shared edit-distance rule.</summary>
    private static string? Suggest(string name, IEnumerable<string> candidates)
    {
        var list = candidates as IReadOnlyCollection<string> ?? candidates.ToList();
        foreach (var candidate in list)
        {
            if (candidate != name && string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase)) return candidate;
        }
        return FormulaFunctions.NearestName(name, list);
    }
}
