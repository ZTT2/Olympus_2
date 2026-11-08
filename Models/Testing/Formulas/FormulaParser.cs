using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>
/// Recursive-descent parser for the formula language (docs/formula-language.md). Purely syntactic:
/// unknown words, properties and functions are left to the validator. Stops at the first error and
/// never throws; positions refer to <see cref="FormulaLexer.Normalize"/>d source.
/// </summary>
/// <remarks>
/// Precedence, lowest first: <c>or</c>, <c>and</c>, <c>not</c>, comparison (not chainable),
/// <c>+ -</c>, <c>* / times dot</c> and juxtaposition, unary <c>-</c>, <c>^</c> (right-associative),
/// postfix <c>_</c>, primary.
/// </remarks>
public static class FormulaParser
{
    /// <summary>Deepest nesting of groups, calls, negations and powers before parsing gives up.</summary>
    public const int MaxDepth = 64;

    // Words that are operators, never values.
    private static readonly HashSet<string> OperatorWords = new(StringComparer.Ordinal)
    {
        "times", "dot", "and", "or", "not", "lt", "lt.eq", "gt", "gt.eq", "eq", "eq.not",
    };

    // Function names (guide §3 and §3.1); "sqrt 2" on one of these is a "needs parentheses" error.
    private static readonly HashSet<string> FunctionNames = new(StringComparer.Ordinal)
    {
        "sqrt", "root", "abs", "floor", "ceil", "round", "exp", "ln", "log",
        "max", "min", "avg", "sd", "median", "count", "percenterror", "deviation", "cov",
        "linearity", "worst", "interpolate", "halfvalue", "linfit",
    };

    /// <summary>Parses <paramref name="source"/> into a tree, or returns the first error.</summary>
    public static ParseResult Parse(string source)
    {
        var normalized = FormulaLexer.Normalize(source ?? string.Empty);
        var tokens = new List<FormulaToken>();
        foreach (var token in FormulaLexer.Tokenize(normalized))
        {
            if (token.Kind is TokenKind.Whitespace or TokenKind.Comment) continue;
            if (token.Kind == TokenKind.Error) return Failed(LexerError(token));
            tokens.Add(token);
        }

        if (tokens.Count == 0) return Failed(new FormulaError(0, 0, "The formula is empty"));

        try
        {
            var node = new Parser(tokens, normalized).ParseFormula();
            return new ParseResult(node, Array.Empty<FormulaError>());
        }
        catch (ParseFailure failure)
        {
            return Failed(failure.Error);
        }
    }

    private static ParseResult Failed(FormulaError error) => new(null, new[] { error });

    private static FormulaError LexerError(FormulaToken token)
    {
        if (token.Text == "#")
            return new FormulaError(token.Start, token.Length, "\"#\" code mode is not supported");
        return new FormulaError(token.Start, token.Length, token.Message ?? "Unexpected character");
    }

    // Carries the first error out of the recursion; caught in Parse, never escapes.
    private sealed class ParseFailure : Exception
    {
        public ParseFailure(FormulaError error) : base(error.Message) => Error = error;
        public FormulaError Error { get; }
    }

    private sealed class Parser
    {
        private readonly List<FormulaToken> _tokens;
        private readonly string _source;
        private int _pos;
        private int _depth;

        public Parser(List<FormulaToken> tokens, string source)
        {
            _tokens = tokens;
            _source = source;
        }

        public FormulaNode ParseFormula()
        {
            var node = ParseExpression();
            var extra = Peek();
            if (extra is not null) throw Unexpected(extra);
            return node;
        }

        // ---- token helpers ----

        private FormulaToken? Peek(int offset = 0) =>
            _pos + offset < _tokens.Count ? _tokens[_pos + offset] : null;

        private FormulaToken Next() => _tokens[_pos++];

        private bool IsSymbol(string text, int offset = 0)
        {
            var t = Peek(offset);
            return t is { Kind: TokenKind.Symbol } && t.Text == text;
        }

        private bool IsWord(string text)
        {
            var t = Peek();
            return t is { Kind: TokenKind.Word } && t.Text == text;
        }

        private static int End(FormulaNode node) => node.Start + node.Length;

        private static int End(FormulaToken token) => token.Start + token.Length;

        private static ParseFailure Error(int start, int length, string message, string? replacement = null) =>
            new(new FormulaError(start, length, message, null, replacement));

        private ParseFailure ErrorAt(FormulaToken? token, string message) =>
            token is null ? Error(_source.Length, 0, message) : Error(token.Start, token.Length, message);

        private static ParseFailure Unexpected(FormulaToken token) =>
            token.Kind == TokenKind.String
                ? Error(token.Start, token.Length, $"Unexpected text \"{token.Text}\"")
                : Error(token.Start, token.Length, $"Unexpected \"{token.Text}\"");

        private void Enter(FormulaToken? at)
        {
            if (++_depth > MaxDepth) throw ErrorAt(at, "Formula is nested too deeply");
        }

        private static BinaryNode Binary(string op, string spelling, FormulaNode left, FormulaNode right) =>
            new(op, spelling, left, right, left.Start, End(right) - left.Start);

        // ---- precedence levels ----

        private FormulaNode ParseExpression() => ParseOr();

        private FormulaNode ParseOr()
        {
            var left = ParseAnd();
            while (IsWord("or"))
            {
                var op = Next();
                var right = ParseAnd();
                left = Binary("or", op.Text, left, right);
            }
            return left;
        }

        private FormulaNode ParseAnd()
        {
            var left = ParseNot();
            while (IsWord("and"))
            {
                var op = Next();
                var right = ParseNot();
                left = Binary("and", op.Text, left, right);
            }
            return left;
        }

        private FormulaNode ParseNot()
        {
            if (!IsWord("not")) return ParseComparison();
            var op = Next();
            Enter(op);
            var operand = ParseNot();
            _depth--;
            return new UnaryNode("not", operand, op.Start, End(operand) - op.Start);
        }

        private FormulaNode ParseComparison()
        {
            var left = ParseAdditive();
            var opToken = Peek();
            var op = ComparisonOp(opToken);
            if (opToken is null || op is null) return left;
            Next();
            var right = ParseAdditive();
            var next = Peek();
            if (next is not null && ComparisonOp(next) is not null)
                throw Error(next.Start, next.Length,
                    "Comparisons can't be chained — join them with \"and\": {a} < {b} and {b} < {c}");
            return Binary(op, opToken.Text, left, right);
        }

        private static string? ComparisonOp(FormulaToken? t)
        {
            if (t is null) return null;
            if (t.Kind == TokenKind.Symbol)
                return (t.Text is "<" or "<=" or ">" or ">=" or "=" or "!=") ? t.Text : null;
            if (t.Kind != TokenKind.Word) return null;
            return t.Text switch
            {
                "lt" => "<",
                "lt.eq" => "<=",
                "gt" => ">",
                "gt.eq" => ">=",
                "eq" => "=",
                "eq.not" => "!=",
                _ => null,
            };
        }

        private FormulaNode ParseAdditive()
        {
            var left = ParseMultiplicative();
            while (IsSymbol("+") || IsSymbol("-"))
            {
                var op = Next();
                var right = ParseMultiplicative();
                left = Binary(op.Text, op.Text, left, right);
            }
            return left;
        }

        // "* / times dot" and juxtaposition ("2 {x}"). A string never juxtaposes.
        private FormulaNode ParseMultiplicative()
        {
            var left = ParseUnary();
            while (true)
            {
                var t = Peek();
                if (t is null) return left;
                if (t.Kind == TokenKind.Symbol && t.Text is "*" or "/")
                {
                    Next();
                    left = Binary(t.Text, t.Text, left, ParseUnary());
                }
                else if (t.Kind == TokenKind.Word && t.Text is "times" or "dot")
                {
                    Next();
                    left = Binary("*", t.Text, left, ParseUnary());
                }
                else if (left is not StringNode && StartsJuxtaposedFactor(t))
                {
                    left = Binary("*", "", left, ParseUnary());
                }
                else
                {
                    return left;
                }
            }
        }

        private static bool StartsJuxtaposedFactor(FormulaToken t) => t.Kind switch
        {
            TokenKind.Number or TokenKind.Reference => true,
            TokenKind.Symbol => t.Text is "(" or "[",
            TokenKind.Word => !OperatorWords.Contains(t.Text),
            _ => false,
        };

        private FormulaNode ParseUnary()
        {
            var start = Peek();
            Enter(start);
            FormulaNode node;
            if (start is { Kind: TokenKind.Symbol, Text: "-" })
            {
                Next();
                var operand = ParseUnary();
                node = new UnaryNode("-", operand, start.Start, End(operand) - start.Start);
            }
            else
            {
                node = ParsePower();
            }
            _depth--;
            return node;
        }

        // Right-associative: the exponent is parsed at the unary level ("10^-3", "2^3^2").
        private FormulaNode ParsePower()
        {
            var b = ParsePostfix();
            if (!IsSymbol("^")) return b;
            Next();
            var exponent = ParseUnary();
            return Binary("^", "^", b, exponent);
        }

        // "x_1", "linfit(…)_2"; a "^" right after a subscript becomes that script's Sup.
        private FormulaNode ParsePostfix()
        {
            var node = ParsePrimary();
            while (true)
            {
                if (IsSymbol("_"))
                {
                    Next();
                    var sub = ParsePrimary();
                    node = new ScriptNode(node, sub, null, node.Start, End(sub) - node.Start);
                }
                else if (IsSymbol("^") && node is ScriptNode { Sup: null } script)
                {
                    Next();
                    var sup = ParseUnary();
                    node = script with { Sup = sup, Length = End(sup) - script.Start };
                }
                else
                {
                    return node;
                }
            }
        }

        private FormulaNode ParsePrimary()
        {
            var t = Peek();
            if (t is null) throw Error(_source.Length, 0, "Expected a value");
            switch (t.Kind)
            {
                case TokenKind.Number:
                    Next();
                    if (!double.TryParse(t.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                        || !double.IsFinite(value))
                        throw Error(t.Start, t.Length, $"The number {t.Text} is too large");
                    return new NumberNode(value, t.Start, t.Length);

                case TokenKind.String:
                    Next();
                    return new StringNode(t.Text, t.Start, t.Length);

                case TokenKind.Reference:
                    Next();
                    var path = ReferencePath.Parse(t, out var referenceError);
                    if (path is null)
                        throw new ParseFailure(referenceError ?? new FormulaError(t.Start, t.Length, "Invalid reference"));
                    return new ReferenceNode(path, t.Start, t.Length);

                case TokenKind.Word:
                    if (OperatorWords.Contains(t.Text))
                        throw Error(t.Start, t.Length, $"Expected a value before \"{t.Text}\"");
                    return ParseWord();

                case TokenKind.Symbol when t.Text == "(":
                    return ParseGroup(")", "Missing closing parenthesis");

                case TokenKind.Symbol when t.Text == "[":
                    return ParseGroup("]", "Missing closing bracket");

                default:
                    throw Error(t.Start, t.Length, $"Expected a value before \"{t.Text}\"");
            }
        }

        // "(…)" or "[…]": the inner node, widened to span the brackets.
        private FormulaNode ParseGroup(string closer, string missingMessage)
        {
            var open = Next();
            var inner = ParseExpression();
            var close = ExpectClose(open, closer, missingMessage);
            return inner with { Start = open.Start, Length = End(close) - open.Start };
        }

        private FormulaToken ExpectClose(FormulaToken open, string closer, string missingMessage)
        {
            var t = Peek();
            if (t is { Kind: TokenKind.Symbol } && t.Text == closer) return Next();
            if (t is null) throw Error(open.Start, open.Length, missingMessage);
            throw Unexpected(t);
        }

        private FormulaNode ParseWord()
        {
            var word = Next();
            var name = word.Text;
            if (name is "sum" or "product") return ParseBigOperator(word);

            var next = Peek();
            var callFollows = next is { Kind: TokenKind.Symbol } && next.Text == "(";
            if (name == "cases")
            {
                if (callFollows) return ParseCases(word);
                throw Error(word.Start, word.Length,
                    "\"cases\" needs parentheses: cases(a \"if\" c, b \"otherwise\")");
            }
            if (callFollows) return ParseCall(word);

            if (next is { Kind: TokenKind.Number or TokenKind.Reference } && FunctionNames.Contains(name))
            {
                var replacement = $"{name}({_source.Substring(next.Start, next.Length)})";
                throw Error(word.Start, End(next) - word.Start, $"\"{name}\" needs parentheses: {replacement}",
                    replacement);
            }
            return new SymbolNode(name, word.Start, word.Length);
        }

        private FormulaNode ParseCall(FormulaToken word)
        {
            var open = Next();
            var args = new List<FormulaNode>();
            if (!IsSymbol(")"))
            {
                args.Add(ParseExpression());
                while (IsSymbol(","))
                {
                    Next();
                    args.Add(ParseExpression());
                }
            }
            var close = ExpectClose(open, ")", "Missing closing parenthesis");
            return new CallNode(word.Text, args, word.Start, End(close) - word.Start);
        }

        // cases(value "if" condition, …, value "otherwise")
        private FormulaNode ParseCases(FormulaToken word)
        {
            var open = Next();
            if (IsSymbol(")"))
            {
                var empty = Next();
                throw Error(word.Start, End(empty) - word.Start, "\"cases\" needs at least one branch");
            }

            var branches = new List<(FormulaNode Value, FormulaNode? Condition)>();
            while (true)
            {
                var value = ParseExpression();
                var label = Peek();
                if (label is not { Kind: TokenKind.String })
                    throw Error(value.Start, value.Length,
                        "Each branch of cases needs \"if\" and a condition, or \"otherwise\"");
                Next();
                FormulaNode? condition;
                switch (label.Text.Trim())
                {
                    case "if":
                        condition = ParseExpression();
                        break;
                    case "otherwise":
                        condition = null;
                        break;
                    default:
                        throw Error(label.Start, label.Length,
                            $"Expected \"if\" or \"otherwise\" here, not \"{label.Text}\"");
                }
                branches.Add((value, condition));
                if (!IsSymbol(",")) break;
                Next();
            }
            var close = ExpectClose(open, ")", "Missing closing parenthesis");
            return new CasesNode(branches, word.Start, End(close) - word.Start);
        }

        // sum_(i=1)^(upper) body — body is one multiplicative-level term.
        private FormulaNode ParseBigOperator(FormulaToken word)
        {
            Enter(word);
            var name = word.Text;
            var usage = $"\"{name}\" needs limits: {name}_(i=1)^(n) …";
            if (!IsSymbol("_") || !IsSymbol("(", 1)) throw Error(word.Start, word.Length, usage);
            Next();
            var open = Next();

            var index = Peek();
            if (index is not { Kind: TokenKind.Word } || OperatorWords.Contains(index.Text) || !IsSymbol("=", 1))
                throw ErrorAt(index, $"Name the index and its start value: {name}_(i=1)^(n) …");
            Next();
            Next();

            var from = ParseExpression();
            ExpectClose(open, ")", "Missing closing parenthesis");

            if (!IsSymbol("^")) throw ErrorAt(Peek() ?? word, $"\"{name}\" needs an upper limit: {name}_(i=1)^(n) …");
            Next();
            var to = ParsePrimary();
            var body = ParseMultiplicative();
            _depth--;
            return new BigOperatorNode(name, index.Text, from, to, body, word.Start, End(body) - word.Start);
        }
    }
}
