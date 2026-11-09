using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace Olympus_2.Models.Testing.Suites.Formulas;

/// <summary>The outcome of parsing: a tree, or the problems that stopped it.</summary>
public sealed class ParseResult
{
    public ParseResult(Expr? root, IReadOnlyList<FormulaError> errors)
    {
        Root = root;
        Errors = errors;
    }

    /// <summary>Null when <see cref="Errors"/> is not empty.</summary>
    public Expr? Root { get; }

    public IReadOnlyList<FormulaError> Errors { get; }
    public bool Ok => Errors.Count == 0 && Root is not null;
}

/// <summary>
/// Recursive-descent parser for the grammar of spec §4.1. Total: it never throws to the caller, never loops and
/// stops at the first problem (lexer problems are all reported). Nesting is limited so deep input can't overflow.
/// </summary>
public static class FormulaParser
{
    private const int MaxDepth = 100;
    private static readonly Regex Name = new("^[A-Za-z][A-Za-z0-9]*$", RegexOptions.Compiled);

    public static ParseResult Parse(string? text)
    {
        var lexed = FormulaLexer.Tokenize(text);
        if (lexed.Errors.Count > 0) return new ParseResult(null, lexed.Errors);
        try
        {
            var parser = new Parser(lexed.Tokens);
            var root = parser.ParseFormula();
            parser.ExpectEnd();
            return new ParseResult(root, Array.Empty<FormulaError>());
        }
        catch (ParseAbort abort)
        {
            return new ParseResult(null, new[] { abort.Error });
        }
    }

    private sealed class ParseAbort : Exception
    {
        public ParseAbort(FormulaError error) : base(error.Message) => Error = error;

        public FormulaError Error { get; }
    }

    private sealed class Parser
    {
        private readonly IReadOnlyList<Token> _tokens;
        private int _pos;
        private int _depth;

        public Parser(IReadOnlyList<Token> tokens) => _tokens = tokens;

        private Token Current => _tokens[_pos];
        private Token Peek(int offset) => _tokens[Math.Min(_pos + offset, _tokens.Count - 1)];

        private void Advance()
        {
            if (_pos < _tokens.Count - 1) _pos++;
        }

        private ParseAbort Unexpected(Token token, string? hint = null)
        {
            if (token.Kind == TokenKind.End)
                return new ParseAbort(new FormulaError("F101", $"Unexpected end of the formula at {FormulaError.Number(token.Start + 1)}", token.Start, 0));
            var suffix = hint is null ? string.Empty : " — " + hint;
            return new ParseAbort(new FormulaError("F101", $"Unexpected \"{Display(token)}\" at {FormulaError.Number(token.Start + 1)}{suffix}", token.Start, token.Length));
        }

        private static string Display(Token token) => token.Kind == TokenKind.Variable ? "{" + token.Text + "}" : token.Text;

        public void ExpectEnd()
        {
            if (Current.Kind != TokenKind.End) throw Unexpected(Current);
        }

        private void Enter()
        {
            if (++_depth > MaxDepth)
                throw new ParseAbort(new FormulaError("F101", $"The formula is nested too deeply at {FormulaError.Number(Current.Start + 1)}", Current.Start, Current.Length));
        }

        private static bool IsWord(Token t, string word) => t.Kind == TokenKind.Word && t.Text == word;

        public Expr ParseFormula() => ParseOr();

        private Expr ParseOr()
        {
            var left = ParseAnd();
            while (IsWord(Current, "or"))
            {
                Advance();
                var right = ParseAnd();
                left = new BinaryExpr("or", left, right, left.Start, End(right) - left.Start);
            }

            return left;
        }

        private Expr ParseAnd()
        {
            var left = ParseNot();
            while (IsWord(Current, "and"))
            {
                Advance();
                var right = ParseNot();
                left = new BinaryExpr("and", left, right, left.Start, End(right) - left.Start);
            }

            return left;
        }

        private Expr ParseNot()
        {
            if (!IsWord(Current, "not")) return ParseCompare();
            var start = Current.Start;
            Advance();
            Enter();
            var operand = ParseNot();
            _depth--;
            return new UnaryExpr("not", operand, start, End(operand) - start);
        }

        private Expr ParseCompare()
        {
            var left = ParseAdd();
            var op = CompareOperator(Current);
            if (op is null) return left;
            Advance();
            var right = ParseAdd();
            if (CompareOperator(Current) is not null)
                throw Unexpected(Current, "a comparison can't be chained; join two comparisons with and");
            return new BinaryExpr(op, left, right, left.Start, End(right) - left.Start);
        }

        private static string? CompareOperator(Token t)
        {
            switch (t.Kind)
            {
                case TokenKind.Less: return "<";
                case TokenKind.Greater: return ">";
                case TokenKind.LessEq: return "<=";
                case TokenKind.GreaterEq: return ">=";
                case TokenKind.Equal: return "=";
                case TokenKind.NotEqual: return "!=";
            }

            if (t.Kind != TokenKind.Word) return null;
            return t.Text switch
            {
                "lt" => "<",
                "gt" => ">",
                "lt.eq" => "<=",
                "gt.eq" => ">=",
                "eq" => "=",
                "eq.not" => "!=",
                _ => null
            };
        }

        private Expr ParseAdd()
        {
            var left = ParseMul();
            while (Current.Kind is TokenKind.Plus or TokenKind.Minus)
            {
                var op = Current.Kind == TokenKind.Plus ? "+" : "-";
                Advance();
                var right = ParseMul();
                left = new BinaryExpr(op, left, right, left.Start, End(right) - left.Start);
            }

            return left;
        }

        private Expr ParseMul()
        {
            var left = ParseUnary();
            while (true)
            {
                string op;
                if (Current.Kind == TokenKind.Star || IsWord(Current, "times") || IsWord(Current, "dot"))
                {
                    op = "*";
                    Advance();
                }
                else if (Current.Kind == TokenKind.Slash)
                {
                    op = "/";
                    Advance();
                }
                else if (StartsOperand(Current))
                {
                    if (left is NumberExpr && Current.Kind == TokenKind.Number && _pos > 0 && _tokens[_pos - 1].Kind == TokenKind.Number)
                        throw Unexpected(Current, "write 2 times 3, not 2 3");
                    op = "*";
                }
                else
                {
                    return left;
                }

                var right = ParseUnary();
                left = new BinaryExpr(op, left, right, left.Start, End(right) - left.Start);
            }
        }

        /// <summary>True when the token can begin an operand that follows another operand (juxtaposition).</summary>
        private static bool StartsOperand(Token t)
        {
            if (t.Kind is TokenKind.Number or TokenKind.Variable or TokenKind.LParen) return true;
            return t.Kind == TokenKind.Word && !IsKeyword(t.Text);
        }

        private static bool IsKeyword(string word) =>
            word is "and" or "or" or "not" or "times" or "dot" or "lt" or "gt" or "eq" or "lt.eq" or "gt.eq" or "eq.not";

        private Expr ParseUnary()
        {
            if (Current.Kind is TokenKind.Minus or TokenKind.Plus)
            {
                var op = Current.Kind == TokenKind.Minus ? "-" : "+";
                var start = Current.Start;
                Advance();
                Enter();
                var operand = ParseUnary();
                _depth--;
                return new UnaryExpr(op, operand, start, End(operand) - start);
            }

            return ParsePow();
        }

        private Expr ParsePow()
        {
            var left = ParsePrimary();
            if (Current.Kind != TokenKind.Caret) return left;
            Advance();
            Enter();
            var right = ParseUnary();
            _depth--;
            return new BinaryExpr("^", left, right, left.Start, End(right) - left.Start);
        }

        private Expr ParsePrimary()
        {
            var t = Current;
            switch (t.Kind)
            {
                case TokenKind.Number:
                    Advance();
                    return new NumberExpr(t.Number, t.Start, t.Length);
                case TokenKind.Variable:
                    Advance();
                    return ParseVariable(t);
                case TokenKind.LParen:
                {
                    Advance();
                    Enter();
                    var inner = ParseFormula();
                    _depth--;
                    if (Current.Kind != TokenKind.RParen)
                    {
                        if (Current.Kind == TokenKind.End)
                            throw new ParseAbort(new FormulaError("F101", $"Unclosed \"(\" at {FormulaError.Number(t.Start + 1)}", t.Start, 1));
                        throw Unexpected(Current);
                    }

                    Advance();
                    return inner;
                }
                case TokenKind.Word:
                    return ParseWord(t);
                default:
                    throw Unexpected(t);
            }
        }

        private Expr ParseWord(Token t)
        {
            if (IsKeyword(t.Text)) throw Unexpected(t);
            var isCall = Peek(1).Kind == TokenKind.LParen;
            if (!FormulaFunctions.IsKnown(t.Text))
            {
                if (isCall)
                    throw new ParseAbort(new FormulaError("F103", $"\"{t.Text}\" is not supported in this version", t.Start, t.Length));
                throw Unexpected(t, "variables need braces: {" + t.Text + "}");
            }

            if (!isCall)
                throw new ParseAbort(new FormulaError("F104", $"Write {t.Text}(…), not {t.Text} …", t.Start, t.Length));

            Advance();
            var open = Current;
            Advance();
            Enter();
            var args = new List<Expr>();
            if (Current.Kind != TokenKind.RParen)
            {
                args.Add(ParseFormula());
                while (Current.Kind == TokenKind.Comma)
                {
                    Advance();
                    args.Add(ParseFormula());
                }
            }

            _depth--;
            if (Current.Kind != TokenKind.RParen)
            {
                if (Current.Kind == TokenKind.End)
                    throw new ParseAbort(new FormulaError("F101", $"Unclosed \"(\" at {FormulaError.Number(open.Start + 1)}", open.Start, 1));
                throw Unexpected(Current);
            }

            var close = Current;
            Advance();
            return new CallExpr(t.Text, args, t.Start, close.Start + close.Length - t.Start);
        }

        private static Expr ParseVariable(Token t)
        {
            var parts = t.Text.Split('.');
            foreach (var part in parts)
            {
                if (!Name.IsMatch(part))
                    throw new ParseAbort(new FormulaError("F101", $"\"{{{t.Text}}}\" isn't a valid variable at {FormulaError.Number(t.Start + 1)}", t.Start, t.Length));
            }

            VariableExpr Make(VariableKind kind, string name, string? property) => new(kind, name, property, t.Text, t.Start, t.Length);

            switch (parts.Length)
            {
                case 1:
                    return parts[0] == "result" ? Make(VariableKind.Result, "result", null) : Make(VariableKind.Input, parts[0], null);
                case 2:
                    if (parts[0] == "const") return Make(VariableKind.Const, parts[1], null);
                    if (parts[0] == "test") return Make(VariableKind.Test, parts[1], null);
                    return Make(VariableKind.Input, parts[0], parts[1]);
                case 3 when parts[0] == "test":
                    return Make(VariableKind.Test, parts[1], parts[2]);
                default:
                    return Make(VariableKind.Unknown, t.Text, null);
            }
        }

        private static int End(Expr e) => e.Start + e.Length;
    }
}
