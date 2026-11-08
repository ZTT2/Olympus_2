using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Olympus_2.Models.Testing.Formulas;

/// <summary>
/// Splits formula source into tokens. Pure and total: every character of the normalized source is
/// covered by exactly one token, and no input makes it throw.
/// </summary>
public static class FormulaLexer
{
    /// <summary>
    /// Tokenizes <paramref name="source"/> after <see cref="Normalize"/>; token positions refer to
    /// the normalized string.
    /// </summary>
    public static IReadOnlyList<FormulaToken> Tokenize(string source)
    {
        var s = Normalize(source ?? string.Empty);
        var tokens = new List<FormulaToken>();
        var i = 0;
        while (i < s.Length)
        {
            var c = s[i];
            if (char.IsWhiteSpace(c))
            {
                var j = i + 1;
                while (j < s.Length && char.IsWhiteSpace(s[j])) j++;
                tokens.Add(new FormulaToken(TokenKind.Whitespace, i, j - i, s.Substring(i, j - i)));
                i = j;
            }
            else if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
            {
                var j = EndOfLine(s, i);
                tokens.Add(new FormulaToken(TokenKind.Comment, i, j - i, s.Substring(i, j - i)));
                i = j;
            }
            else if (c == '{')
            {
                var eol = EndOfLine(s, i);
                var close = s.IndexOf('}', i + 1, eol - i - 1);
                if (close < 0)
                {
                    tokens.Add(new FormulaToken(TokenKind.Error, i, eol - i, s.Substring(i, eol - i),
                        Message: "Missing closing brace"));
                    i = eol;
                }
                else
                {
                    var path = s.Substring(i + 1, close - i - 1).Trim();
                    tokens.Add(new FormulaToken(TokenKind.Reference, i, close + 1 - i, path,
                        Reference: ReferenceKindOf(path)));
                    i = close + 1;
                }
            }
            else if (c == '"')
            {
                var eol = EndOfLine(s, i);
                var close = s.IndexOf('"', i + 1, eol - i - 1);
                if (close < 0)
                {
                    tokens.Add(new FormulaToken(TokenKind.Error, i, eol - i, s.Substring(i, eol - i),
                        Message: "Missing closing quote"));
                    i = eol;
                }
                else
                {
                    tokens.Add(new FormulaToken(TokenKind.String, i, close + 1 - i,
                        s.Substring(i + 1, close - i - 1)));
                    i = close + 1;
                }
            }
            else if (IsAsciiDigit(c))
            {
                var j = ScanNumber(s, i);
                tokens.Add(new FormulaToken(TokenKind.Number, i, j - i, s.Substring(i, j - i)));
                i = j;
            }
            else if (char.IsLetter(c))
            {
                var j = i + 1;
                while (j < s.Length && (char.IsLetterOrDigit(s[j]) || s[j] == '.')) j++;
                while (s[j - 1] == '.') j--; // a trailing '.' is not part of the word
                tokens.Add(new FormulaToken(TokenKind.Word, i, j - i, s.Substring(i, j - i)));
                i = j;
            }
            else if ("+-*/^()[],_=".IndexOf(c) >= 0)
            {
                tokens.Add(new FormulaToken(TokenKind.Symbol, i, 1, c.ToString()));
                i++;
            }
            else if (c is '<' or '>' or '!')
            {
                var two = i + 1 < s.Length && s[i + 1] == '=';
                var len = two ? 2 : 1;
                tokens.Add(new FormulaToken(TokenKind.Symbol, i, len, s.Substring(i, len)));
                i += len;
            }
            else
            {
                tokens.Add(new FormulaToken(TokenKind.Error, i, 1, c.ToString(),
                    Message: string.Create(CultureInfo.InvariantCulture, $"Unexpected character '{c}'")));
                i++;
            }
        }
        return tokens;
    }

    /// <summary>
    /// Maps typographic characters typed or pasted from documents to their ASCII formula
    /// equivalents (<c>×</c> to <c>times</c>, <c>≤</c> to <c>&lt;=</c>, curly quotes to straight
    /// quotes, non-breaking spaces to spaces). May change the string's length.
    /// </summary>
    public static string Normalize(string source)
    {
        if (string.IsNullOrEmpty(source)) return source ?? string.Empty;
        var sb = new StringBuilder(source.Length + 8);
        for (var i = 0; i < source.Length; i++)
        {
            var c = source[i];
            switch (c)
            {
                case '×': AppendWord(sb, source, i, "times"); break;
                case '·': AppendWord(sb, source, i, "dot"); break;
                case '≤': sb.Append("<="); break;
                case '≥': sb.Append(">="); break;
                case '≠': sb.Append("!="); break;
                case '−': case '–': sb.Append('-'); break;
                case '“': case '”': case '„': sb.Append('"'); break;
                case '‘': case '’': sb.Append('\''); break;
                default:
                    if (c != ' ' && char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator)
                        sb.Append(' ');
                    else
                        sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    // Appends a word operator, adding a space on each side only where the source has none, so
    // "a × b" gives "a times b" and "2×3" gives "2 times 3".
    private static void AppendWord(StringBuilder sb, string source, int index, string word)
    {
        if (sb.Length > 0 && !IsSpaceLike(sb[sb.Length - 1])) sb.Append(' ');
        sb.Append(word);
        if (index + 1 < source.Length && !IsSpaceLike(source[index + 1])) sb.Append(' ');
    }

    private static bool IsSpaceLike(char c) =>
        char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.SpaceSeparator;

    private static bool IsAsciiDigit(char c) => c is >= '0' and <= '9';

    private static int EndOfLine(string s, int from)
    {
        var j = from;
        while (j < s.Length && s[j] != '\n' && s[j] != '\r') j++;
        return j;
    }

    private static int ScanNumber(string s, int start)
    {
        var j = start;
        while (j < s.Length && IsAsciiDigit(s[j])) j++;
        if (j + 1 < s.Length && s[j] == '.' && IsAsciiDigit(s[j + 1]))
        {
            j++;
            while (j < s.Length && IsAsciiDigit(s[j])) j++;
        }
        if (j < s.Length && (s[j] == 'e' || s[j] == 'E'))
        {
            var k = j + 1;
            if (k < s.Length && (s[k] == '+' || s[k] == '-')) k++;
            if (k < s.Length && IsAsciiDigit(s[k]))
            {
                while (k < s.Length && IsAsciiDigit(s[k])) k++;
                j = k;
            }
        }
        return j;
    }

    private static ReferenceKind ReferenceKindOf(string path)
    {
        if (path.StartsWith("test.", StringComparison.Ordinal)) return ReferenceKind.Test;
        if (path.StartsWith("unit.", StringComparison.Ordinal)) return ReferenceKind.Unit;
        if (path.StartsWith("const.", StringComparison.Ordinal)) return ReferenceKind.Const;
        return ReferenceKind.Input;
    }
}
