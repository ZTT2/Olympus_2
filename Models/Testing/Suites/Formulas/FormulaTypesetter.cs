using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>
/// The parts of a <c>{path}</c> variable as the typesetter hands them to <see cref="IFormulaSymbols"/>. Input:
/// <c>Id</c> is the input id and <c>Property</c> the optional property. Test: <c>Id</c> is the test id and
/// <c>Property</c> is <c>"result"</c>. Unit: <c>Id</c> is the unit attribute key. Const: <c>Id</c> is the constant.
/// </summary>
public sealed record ReferencePath(VariableKind Kind, string Id, string? Property);

/// <summary>
/// Supplies the Typst source of a reference's Symbol field and the text of its value for shown work.
/// For a unit attribute, <see cref="SymbolFor"/> supplies the attribute's field label, which is printed as written.
/// </summary>
public interface IFormulaSymbols
{
    /// <summary>The Symbol field (Typst source, e.g. <c>"kVp"_80</c>) for a reference, or null.</summary>
    string? SymbolFor(ReferencePath path);

    /// <summary>The value to show in place of the reference when substituting values, or null.</summary>
    string? ValueTextFor(ReferencePath path);
}

/// <summary>Turns a parsed formula (<see cref="Expr"/>) into a <see cref="MathNode"/> layout tree (guide §2.5, §3).</summary>
public static class FormulaTypesetter
{
    private const string ThinSpace = " ";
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
    public static MathNode Typeset(Expr root, IFormulaSymbols? symbols = null, bool substituteValues = false)
    {
        ArgumentNullException.ThrowIfNull(root);
        return new Builder(null, symbols, substituteValues).Build(root);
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
            if (!parsed.Ok || parsed.Root is null) return Raw(source);
            return new Builder(source, symbols, substituteValues).Build(parsed.Root);
        }
        catch (Exception)
        {
            return Raw(source);
        }
    }

    private static MathNode Raw(string source) => new MathText(source, MathStyle.Upright, MathHue.Error);

    private static MathHue HueOf(VariableKind kind) => kind switch
    {
        VariableKind.Input or VariableKind.Data or VariableKind.Row => MathHue.Input,
        VariableKind.Test or VariableKind.Fleet => MathHue.Test,
        VariableKind.Unit or VariableKind.Component or VariableKind.Hybrid => MathHue.Unit,
        VariableKind.Const => MathHue.Const,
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

    private static Expr UnwrapRound(Expr e) => e is GroupExpr { Bracket: BracketKind.Round } g ? g.Inner : e;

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

    private static MathNode GreekOrName(string name)
    {
        if (GreekLetters.TryGetValue(name, out var letter)) return new MathText(letter, MathStyle.Italic);
        return new MathText(name, name.Length == 1 ? MathStyle.Italic : MathStyle.Upright);
    }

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

        public MathNode Build(Expr node)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
            switch (node)
            {
                case NumberExpr n:
                    return new MathText(NumberText(n), MathStyle.Normal);
                case StringExpr s:
                    return new MathText(s.Value, MathStyle.Upright);
                case SymbolExpr sym:
                    return GreekOrName(sym.Name);
                case BoundIndexExpr bi:
                    return new MathText(bi.Name, MathStyle.Italic);
                case ReadingCountExpr:
                    return new MathText("n", MathStyle.Italic);
                case VariableExpr v:
                    return Variable(v);
                case GroupExpr g:
                    return g.Bracket == BracketKind.Square
                        ? new MathBracket("[", "]", Build(g.Inner))
                        : new MathBracket("(", ")", Build(g.Inner));
                case UnaryExpr u:
                    return Unary(u);
                case BinaryExpr b:
                    return Binary(b);
                case CallExpr c:
                    return Call(c);
                case SubscriptExpr sc:
                    return new MathScripts(Child(sc.Base, PrecPowerBase), Build(UnwrapRound(sc.Subscript)), null);
                case BigOperatorExpr big:
                    return BigOperator(big);
                case CasesExpr cases:
                    return Cases(cases);
                default:
                    return new MathText("?", MathStyle.Upright, MathHue.Error);
            }
        }

        private string NumberText(NumberExpr n)
        {
            if (_source is not null && n.Start >= 0 && n.Length > 0 && n.Start + n.Length <= _source.Length)
            {
                var text = _source.Substring(n.Start, n.Length).Trim();
                if (text.Length > 0 && (char.IsDigit(text[0]) || text[0] == '.')) return text;
            }
            return n.Value.ToString("R", CultureInfo.InvariantCulture);
        }

        // ----- brackets and precedence -----

        private static int Prec(Expr node) => node switch
        {
            BinaryExpr b => b.Op switch
            {
                "or" => PrecOr,
                "and" => PrecAnd,
                "+" or "-" => PrecAdd,
                "*" => PrecMultiply,
                "^" => PrecPower,
                "/" => PrecFraction,
                _ => PrecCompare,
            },
            UnaryExpr u => u.Op == "not" ? PrecNot : PrecNegate,
            BigOperatorExpr => PrecNegate,
            _ => PrecAtom,
        };

        private MathNode Child(Expr node, int minPrec)
        {
            var built = Build(node);
            return Prec(node) < minPrec ? new MathBracket("(", ")", built) : built;
        }

        private static bool IsNegation(Expr node) => node is UnaryExpr { Op: "-" };

        // ----- unary and binary operators -----

        private MathNode Unary(UnaryExpr u)
        {
            switch (u.Op)
            {
                case "-":
                    return Row(new List<MathNode>
                    {
                        new MathText(Minus, MathStyle.Operator),
                        Child(u.Operand, PrecNegate + 1),
                    });
                case "+":
                    return Row(new List<MathNode>
                    {
                        new MathText("+", MathStyle.Operator),
                        Child(u.Operand, PrecNegate + 1),
                    });
                default:
                    return Row(new List<MathNode>
                    {
                        new MathText("¬", MathStyle.Operator),
                        Child(u.Operand, PrecNot),
                    });
            }
        }

        private MathNode Binary(BinaryExpr b)
        {
            switch (b.Op)
            {
                case "/":
                    return new MathFraction(Build(UnwrapRound(b.Left)), Build(UnwrapRound(b.Right)));
                case "^":
                    var exponent = Build(UnwrapRound(b.Right));
                    // x_1^2 is one base with both scripts.
                    if (b.Left is SubscriptExpr sub)
                        return new MathScripts(Child(sub.Base, PrecPowerBase), Build(UnwrapRound(sub.Subscript)), exponent);
                    return new MathScripts(Child(b.Left, PrecPowerBase), null, exponent);
                default:
                    return Chain(b);
            }
        }

        // Left-associative operators of one precedence level become one flat row, built iteratively
        // so a very long "1 + 1 + …" cannot overflow the stack.
        private MathNode Chain(BinaryExpr top)
        {
            var level = Prec(top);
            var spine = new List<BinaryExpr>();
            Expr current = top;
            while (current is BinaryExpr b && b.Op != "/" && b.Op != "^" && Prec(b) == level)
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
                var right = IsNegation(b.Right)
                    ? new MathBracket("(", ")", Build(b.Right))
                    : Child(b.Right, level + 1);
                items.Add(right);
            }
            return Row(items);
        }

        private static MathNode OperatorText(BinaryExpr b)
        {
            switch (b.Op)
            {
                case "+": return new MathText("+", MathStyle.Operator);
                case "-": return new MathText(Minus, MathStyle.Operator);
                case "*":
                    return b.Spelling switch
                    {
                        MultiplySpelling.Times => new MathText("×", MathStyle.Operator),
                        MultiplySpelling.Dot => new MathText("·", MathStyle.Operator),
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

        private MathNode Call(CallExpr c)
        {
            var args = c.Args;
            switch (c.Name)
            {
                case "sqrt" when args.Count == 1:
                    return new MathRadical(Build(args[0]), null);
                case "root" when args.Count == 2:
                    return new MathRadical(Build(args[1]), Build(args[0]));
                case "frac" when args.Count == 2:
                    return new MathFraction(Build(UnwrapRound(args[0])), Build(UnwrapRound(args[1])));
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

        private MathNode BigOperator(BigOperatorExpr big)
        {
            var symbol = big.Kind == BigOperatorKind.Product ? "∏" : "∑";
            var below = Row(new List<MathNode>
            {
                new MathText(big.IndexName, MathStyle.Italic),
                new MathText("=", MathStyle.Operator),
                Build(UnwrapRound(big.Lower)),
            });
            return new MathBigOperator(symbol, below, Build(UnwrapRound(big.Upper)), Child(big.Body, PrecMultiply));
        }

        private MathNode Cases(CasesExpr cases)
        {
            var rows = new List<(MathNode Value, MathNode? Condition)>(cases.Branches.Count);
            foreach (var branch in cases.Branches)
            {
                MathNode cond = branch.Condition is null
                    ? new MathText("otherwise", MathStyle.Upright)
                    : Row(new List<MathNode>
                    {
                        new MathText("if", MathStyle.Upright),
                        new MathText(ThinSpace, MathStyle.Normal),
                        Build(branch.Condition),
                    });
                rows.Add((Build(branch.Value), cond));
            }
            return new MathCases(rows);
        }

        // ----- variables -----

        private MathNode Variable(VariableExpr v)
        {
            if (v.Kind == VariableKind.Unknown)
                return new MathText(v.Raw, MathStyle.Upright, MathHue.Error);

            var path = new ReferencePath(v.Kind, v.Name, v.Property);
            var hue = HueOf(v.Kind);
            if (_substitute)
                return new MathText(SafeValueText(path) ?? "?", MathStyle.Upright, hue);

            if (v.Kind == VariableKind.Fleet)
                return new MathText($"fleet {v.Property} ({v.Name})", MathStyle.Upright, hue);

            if (v.Kind is VariableKind.Component or VariableKind.Hybrid)
                return new MathText(SafeSymbol(path) is { } named && !string.IsNullOrWhiteSpace(named) ? named
                    : $"{v.Property ?? ForEachKinds.HybridPrefix} {v.Name}", MathStyle.Upright, hue);

            if (v.Kind == VariableKind.Unit)
                return new MathText(SafeSymbol(path) is { } label && !string.IsNullOrWhiteSpace(label) ? label : v.Name,
                    MathStyle.Upright, hue);

            var baseNode = v.Kind is VariableKind.Data or VariableKind.Row && string.IsNullOrWhiteSpace(SafeSymbol(path))
                ? new MathText(v.Name.Split('.')[^1],MathStyle.Upright,hue) : BaseSymbol(path, hue);
            if (v.Kind is not (VariableKind.Input or VariableKind.Data or VariableKind.Row) || v.Property is null) return baseNode;

            var prop = v.Property;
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
                default:
                    // A reading number (.1) or the index of an enclosing big operator (.i).
                    var style = prop.All(char.IsDigit) ? MathStyle.Normal
                        : prop.Length == 1 ? MathStyle.Italic : MathStyle.Upright;
                    return new MathScripts(baseNode, new MathText(prop, style, hue), null);
            }
        }

        private string? SafeSymbol(ReferencePath path)
        {
            try { return _symbols?.SymbolFor(path); }
            catch (Exception) { return null; }
        }

        private string? SafeValueText(ReferencePath path)
        {
            try { return _symbols?.ValueTextFor(path); }
            catch (Exception) { return null; }
        }

        private MathNode BaseSymbol(ReferencePath path, MathHue hue)
        {
            var fallback = new MathText(path.Id, MathStyle.Upright, hue);
            var symbol = SafeSymbol(path);
            if (string.IsNullOrWhiteSpace(symbol)) return fallback;

            var read = SymbolReader.Read(symbol);
            return read is null ? fallback : WithHue(read, hue);
        }
    }

    /// <summary>
    /// Reads the Typst math text of a Symbol field (<c>mu_0</c>, <c>"kVp"_80</c>, <c>mu/rho</c>, <c>V_1</c>). The suite
    /// parser reports bare non-Greek letters as F101, so symbols have their own small reader: words, quoted text,
    /// numbers, <c>_</c> and <c>^</c> scripts, <c>/</c> fractions, brackets and operator signs. Null when the text
    /// does not read.
    /// </summary>
    private sealed class SymbolReader
    {
        private const int MaxDepth = 40;

        private readonly string _text;
        private int _pos;
        private int _depth;

        private SymbolReader(string text) => _text = text;

        public static MathNode? Read(string text)
        {
            try
            {
                var reader = new SymbolReader(text);
                var node = reader.Sequence(null);
                reader.SkipSpace();
                return node is not null && reader._pos == text.Length ? node : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private void SkipSpace()
        {
            while (_pos < _text.Length && char.IsWhiteSpace(_text[_pos])) _pos++;
        }

        private char Peek()
        {
            SkipSpace();
            return _pos < _text.Length ? _text[_pos] : '\0';
        }

        // A run of terms up to the closing bracket (or the end of the text).
        private MathNode? Sequence(char? closer)
        {
            if (++_depth > MaxDepth) return null;
            var items = new List<MathNode>();
            while (true)
            {
                var c = Peek();
                if (c == '\0' || (closer is not null && c == closer)) break;
                if (c == ')' || c == ']') return null;

                var term = Term();
                if (term is null) return null;
                items.Add(term);
            }
            _depth--;
            if (items.Count == 0) return null;
            return items.Count == 1 ? items[0] : new MathRow(items);
        }

        // An atom with its scripts, optionally divided by a second one.
        private MathNode? Term()
        {
            var first = Scripted();
            if (first is null) return null;
            if (Peek() != '/') return first;

            _pos++;
            var denominator = Scripted();
            return denominator is null
                ? null
                : new MathFraction(UnwrapRound(first), UnwrapRound(denominator));
        }

        private static MathNode UnwrapRound(MathNode node) =>
            node is MathBracket { Open: "(", Close: ")" } b ? b.Inner : node;

        private MathNode? Scripted()
        {
            var node = Atom();
            if (node is null) return null;
            MathNode? sub = null, sup = null;
            while (true)
            {
                var c = Peek();
                if (c != '_' && c != '^') break;
                _pos++;
                var script = ScriptAtom();
                if (script is null) return null;
                if (c == '_') sub = script; else sup = script;
            }
            return sub is null && sup is null ? node : new MathScripts(node, sub, sup);
        }

        private MathNode? ScriptAtom()
        {
            var atom = Atom();
            return atom is null ? null : UnwrapRound(atom);
        }

        private MathNode? Atom()
        {
            var c = Peek();
            if (c == '\0') return null;

            if (c == '"')
            {
                var end = _text.IndexOf('"', _pos + 1);
                if (end < 0) return null;
                var value = _text.Substring(_pos + 1, end - _pos - 1);
                _pos = end + 1;
                return new MathText(value, MathStyle.Upright);
            }

            if (char.IsDigit(c) || c == '.')
            {
                var start = _pos;
                while (_pos < _text.Length && (char.IsDigit(_text[_pos]) || _text[_pos] == '.')) _pos++;
                return new MathText(_text.Substring(start, _pos - start), MathStyle.Normal);
            }

            if (char.IsLetter(c))
            {
                var start = _pos;
                while (_pos < _text.Length && char.IsLetter(_text[_pos])) _pos++;
                var word = _text.Substring(start, _pos - start);
                return word switch
                {
                    "times" => new MathText("×", MathStyle.Operator),
                    "dot" => new MathText("·", MathStyle.Operator),
                    _ => GreekOrName(word),
                };
            }

            if (c == '(' || c == '[')
            {
                var close = c == '(' ? ')' : ']';
                _pos++;
                var inner = Sequence(close);
                if (inner is null || Peek() != close) return null;
                _pos++;
                return new MathBracket(c.ToString(), close.ToString(), inner);
            }

            if ("+-=<>*,".IndexOf(c) >= 0)
            {
                _pos++;
                var text = c switch
                {
                    '-' => Minus,
                    '*' => "·",
                    ',' => ", ",
                    _ => c.ToString(),
                };
                return new MathText(text, c == ',' ? MathStyle.Normal : MathStyle.Operator);
            }

            return null;
        }
    }
}
