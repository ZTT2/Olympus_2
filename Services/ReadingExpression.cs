using System;
using System.Globalization;

namespace Olympus_2.Services;

/// <summary>
/// A small, safe calculator for typed readings (Q1): numbers, + - * / ^ and brackets, nothing else. It is a hand-written
/// parser, not an interpreter of anything: letters, names and calls are errors. A comma is a decimal comma only in a
/// culture that uses one. Pure: no UI.
/// </summary>
public static class ReadingExpression
{
    /// <summary>Longest sum read (a pasted wall of brackets must not run the parser out of stack).</summary>
    private const int MaxLength = 500;

    /// <summary>The characters a sum is made of (digits, the operators, brackets, separators, spaces).</summary>
    public static bool HasOnlySumCharacters(string text)
    {
        foreach (var c in text)
            if (!(char.IsAsciiDigit(c) || char.IsWhiteSpace(c) || "+-*/^().,×÷−–".Contains(c))) return false;
        return true;
    }

    /// <summary>Works out <paramref name="text"/>. False with a short <paramref name="error"/> when it is not a sum or cannot be worked out.</summary>
    public static bool TryEvaluate(string? text, CultureInfo culture, out double value, out string error)
    {
        value = 0;
        error = "";
        if (string.IsNullOrWhiteSpace(text)) { error = "Nothing to work out."; return false; }
        if (text.Length > MaxLength) { error = "That sum is too long."; return false; }
        if (!HasOnlySumCharacters(text)) { error = "A sum can only use numbers, + - * / ^ and brackets."; return false; }
        var parser = new Parser(text.Trim(), culture);
        try
        {
            value = parser.ReadAll();
        }
        catch (FormatException e)
        {
            error = e.Message;
            return false;
        }
        catch (DivideByZeroException)
        {
            error = "Division by zero.";
            return false;
        }

        if (double.IsNaN(value) || double.IsInfinity(value)) { error = "The answer is not a finite number."; return false; }
        return true;
    }

    private sealed class Parser(string text, CultureInfo culture)
    {
        private int _pos;
        private readonly bool _commaDecimal = culture.NumberFormat.NumberDecimalSeparator == ",";

        public double ReadAll()
        {
            var value = Sum();
            SkipSpace();
            if (_pos < text.Length) throw new FormatException($"Unexpected \"{text[_pos]}\" in the sum.");
            return value;
        }

        private void SkipSpace()
        {
            while (_pos < text.Length && char.IsWhiteSpace(text[_pos])) _pos++;
        }

        private char Peek()
        {
            SkipSpace();
            return _pos < text.Length ? text[_pos] : '\0';
        }

        private double Sum()
        {
            var value = Product();
            while (true)
            {
                var c = Peek();
                if (c == '+') { _pos++; value += Product(); }
                else if (c is '-' or '−' or '–') { _pos++; value -= Product(); }
                else return value;
            }
        }

        private double Product()
        {
            var value = Unary();
            while (true)
            {
                var c = Peek();
                if (c is '*' or '×') { _pos++; value *= Unary(); }
                else if (c is '/' or '÷')
                {
                    _pos++;
                    var divisor = Unary();
                    if (divisor == 0) throw new DivideByZeroException();
                    value /= divisor;
                }
                else return value;
            }
        }

        private double Unary()
        {
            var c = Peek();
            if (c == '+') { _pos++; return Unary(); }
            if (c is '-' or '−' or '–') { _pos++; return -Unary(); }
            return Power();
        }

        private double Power()
        {
            var baseValue = Atom();
            if (Peek() != '^') return baseValue;
            _pos++;
            var exponent = Unary();
            return Math.Pow(baseValue, exponent);
        }

        private double Atom()
        {
            var c = Peek();
            if (c == '(')
            {
                _pos++;
                var inner = Sum();
                if (Peek() != ')') throw new FormatException("A bracket is not closed.");
                _pos++;
                return inner;
            }

            return Number();
        }

        private double Number()
        {
            SkipSpace();
            var start = _pos;
            var digits = 0;
            var separators = 0;
            while (_pos < text.Length)
            {
                var c = text[_pos];
                if (char.IsAsciiDigit(c)) digits++;
                else if (c == '.' || (c == ',' && _commaDecimal)) separators++;
                else break;
                _pos++;
            }

            if (digits == 0 || separators > 1)
                throw new FormatException(_pos < text.Length ? $"Expected a number before \"{text[_pos]}\"." : "The sum ends too early.");
            var token = text[start.._pos].Replace(',', '.');
            return double.Parse(token, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }
    }
}
