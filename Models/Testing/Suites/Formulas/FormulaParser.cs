using System;
using System.Collections.Generic;
using System.Linq;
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
/// Recursive-descent parser for the formula language (docs/formula-language.md §3). Total: it never throws to the
/// caller, never loops and stops at the first problem (lexer problems are all reported). Every path that recurses
/// counts against <see cref="MaxDepth"/>, so deep input can't overflow the stack.
/// </summary>
/// <remarks>
/// Precedence, lowest first: <c>or</c>, <c>and</c>, <c>not</c>, comparison (not chainable), <c>+ -</c>,
/// <c>* / times dot</c> and juxtaposition, unary <c>- +</c>, <c>^</c> (right-associative), postfix <c>_</c>, primary.
/// A Greek letter parses to a <see cref="SymbolExpr"/> because the same parser reads the typesetting symbol of an
/// input (<c>mu_0</c>, <c>mu/rho</c>); the validator reports one used as a value in a formula.
/// </remarks>
public static class FormulaParser
{
    /// <summary>The deepest nesting of brackets, calls, big operators, negations and powers before parsing gives up (F101).</summary>
    private const int MaxDepth = 100;

    private static readonly Regex Name = new("^[A-Za-z][A-Za-z0-9]*$", RegexOptions.Compiled);
    private static readonly Regex ReadingNumber = new("^[0-9]+$", RegexOptions.Compiled);

    private static readonly HashSet<string> GreekLetters = new(StringComparer.Ordinal)
    {
        "alpha", "beta", "gamma", "delta", "epsilon", "zeta", "eta", "theta", "iota", "kappa", "lambda", "mu",
        "nu", "xi", "omicron", "pi", "rho", "sigma", "tau", "upsilon", "phi", "chi", "psi", "omega"
    };

    public static ParseResult Parse(string? text) => Parse(text, sessionVariables: false);

    /// <summary>
    /// Parses a formula text. With <paramref name="sessionVariables"/> (a block's <c>when</c> in a test report template,
    /// Stage D spec §3.3) <c>{session.x}</c> is a <see cref="VariableKind.Session"/> variable; otherwise it stays an
    /// input named <c>session</c>.
    /// </summary>
    public static ParseResult Parse(string? text, bool sessionVariables) => Parse(text,sessionVariables,false);

    public static ParseResult Parse(string? text, bool sessionVariables = false, bool rowVariables = false)
    {
        var lexed = FormulaLexer.Tokenize(text);
        if (lexed.Errors.Count > 0) return new ParseResult(null, lexed.Errors);
        try
        {
            var parser = new Parser(lexed.Tokens, sessionVariables, rowVariables);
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
        private readonly List<string> _boundIndexes = new();
        private int _pos;
        private int _depth;
        private int _bigOperators;

        private readonly bool _sessionVariables;
        private readonly bool _rowVariables;

        public Parser(IReadOnlyList<Token> tokens, bool sessionVariables, bool rowVariables)
        {
            _tokens = tokens;
            _sessionVariables = sessionVariables;
            _rowVariables = rowVariables;
        }

        private Token Current => _tokens[_pos];
        private Token Peek(int offset) => _tokens[Math.Min(_pos + offset, _tokens.Count - 1)];

        private void Advance()
        {
            if (_pos < _tokens.Count - 1) _pos++;
        }

        private static ParseAbort Fail(string code, string message, int start, int length, string? suggestion = null) =>
            new(new FormulaError(code, message, start, length, suggestion));

        private ParseAbort Unexpected(Token token, string? hint = null)
        {
            if (token.Kind == TokenKind.End)
                return Fail("F101", $"Unexpected end of the formula at {FormulaError.Number(token.Start + 1)}", token.Start, 0);
            var suffix = hint is null ? string.Empty : " — " + hint;
            var what = token.Kind == TokenKind.String ? $"text \"{token.Text}\"" : $"\"{Display(token)}\"";
            return Fail("F101", $"Unexpected {what} at {FormulaError.Number(token.Start + 1)}{suffix}", token.Start, token.Length);
        }

        private static string Display(Token token) => token.Kind == TokenKind.Variable ? "{" + token.Text + "}" : token.Text;

        public void ExpectEnd()
        {
            if (Current.Kind != TokenKind.End) throw Unexpected(Current);
        }

        private void Enter()
        {
            if (++_depth > MaxDepth)
                throw Fail("F101", $"The formula is nested too deeply at {FormulaError.Number(Current.Start + 1)}", Current.Start, Current.Length);
        }

        /// <summary>Consumes the bracket that closes <paramref name="open"/>.</summary>
        private Token ExpectClose(Token open, TokenKind closer)
        {
            var t = Current;
            if (t.Kind == closer)
            {
                Advance();
                return t;
            }

            if (t.Kind == TokenKind.End) throw Unclosed(open);
            throw Unexpected(t);
        }

        private static ParseAbort Unclosed(Token open) =>
            Fail("F101", $"Unclosed \"{open.Text}\" at {FormulaError.Number(open.Start + 1)}", open.Start, 1);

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
                var op = "*";
                var spelling = MultiplySpelling.Star;
                if (Current.Kind == TokenKind.Star)
                {
                    Advance();
                }
                else if (IsWord(Current, "times"))
                {
                    spelling = MultiplySpelling.Times;
                    Advance();
                }
                else if (IsWord(Current, "dot"))
                {
                    spelling = MultiplySpelling.Dot;
                    Advance();
                }
                else if (Current.Kind == TokenKind.Slash)
                {
                    op = "/";
                    Advance();
                }
                else if (left is not StringExpr && StartsOperand(Current))
                {
                    if (left is NumberExpr && Current.Kind == TokenKind.Number && _pos > 0 && _tokens[_pos - 1].Kind == TokenKind.Number)
                        throw Unexpected(Current, "write 2 times 3, not 2 3");
                    spelling = MultiplySpelling.Juxtaposition;
                }
                else
                {
                    return left;
                }

                var right = ParseUnary();
                left = new BinaryExpr(op, left, right, left.Start, End(right) - left.Start, spelling);
            }
        }

        /// <summary>True when the token can begin an operand that follows another operand (juxtaposition). Text never does.</summary>
        private static bool StartsOperand(Token t)
        {
            if (t.Kind is TokenKind.Number or TokenKind.Variable or TokenKind.LParen or TokenKind.LBracket) return true;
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
            var left = ParsePostfix();
            if (Current.Kind != TokenKind.Caret) return left;
            Advance();
            Enter();
            var right = ParseUnary();
            _depth--;
            return new BinaryExpr("^", left, right, left.Start, End(right) - left.Start);
        }

        /// <summary>A primary followed by any number of subscripts: <c>linfit(…)_1</c>, <c>mu_0</c>.</summary>
        private Expr ParsePostfix()
        {
            var node = ParsePrimary();
            while (Current.Kind == TokenKind.Underscore)
            {
                Advance();
                var subscript = ParsePrimary();
                node = new SubscriptExpr(node, subscript, node.Start, End(subscript) - node.Start);
            }

            return node;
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
                case TokenKind.String:
                    Advance();
                    return new StringExpr(t.Text, t.Start, t.Length);
                case TokenKind.LParen:
                    return ParseGroup(t, TokenKind.RParen, BracketKind.Round);
                case TokenKind.LBracket:
                    return ParseGroup(t, TokenKind.RBracket, BracketKind.Square);
                case TokenKind.Word:
                    return ParseWord(t);
                default:
                    throw Unexpected(t);
            }
        }

        private Expr ParseGroup(Token open, TokenKind closer, BracketKind bracket)
        {
            Advance();
            Enter();
            var inner = ParseFormula();
            _depth--;
            var close = ExpectClose(open, closer);
            return new GroupExpr(inner, bracket, open.Start, close.Start + close.Length - open.Start);
        }

        private Expr ParseWord(Token t)
        {
            if (IsKeyword(t.Text)) throw Unexpected(t);

            if (_boundIndexes.Contains(t.Text))
            {
                Advance();
                return new BoundIndexExpr(t.Text, t.Start, t.Length);
            }

            if (t.Text == "n" && _bigOperators > 0)
            {
                Advance();
                return new ReadingCountExpr(t.Start, t.Length);
            }

            if (t.Text is "sum" or "product") return ParseBigOperator(t);

            var isCall = Peek(1).Kind == TokenKind.LParen;
            if (GreekLetters.Contains(t.Text))
            {
                if (isCall)
                    throw t.Text is "pi" or "e"
                        ? Fail("F103", $"\"{t.Text}\" has no value here — use {{const.{t.Text}}}", t.Start, t.Length, $"{{const.{t.Text}}}")
                        : Fail("F103", $"\"{t.Text}\" has no value here — it is only a symbol for typesetting", t.Start, t.Length);
                Advance();
                return new SymbolExpr(t.Text, t.Start, t.Length);
            }

            if (t.Text != "cases" && !FormulaFunctions.IsKnown(t.Text))
            {
                if (isCall)
                    throw Fail("F103", $"\"{t.Text}\" is not supported in this version", t.Start, t.Length);
                throw Unexpected(t, t.Text == "e" ? "variables need braces: {const.e}" : "variables need braces: {" + t.Text + "}");
            }

            if (!isCall)
                throw Fail("F104", $"Write {t.Text}(…), not {t.Text} …", t.Start, t.Length);

            return t.Text == "cases" ? ParseCases(t) : ParseCall(t);
        }

        private Expr ParseCall(Token name)
        {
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
            var close = ExpectClose(open, TokenKind.RParen);
            return new CallExpr(name.Text, args, name.Start, close.Start + close.Length - name.Start);
        }

        /// <summary><c>cases(value "if" condition, …, value "otherwise")</c>. A branch of the wrong shape is F103, as for an unsupported call.</summary>
        private Expr ParseCases(Token name)
        {
            const string shape = "Each branch of cases needs \"if\" and a condition, or \"otherwise\"";
            Advance();
            var open = Current;
            Advance();
            if (Current.Kind == TokenKind.RParen)
                throw Fail("F103", "cases needs at least one branch", name.Start, Current.Start + Current.Length - name.Start);

            Enter();
            var branches = new List<CaseBranch>();
            while (true)
            {
                var value = ParseFormula();
                var label = Current;
                if (label.Kind == TokenKind.End) throw Unclosed(open);
                if (label.Kind != TokenKind.String) throw Fail("F103", shape, value.Start, value.Length);
                Advance();

                Expr? condition = null;
                switch (label.Text.Trim())
                {
                    case "if":
                        condition = ParseFormula();
                        break;
                    case "otherwise":
                        break;
                    default:
                        throw Fail("F103", $"{shape}, not \"{label.Text}\"", label.Start, label.Length);
                }

                branches.Add(new CaseBranch(value, condition));
                if (Current.Kind != TokenKind.Comma) break;
                Advance();
            }

            _depth--;
            var close = ExpectClose(open, TokenKind.RParen);
            return new CasesExpr(branches, name.Start, close.Start + close.Length - name.Start);
        }

        /// <summary>
        /// <c>sum_(i=1)^(n) body</c>. The body is one multiplicative term, so <c>sum_(i=1)^(3) i + 1</c> adds after the sum.
        /// The index is bound in the body only; the brackets round the upper limit belong to the syntax and leave no group.
        /// </summary>
        private Expr ParseBigOperator(Token name)
        {
            var usage = $"{name.Text}_(i=1)^(n) …";
            if (Peek(1).Kind == TokenKind.LParen)
                throw Fail("F103", $"\"{name.Text}\" is not supported in this version — write {usage}", name.Start, name.Length);
            if (Peek(1).Kind != TokenKind.Underscore || Peek(2).Kind != TokenKind.LParen)
                throw Fail("F101", $"\"{name.Text}\" needs limits: {usage}", name.Start, name.Length);

            Advance();
            Advance();
            var open = Current;
            Advance();
            Enter();

            var index = Current;
            if (index.Kind != TokenKind.Word || !CanNameIndex(index.Text) || Peek(1).Kind != TokenKind.Equal)
                throw Fail("F101", $"Name the index and its start value: {usage}", index.Start, index.Length);
            Advance();
            Advance();

            _bigOperators++;
            var lower = ParseFormula();
            ExpectClose(open, TokenKind.RParen);
            if (Current.Kind != TokenKind.Caret)
                throw Fail("F101", $"\"{name.Text}\" needs an upper limit: {usage}", Current.Start, Current.Length);
            Advance();
            var upper = ParsePrimary();
            if (upper is GroupExpr { Bracket: BracketKind.Round } group) upper = group.Inner;

            _boundIndexes.Add(index.Text);
            var body = ParseMul();
            _boundIndexes.RemoveAt(_boundIndexes.Count - 1);
            _bigOperators--;
            _depth--;

            var kind = name.Text == "sum" ? BigOperatorKind.Sum : BigOperatorKind.Product;
            return new BigOperatorExpr(kind, index.Text, lower, upper, body, name.Start, End(body) - name.Start);
        }

        private static bool CanNameIndex(string word) =>
            !IsKeyword(word) && !FormulaFunctions.IsKnown(word) && word is not ("sum" or "product" or "cases");

        private Expr ParseVariable(Token t)
        {
            var parts = t.Text.Split('.');
            VariableExpr PageVariable(VariableKind kind, string name, string? property) => new(kind,name,property,t.Text,t.Start,t.Length);
            if (parts[0] == "data" && parts.Length is >= 3 and <= 6)
            {
                for (var i=1;i<parts.Length;i++)
                    if (!Regex.IsMatch(parts[i],"^[A-Za-z][A-Za-z0-9_]*$") && !(i == parts.Length-1 && ReadingNumber.IsMatch(parts[i])))
                        throw Fail("F101", $"\"{{{t.Text}}}\" isn't a valid variable at {FormulaError.Number(t.Start+1)}",t.Start,t.Length);
                var property = parts.Length >= 5 || parts.Length == 4 && (parts[^1] == "rows" || Regex.IsMatch(parts[^1],"^r[0-9]+$")) ? parts[^1] : null;
                return PageVariable(VariableKind.Data,string.Join(".",parts.Skip(1).Take(parts.Length-1-(property is null ? 0 : 1))),property);
            }
            if (_rowVariables && parts.Length == 2 && parts[0] == "row" && Name.IsMatch(parts[1])) return PageVariable(VariableKind.Row,"row",parts[1]);
            var takesReadingNumber = parts.Length == 2 && parts[0] is not ("const" or "test" or "unit")
                && !(_sessionVariables && parts[0] == "session");
            for (var i = 0; i < parts.Length; i++)
            {
                if (Name.IsMatch(parts[i]) || (i == 1 && takesReadingNumber && ReadingNumber.IsMatch(parts[i]))) continue;
                throw Fail("F101", $"\"{{{t.Text}}}\" isn't a valid variable at {FormulaError.Number(t.Start + 1)}", t.Start, t.Length);
            }

            VariableExpr Make(VariableKind kind, string name, string? property) => new(kind, name, property, t.Text, t.Start, t.Length);

            switch (parts.Length)
            {
                case 1:
                    return parts[0] == "result" ? Make(VariableKind.Result, "result", null) : Make(VariableKind.Input, parts[0], null);
                case 2:
                    if (parts[0] == "const") return Make(VariableKind.Const, parts[1], null);
                    if (parts[0] == "test") return Make(VariableKind.Test, parts[1], null);
                    if (parts[0] == "unit") return Make(VariableKind.Unit, parts[1], null);
                    if (_sessionVariables && parts[0] == "session") return Make(VariableKind.Session, parts[1], null);
                    if (Name.IsMatch(parts[1]) && ForEachKinds.KindOfPrefix(parts[0]) is not null) return Make(VariableKind.Component, parts[1], parts[0]);
                    if (Name.IsMatch(parts[1]) && parts[0] == ForEachKinds.HybridPrefix) return Make(VariableKind.Hybrid, parts[1], null);
                    return Make(VariableKind.Input, parts[0], parts[1]);
                case 3 when parts[0] == "test":
                    return Make(VariableKind.Test, parts[1], parts[2]);
                case 3 when parts[0] == "fleet":
                    return Make(VariableKind.Fleet, parts[1], parts[2]);
                default:
                    return Make(VariableKind.Unknown, t.Text, null);
            }
        }

        private static int End(Expr e) => e.Start + e.Length;
    }
}
