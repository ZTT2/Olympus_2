using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>
/// Supplies the Typst source of a reference's Symbol field and the text of its value for shown work.
/// </summary>
public interface IFormulaSymbols
{
    /// <summary>The Symbol field (Typst source, e.g. <c>"kVp"_80</c>) for a reference, or null.</summary>
    string? SymbolFor(ReferencePath path);

    /// <summary>The value to show in place of the reference when substituting values, or null.</summary>
    string? ValueTextFor(ReferencePath path);
}

/// <summary>Turns a parsed formula into a <see cref="MathNode"/> layout tree (guide §2.5, §3).</summary>
public static class FormulaTypesetter
{
    private const string ThinSpace = " ";
    private const string Minus = "−";

    // Binding strengths used to decide where brackets are needed.
    private const int PrecOr = 10;
    private const int PrecAnd = 20;
    private const int PrecCompare = 30;
    private const int PrecAdd = 40;
    private const int PrecNegate = 45;
    private const int PrecMultiply = 50;
    private const int PrecNot = 60;
    private const int PrecPower = 70;
    private const int PrecFraction = 80;
    private const int PrecPowerBase = 90;
    private const int PrecAtom = 100;

    private static readonly Dictionary<string, string> GreekLetters = new(StringComparer.Ordinal)
    {
        ["alpha"] = "α", ["beta"] = "β", ["gamma"] = "γ", ["delta"] = "δ",
        ["epsilon"] = "ε", ["zeta"] = "ζ", ["eta"] = "η", ["theta"] = "θ",
        ["iota"] = "ι", ["kappa"] = "κ", ["lambda"] = "λ", ["mu"] = "μ",
        ["nu"] = "ν", ["xi"] = "ξ", ["omicron"] = "ο", ["pi"] = "π",
        ["rho"] = "ρ", ["sigma"] = "σ", ["tau"] = "τ", ["upsilon"] = "υ",
        ["phi"] = "φ", ["chi"] = "χ", ["psi"] = "ψ", ["omega"] = "ω",
    };

    /// <summary>
    /// Typesets a parsed tree. Numbers are formatted from their value (shortest round-trip,
    /// invariant culture); use <see cref="TypesetOrRaw"/> to keep numbers as written.
    /// </summary>
    public static MathNode Typeset(FormulaNode node, IFormulaSymbols? symbols = null, bool substituteValues = false)
    {
        ArgumentNullException.ThrowIfNull(node);
        return new Builder(null, symbols, substituteValues).Build(node);
    }

    /// <summary>
    /// Parses and typesets <paramref name="source"/>, keeping numbers as written. A formula that does
    /// not parse (or cannot be laid out) comes back as its raw text in the error hue; never throws.
    /// </summary>
    public static MathNode TypesetOrRaw(string source, IFormulaSymbols? symbols = null, bool substituteValues = false)
    {
        source ??= string.Empty;
        try
        {
            var parsed = FormulaParser.Parse(source);
            if (!parsed.Ok || parsed.Node is null) return Raw(source);
            var normalized = FormulaLexer.Normalize(source);
            return new Builder(normalized, symbols, substituteValues).Build(parsed.Node);
        }
        catch (Exception)
        {
            return Raw(source);
        }
    }

    private static MathNode Raw(string source) => new MathText(source, MathStyle.Upright, MathHue.Error);

    private static MathHue HueOf(ReferenceKind kind) => kind switch
    {
        ReferenceKind.Input => MathHue.Input,
        ReferenceKind.Test => MathHue.Test,
        ReferenceKind.Unit => MathHue.Unit,
        ReferenceKind.Const => MathHue.Const,
        _ => MathHue.None,
    };

    private static MathNode Row(List<MathNode> items) => new MathRow(items);

    private static MathNode Join(IReadOnlyList<MathNode> items)
    {
        if (items.Count == 1) return items[0];
        var row = new List<MathNode>(items.Count * 2);
        for (var i = 0; i < items.Count; i++)
        {
            if (i > 0) row.Add(new MathText(", ", MathStyle.Normal));
            row.Add(items[i]);
        }
        return Row(row);
    }

    private static MathNode WithHue(MathNode node, MathHue hue) => node switch
    {
        MathText t => t with { Hue = hue },
        MathRow r => new MathRow(r.Items.Select(i => WithHue(i, hue)).ToList()),
        MathFraction f => new MathFraction(WithHue(f.Numerator, hue), WithHue(f.Denominator, hue)),
        MathScripts s => new MathScripts(WithHue(s.Base, hue),
            s.Sub is null ? null : WithHue(s.Sub, hue), s.Sup is null ? null : WithHue(s.Sup, hue)),
        MathRadical r => new MathRadical(WithHue(r.Radicand, hue), r.Index is null ? null : WithHue(r.Index, hue)),
        MathBracket b => new MathBracket(b.Open, b.Close, WithHue(b.Inner, hue)),
        MathOverline o => new MathOverline(WithHue(o.Inner, hue)),
        MathBigOperator o => new MathBigOperator(o.Symbol,
            o.Below is null ? null : WithHue(o.Below, hue), o.Above is null ? null : WithHue(o.Above, hue),
            WithHue(o.Body, hue)),
        MathCases c => new MathCases(c.Rows
            .Select(r => (WithHue(r.Value, hue), r.Condition is null ? null : WithHue(r.Condition, hue)))
            .ToList()),
        _ => node,
    };

    private sealed class Builder
    {
        private readonly string? _source;
        private readonly IFormulaSymbols? _symbols;
        private readonly bool _substitute;

        public Builder(string? source, IFormulaSymbols? symbols, bool substitute)
        {
            _source = source;
            _symbols = symbols;
            _substitute = substitute;
        }

        public MathNode Build(FormulaNode node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (node)
            {
                case NumberNode n:
                    return new MathText(NumberText(n), MathStyle.Normal);
                case StringNode s:
                    return new MathText(s.Value, MathStyle.Upright);
                case SymbolNode sym:
                    return Symbol(sym.Name);
                case ReferenceNode r:
                    return Reference(r.Path);
                case UnaryNode u:
                    return Unary(u);
                case BinaryNode b:
                    return Binary(b);
                case CallNode c:
                    return Call(c);
                case ScriptNode sc:
                    return new MathScripts(Child(sc.Base, PrecPowerBase),
                        sc.Sub is null ? null : Build(sc.Sub),
                        sc.Sup is null ? null : Build(sc.Sup));
                case BigOperatorNode big:
                    return BigOperator(big);
                case CasesNode cases:
                    return Cases(cases);
                default:
                    return new MathText("?", MathStyle.Upright, MathHue.Error);
            }
        }

        private string NumberText(NumberNode n)
        {
            if (_source is not null && n.Start >= 0 && n.Length > 0 && n.Start + n.Length <= _source.Length)
            {
                var text = _source.Substring(n.Start, n.Length).Trim();
                if (text.Length > 0 && (char.IsDigit(text[0]) || text[0] == '.')) return text;
            }
            return n.Value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static MathNode Symbol(string name)
        {
            if (GreekLetters.TryGetValue(name, out var letter)) return new MathText(letter, MathStyle.Italic);
            return new MathText(name, name.Length == 1 ? MathStyle.Italic : MathStyle.Upright);
        }

        // ----- brackets and precedence -----

        private static int Prec(FormulaNode node) => node switch
        {
            BinaryNode b => b.Op switch
            {
                "or" => PrecOr,
                "and" => PrecAnd,
                "+" or "-" => PrecAdd,
                "*" => PrecMultiply,
                "^" => PrecPower,
                "/" => PrecFraction,
                _ => PrecCompare,
            },
            UnaryNode u => u.Op == "-" ? PrecNegate : PrecNot,
            BigOperatorNode => PrecNegate,
            _ => PrecAtom,
        };

        private MathNode Child(FormulaNode node, int minPrec)
        {
            var built = Build(node);
            return Prec(node) < minPrec ? new MathBracket("(", ")", built) : built;
        }

        private static bool IsNegation(FormulaNode node) => node is UnaryNode { Op: "-" };

        // ----- unary and binary operators -----

        private MathNode Unary(UnaryNode u)
        {
            if (u.Op == "-")
                return Row(new List<MathNode>
                {
                    new MathText(Minus, MathStyle.Operator),
                    Child(u.Operand, PrecNegate + 1),
                });
            return Row(new List<MathNode>
            {
                new MathText("¬", MathStyle.Operator),
                Child(u.Operand, PrecNot),
            });
        }

        private MathNode Binary(BinaryNode b)
        {
            switch (b.Op)
            {
                case "/":
                    return new MathFraction(Build(b.Left), Build(b.Right));
                case "^":
                    return new MathScripts(Child(b.Left, PrecPowerBase), null, Build(b.Right));
                default:
                    return Chain(b);
            }
        }

        // Left-associative operators of one precedence level become one flat row, built iteratively
        // so a very long "1 + 1 + …" cannot overflow the stack.
        private MathNode Chain(BinaryNode top)
        {
            var level = Prec(top);
            var spine = new List<BinaryNode>();
            FormulaNode current = top;
            while (current is BinaryNode b && b.Op != "/" && b.Op != "^" && Prec(b) == level)
            {
                spine.Add(b);
                current = b.Left;
            }

            var items = new List<MathNode>(spine.Count * 2 + 1);
            // A leading negation reads fine unbracketed in a sum or product.
            items.Add(IsNegation(current) && level is PrecAdd or PrecMultiply
                ? Build(current)
                : Child(current, level));

            for (var i = spine.Count - 1; i >= 0; i--)
            {
                var b = spine[i];
                items.Add(OperatorText(b));
                var bracketNegation = IsNegation(b.Right);
                var right = bracketNegation
                    ? new MathBracket("(", ")", Build(b.Right))
                    : Child(b.Right, level + 1);
                items.Add(right);
            }
            return Row(items);
        }

        private static MathNode OperatorText(BinaryNode b)
        {
            switch (b.Op)
            {
                case "+": return new MathText("+", MathStyle.Operator);
                case "-": return new MathText(Minus, MathStyle.Operator);
                case "*":
                    return b.Spelling switch
                    {
                        "times" => new MathText("×", MathStyle.Operator),
                        "dot" => new MathText("·", MathStyle.Operator),
                        _ => new MathText(ThinSpace, MathStyle.Normal),
                    };
                case "<": return new MathText("<", MathStyle.Operator);
                case "<=": return new MathText("≤", MathStyle.Operator);
                case ">": return new MathText(">", MathStyle.Operator);
                case ">=": return new MathText("≥", MathStyle.Operator);
                case "=": return new MathText("=", MathStyle.Operator);
                case "!=": return new MathText("≠", MathStyle.Operator);
                case "and": return new MathText("∧", MathStyle.Operator);
                case "or": return new MathText("∨", MathStyle.Operator);
                default: return new MathText(b.Op, MathStyle.Operator);
            }
        }

        // ----- calls, big operators, cases -----

        private MathNode Call(CallNode c)
        {
            var args = c.Args;
            switch (c.Name)
            {
                case "sqrt" when args.Count == 1:
                    return new MathRadical(Build(args[0]), null);
                case "root" when args.Count == 2:
                    return new MathRadical(Build(args[1]), Build(args[0]));
                case "abs" when args.Count == 1:
                    return new MathBracket("|", "|", Build(args[0]));
                case "floor" when args.Count == 1:
                    return new MathBracket("⌊", "⌋", Build(args[0]));
                case "ceil" when args.Count == 1:
                    return new MathBracket("⌈", "⌉", Build(args[0]));
            }

            var built = new List<MathNode>(args.Count);
            foreach (var arg in args) built.Add(Build(arg));
            var inner = built.Count == 0 ? new MathText(string.Empty, MathStyle.Normal) : Join(built);
            return Row(new List<MathNode>
            {
                new MathText(c.Name, MathStyle.Operator),
                new MathBracket("(", ")", inner),
            });
        }

        private MathNode BigOperator(BigOperatorNode big)
        {
            var symbol = big.Name == "product" ? "∏" : "∑";
            var below = Row(new List<MathNode>
            {
                new MathText(big.IndexVariable, MathStyle.Italic),
                new MathText("=", MathStyle.Operator),
                Build(big.From),
            });
            return new MathBigOperator(symbol, below, Build(big.To), Child(big.Body, PrecMultiply));
        }

        private MathNode Cases(CasesNode cases)
        {
            var rows = new List<(MathNode Value, MathNode? Condition)>(cases.Branches.Count);
            foreach (var (value, condition) in cases.Branches)
            {
                MathNode cond = condition is null
                    ? new MathText("otherwise", MathStyle.Upright)
                    : Row(new List<MathNode>
                    {
                        new MathText("if", MathStyle.Upright),
                        new MathText(ThinSpace, MathStyle.Normal),
                        Build(condition),
                    });
                rows.Add((Build(value), cond));
            }
            return new MathCases(rows);
        }

        // ----- references -----

        private MathNode Reference(ReferencePath path)
        {
            var hue = HueOf(path.Kind);
            if (_substitute)
                return new MathText(_symbols?.ValueTextFor(path) ?? "?", MathStyle.Upright, hue);

            var baseNode = BaseSymbol(path, hue);
            if (path.Kind != ReferenceKind.Input || path.Property is null) return baseNode;

            var prop = path.Property;
            switch (prop)
            {
                case "average":
                case "mean":
                    return new MathOverline(baseNode);
                case "sd":
                    return new MathScripts(new MathText("σ", MathStyle.Italic, hue), baseNode, null);
                case "cov":
                    return new MathScripts(new MathText("CV", MathStyle.Upright, hue), baseNode, null);
                case "count":
                    return new MathScripts(new MathText("n", MathStyle.Italic, hue), baseNode, null);
                case "target":
                    return new MathScripts(baseNode, null, new MathText("set", MathStyle.Upright, hue));
                case "max":
                case "min":
                case "sum":
                case "median":
                case "range":
                case "first":
                case "last":
                case "worst":
                    return Row(new List<MathNode>
                    {
                        new MathText(prop, MathStyle.Operator, hue),
                        new MathBracket("(", ")", baseNode),
                    });
                case "i":
                    return new MathScripts(baseNode, new MathText("i", MathStyle.Italic, hue), null);
                default:
                    var isIndex = prop.All(char.IsDigit);
                    return new MathScripts(baseNode,
                        new MathText(prop, isIndex ? MathStyle.Normal : MathStyle.Upright, hue), null);
            }
        }

        private MathNode BaseSymbol(ReferencePath path, MathHue hue)
        {
            var fallback = new MathText(path.Id, MathStyle.Upright, hue);
            string? symbol;
            try
            {
                symbol = _symbols?.SymbolFor(path);
            }
            catch (Exception)
            {
                return fallback;
            }
            if (string.IsNullOrWhiteSpace(symbol)) return fallback;

            try
            {
                var parsed = FormulaParser.Parse(symbol);
                if (!parsed.Ok || parsed.Node is null) return fallback;
                // References inside a Symbol field are not expanded again.
                var built = new Builder(FormulaLexer.Normalize(symbol), null, false).Build(parsed.Node);
                return WithHue(built, hue);
            }
            catch (Exception)
            {
                return fallback;
            }
        }
    }
}
