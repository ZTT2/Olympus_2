using System;
using System.Collections.Generic;
using System.Globalization;

namespace Olympus_2.Models.Testing.Suites.Formulas;

public enum TokenKind
{
    Number, Variable, Word, Plus, Minus, Star, Slash, Caret, LParen, RParen, Comma,
    Less, Greater, LessEq, GreaterEq, Equal, NotEqual,

    /// <summary><c>[</c>.</summary>
    LBracket,

    /// <summary><c>]</c>.</summary>
    RBracket,

    /// <summary><c>_</c>: a subscript, or the limits of a big operator.</summary>
    Underscore,

    /// <summary>A <c>"text"</c> literal; <see cref="Token.Text"/> is what is between the quotes.</summary>
    String,

    End
}

/// <summary>A lexical token. <see cref="Text"/> is the word, or the inside of the braces for a variable.</summary>
public sealed class Token
{
    public Token(TokenKind kind, string text, int start, int length, double number = 0)
    {
        Kind = kind;
        Text = text;
        Start = start;
        Length = length;
        Number = number;
    }

    public TokenKind Kind { get; }
    public string Text { get; }
    public int Start { get; }
    public int Length { get; }
    public double Number { get; }
}

/// <summary>The tokens of a formula and the problems found while reading it.</summary>
public sealed class LexResult
{
    public LexResult(IReadOnlyList<Token> tokens, IReadOnlyList<FormulaError> errors)
    {
        Tokens = tokens;
        Errors = errors;
    }

    /// <summary>Always ends with an <see cref="TokenKind.End"/> token.</summary>
    public IReadOnlyList<Token> Tokens { get; }

    public IReadOnlyList<FormulaError> Errors { get; }
}

/// <summary>
/// Splits formula text into tokens (docs/formula-language.md §3). Positions index the text as given, so a pasted
/// × or ≤ keeps its place. Total: it never throws and never loops.
/// </summary>
public static class FormulaLexer
{
    /// <summary>The longest formula text accepted; keeps the syntax tree shallow enough to evaluate.</summary>
    public const int MaxLength = 2000;

    public static LexResult Tokenize(string? text)
    {
        text ??= string.Empty;
        var tokens = new List<Token>();
        var errors = new List<FormulaError>();
        if (text.Length > MaxLength)
        {
            errors.Add(new FormulaError("F101", $"The formula is too long ({FormulaError.Number(MaxLength)} characters at most)", 0, text.Length));
            tokens.Add(new Token(TokenKind.End, string.Empty, 0, 0));
            return new LexResult(tokens, errors);
        }

        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            var next = i + 1 < text.Length ? text[i + 1] : '\0';
            if (c == '/' && next == '/')
            {
                i = EndOfLine(text, i);
                continue;
            }

            if (c is >= '0' and <= '9')
            {
                i = ReadNumber(text, i, tokens, errors);
                continue;
            }

            if (IsLetter(c))
            {
                i = ReadWord(text, i, tokens);
                continue;
            }

            if (c == '{')
            {
                var close = text.IndexOf('}', i + 1);
                var inner = close < 0 ? -1 : text.IndexOf('{', i + 1, close - i - 1);
                if (close < 0 || inner >= 0)
                {
                    errors.Add(new FormulaError("F102", "Unclosed \"{\"", i, 1));
                    break;
                }

                tokens.Add(new Token(TokenKind.Variable, text.Substring(i + 1, close - i - 1), i, close - i + 1));
                i = close + 1;
                continue;
            }

            if (IsQuote(c))
            {
                var close = ClosingQuote(text, i + 1);
                if (close < 0)
                {
                    errors.Add(new FormulaError("F101", $"The text at {FormulaError.Number(i + 1)} has no closing quote", i, EndOfLine(text, i) - i));
                    break;
                }

                tokens.Add(new Token(TokenKind.String, NormalizeText(text.Substring(i + 1, close - i - 1)), i, close - i + 1));
                i = close + 1;
                continue;
            }

            switch (c)
            {
                case '+': Add(TokenKind.Plus, 1); break;
                case '-': case '−': case '–': Add(TokenKind.Minus, 1); break;
                case '*': Add(TokenKind.Star, 1); break;
                case '/': Add(TokenKind.Slash, 1); break;
                case '^': Add(TokenKind.Caret, 1); break;
                case '(': Add(TokenKind.LParen, 1); break;
                case ')': Add(TokenKind.RParen, 1); break;
                case '[': Add(TokenKind.LBracket, 1); break;
                case ']': Add(TokenKind.RBracket, 1); break;
                case '_': Add(TokenKind.Underscore, 1); break;
                case ',': Add(TokenKind.Comma, 1); break;
                case '=': Add(TokenKind.Equal, 1); break;
                case '≤': Add(TokenKind.LessEq, 1); break;
                case '≥': Add(TokenKind.GreaterEq, 1); break;
                case '≠': Add(TokenKind.NotEqual, 1); break;
                case '×': AddWord("times"); break;
                case '·': AddWord("dot"); break;
                case '<':
                    if (next == '=') Add(TokenKind.LessEq, 2); else Add(TokenKind.Less, 1);
                    break;
                case '>':
                    if (next == '=') Add(TokenKind.GreaterEq, 2); else Add(TokenKind.Greater, 1);
                    break;
                case '!' when next == '=':
                    Add(TokenKind.NotEqual, 2);
                    break;
                default:
                    errors.Add(new FormulaError("F101", $"Unexpected \"{c}\" at {FormulaError.Number(i + 1)}", i, 1));
                    i++;
                    break;
            }

            void Add(TokenKind kind, int length)
            {
                tokens.Add(new Token(kind, text.Substring(i, length), i, length));
                i += length;
            }

            void AddWord(string word)
            {
                tokens.Add(new Token(TokenKind.Word, word, i, 1));
                i++;
            }
        }

        tokens.Add(new Token(TokenKind.End, string.Empty, text.Length, 0));
        return new LexResult(tokens, errors);
    }

    private static bool IsLetter(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z';

    private static bool IsDigit(char c) => c is >= '0' and <= '9';

    /// <summary>The text of a string token with every space-like character as a plain space and curly single quotes as an apostrophe, so pasted text still compares equal.</summary>
    private static string NormalizeText(string s)
    {
        var chars = s.ToCharArray();
        for (var k = 0; k < chars.Length; k++)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(chars[k]) == UnicodeCategory.SpaceSeparator) chars[k] = ' ';
            else if (chars[k] is '‘' or '’') chars[k] = '\'';
        }

        return new string(chars);
    }

    /// <summary>A straight quote, or a curly one pasted from a document.</summary>
    private static bool IsQuote(char c) => c is '"' or '“' or '”' or '„';

    private static int EndOfLine(string text, int from)
    {
        var i = from;
        while (i < text.Length && text[i] is not ('\n' or '\r')) i++;
        return i;
    }

    /// <summary>The index of the next quote on this line, or -1.</summary>
    private static int ClosingQuote(string text, int from)
    {
        var end = EndOfLine(text, from);
        for (var i = from; i < end; i++)
        {
            if (IsQuote(text[i])) return i;
        }

        return -1;
    }

    /// <summary>Reads <c>12</c>, <c>1.5</c>, <c>1e-3</c> or <c>2.5E+6</c>. An <c>e</c> not followed by digits is left for the next token.</summary>
    private static int ReadNumber(string text, int start, List<Token> tokens, List<FormulaError> errors)
    {
        var i = start;
        while (i < text.Length && IsDigit(text[i])) i++;
        if (i + 1 < text.Length && text[i] == '.' && IsDigit(text[i + 1]))
        {
            i++;
            while (i < text.Length && IsDigit(text[i])) i++;
        }

        if (i < text.Length && text[i] is 'e' or 'E')
        {
            var exponent = i + 1;
            if (exponent < text.Length && text[exponent] is '+' or '-') exponent++;
            if (exponent < text.Length && IsDigit(text[exponent]))
            {
                while (exponent < text.Length && IsDigit(text[exponent])) exponent++;
                i = exponent;
            }
        }

        var literal = text.Substring(start, i - start);
        if (double.TryParse(literal, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value))
            tokens.Add(new Token(TokenKind.Number, literal, start, i - start, value));
        else
            errors.Add(new FormulaError("F101", $"The number \"{Shorten(literal)}\" is too large at {FormulaError.Number(start + 1)}", start, i - start));
        return i;
    }

    private static string Shorten(string literal) => literal.Length <= 12 ? literal : literal[..12] + "…";

    /// <summary>Reads a word; joins the dotted comparison names <c>lt.eq</c>, <c>gt.eq</c> and <c>eq.not</c>.</summary>
    private static int ReadWord(string text, int start, List<Token> tokens)
    {
        var i = start;
        while (i < text.Length && (IsLetter(text[i]) || IsDigit(text[i]))) i++;
        var word = text.Substring(start, i - start);
        var suffix = word switch { "lt" or "gt" => "eq", "eq" => "not", _ => null };
        if (suffix is not null && i < text.Length && text[i] == '.' &&
            string.CompareOrdinal(text, i + 1, suffix, 0, suffix.Length) == 0 &&
            (i + 1 + suffix.Length >= text.Length || !(IsLetter(text[i + 1 + suffix.Length]) || IsDigit(text[i + 1 + suffix.Length]))))
        {
            i += 1 + suffix.Length;
            word = text.Substring(start, i - start);
        }

        tokens.Add(new Token(TokenKind.Word, word, start, i - start));
        return i;
    }
}
