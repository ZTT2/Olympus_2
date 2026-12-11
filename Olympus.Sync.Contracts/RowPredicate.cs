using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// A row condition from the catalogue (a lock predicate or a client row filter, §4.2, §10.2), checked by the sync service
/// against a JSON payload, where it can't run SQL. The language is the small part of SQL the catalogue uses:
/// <c>Col IS [NOT] NULL</c>, <c>Col = 'text'</c>, <c>Col &lt;&gt; 'text'</c>, <c>Col IN ('a', 'b')</c>, <c>1 = 1</c> (every row),
/// <c>1 = 0</c> (none), <c>AND</c>, <c>OR</c> and brackets; plus <c>Col&gt;Table</c>, true when the row the link column names is
/// itself visible to the client (a client row filter only). Anything else is refused when the catalogue loads.
/// </summary>
public sealed class RowPredicate
{
    private static readonly ConcurrentDictionary<string, RowPredicate> Cache = new(StringComparer.Ordinal);
    private readonly Node _root;

    private RowPredicate(string text, Node root, IReadOnlyList<(string Column, string Table)> links)
    {
        Text = text;
        _root = root;
        LinkTerms = links;
    }

    /// <summary>The condition as written in the catalogue.</summary>
    public string Text { get; }

    /// <summary>The <c>Col&gt;Table</c> terms: the rows whose client visibility this row's visibility depends on.</summary>
    public IReadOnlyList<(string Column, string Table)> LinkTerms { get; }

    /// <summary>Parses (once per text) or throws <see cref="FormatException"/>.</summary>
    public static RowPredicate Parse(string text) => Cache.GetOrAdd(text, t =>
    {
        var parser = new Parser(t);
        var root = parser.ParseExpression();
        parser.ExpectEnd();
        return new RowPredicate(t, root, parser.Links);
    });

    /// <summary>
    /// True when <paramref name="row"/> (a root's synced columns, links as <c>{"uid": …}</c>) meets the condition.
    /// <paramref name="linkVisible"/> answers a <c>Col&gt;Table</c> term for a linked Uid; without it such a term is false.
    /// </summary>
    public bool Matches(JsonObject row, Func<string, string, bool>? linkVisible = null) => _root.Eval(row, linkVisible);

    public override string ToString() => Text;

    // ------------------------------------------------------------------ evaluation

    private abstract record Node
    {
        public abstract bool Eval(JsonObject row, Func<string, string, bool>? linkVisible);
    }

    private sealed record Constant(bool Value) : Node
    {
        public override bool Eval(JsonObject row, Func<string, string, bool>? linkVisible) => Value;
    }

    private sealed record And(Node Left, Node Right) : Node
    {
        public override bool Eval(JsonObject row, Func<string, string, bool>? linkVisible) =>
            Left.Eval(row, linkVisible) && Right.Eval(row, linkVisible);
    }

    private sealed record Or(Node Left, Node Right) : Node
    {
        public override bool Eval(JsonObject row, Func<string, string, bool>? linkVisible) =>
            Left.Eval(row, linkVisible) || Right.Eval(row, linkVisible);
    }

    private sealed record IsNull(string Column, bool Negated) : Node
    {
        public override bool Eval(JsonObject row, Func<string, string, bool>? linkVisible) => (Value(row, Column) is null) != Negated;
    }

    private sealed record InList(string Column, IReadOnlyList<string> Values, bool Negated) : Node
    {
        // SQL: a NULL column is neither equal nor unequal to anything.
        public override bool Eval(JsonObject row, Func<string, string, bool>? linkVisible) =>
            Value(row, Column) is { } v && Values.Contains(v, StringComparer.Ordinal) != Negated;
    }

    private sealed record LinkVisible(string Column, string Table) : Node
    {
        public override bool Eval(JsonObject row, Func<string, string, bool>? linkVisible) =>
            SyncPayload.LinkUid(row, Column) is { } uid && linkVisible is not null && linkVisible(Table, uid);
    }

    /// <summary>
    /// The column's value as SQL would compare it: text as is, numbers and booleans in invariant form, a link by its Uid, a file
    /// (<c>{"blob": …}</c>) as its JSON.
    /// </summary>
    private static string? Value(JsonObject row, string column)
    {
        if (!row.TryGetPropertyValue(column, out var node) || node is null) return null;
        // Only a link or a file counts as a value: any other object is NULL (a client's write of one is refused by its shape,
        // ClientWrites.ShapeProblem, and a file is allowed only in a file column).
        if (node is JsonObject link)
            return link["uid"] is JsonValue uid ? uid.GetValue<string>()
                : link is { Count: 1 } && link["blob"] is JsonValue blob && blob.TryGetValue<string>(out _) ? link.ToJsonString()
                : null;
        if (node is not JsonValue value) return node.ToJsonString();
        if (value.TryGetValue<string>(out var s)) return s;
        if (value.TryGetValue<long>(out var l)) return l.ToString(CultureInfo.InvariantCulture);
        if (value.TryGetValue<double>(out var d)) return d.ToString("R", CultureInfo.InvariantCulture);
        if (value.TryGetValue<bool>(out var b)) return b ? "1" : "0";
        return value.ToJsonString();
    }

    // ------------------------------------------------------------------ parsing

    private sealed class Parser(string text)
    {
        private readonly List<string> _tokens = Tokenise(text);
        private int _at;

        public List<(string Column, string Table)> Links { get; } = [];

        public Node ParseExpression()
        {
            var left = ParseConjunction();
            while (TakeWord("OR")) left = new Or(left, ParseConjunction());
            return left;
        }

        public void ExpectEnd()
        {
            if (_at < _tokens.Count) throw Error($"unexpected '{_tokens[_at]}'");
        }

        private Node ParseConjunction()
        {
            var left = ParseTerm();
            while (TakeWord("AND")) left = new And(left, ParseTerm());
            return left;
        }

        private Node ParseTerm()
        {
            if (Take("("))
            {
                var inner = ParseExpression();
                Expect(")");
                return inner;
            }

            var first = Next();
            if (IsNumber(first))
            {
                Expect("=");
                var second = Next();
                if (!IsNumber(second)) throw Error("a number compares only with a number");
                return new Constant(first == second);
            }
            if (!IsIdentifier(first)) throw Error($"expected a column, found '{first}'");

            if (Take(">"))
            {
                var table = Next();
                if (!IsIdentifier(table)) throw Error("expected a table after '>'");
                Links.Add((first, table));
                return new LinkVisible(first, table);
            }
            if (TakeWord("IS"))
            {
                var negated = TakeWord("NOT");
                if (!TakeWord("NULL")) throw Error("expected NULL");
                return new IsNull(first, negated);
            }
            if (Take("=")) return new InList(first, [Literal()], false);
            if (Take("<>")) return new InList(first, [Literal()], true);
            var notIn = TakeWord("NOT");
            if (TakeWord("IN"))
            {
                Expect("(");
                var values = new List<string> { Literal() };
                while (Take(",")) values.Add(Literal());
                Expect(")");
                return new InList(first, values, notIn);
            }
            throw Error($"expected IS, =, <>, IN or > after '{first}'");
        }

        private string Literal()
        {
            var token = Next();
            if (token.Length >= 2 && token[0] == '\'' && token[^1] == '\'') return token[1..^1].Replace("''", "'", StringComparison.Ordinal);
            if (IsNumber(token)) return token;
            throw Error($"expected a quoted value, found '{token}'");
        }

        private string Next() => _at < _tokens.Count ? _tokens[_at++] : throw Error("unexpected end");

        private bool Take(string token)
        {
            if (_at >= _tokens.Count || _tokens[_at] != token) return false;
            _at++;
            return true;
        }

        private bool TakeWord(string word)
        {
            if (_at >= _tokens.Count || !string.Equals(_tokens[_at], word, StringComparison.OrdinalIgnoreCase)) return false;
            _at++;
            return true;
        }

        private void Expect(string token)
        {
            if (!Take(token)) throw Error($"expected '{token}'");
        }

        private FormatException Error(string message) => new($"Row predicate \"{text}\": {message}.");

        private static bool IsNumber(string token) => token.Length > 0 && token.All(char.IsAsciiDigit);

        private static bool IsIdentifier(string token) =>
            token.Length > 0 && (char.IsAsciiLetter(token[0]) || token[0] == '_') && token.All(c => char.IsAsciiLetterOrDigit(c) || c == '_')
            && !new[] { "AND", "OR", "IS", "NOT", "NULL", "IN" }.Contains(token, StringComparer.OrdinalIgnoreCase);

        private static List<string> Tokenise(string text)
        {
            var tokens = new List<string>();
            var i = 0;
            while (i < text.Length)
            {
                var c = text[i];
                if (char.IsWhiteSpace(c)) { i++; continue; }
                if (c == '\'')
                {
                    var j = i + 1;
                    while (j < text.Length && !(text[j] == '\'' && (j + 1 >= text.Length || text[j + 1] != '\''))) j += text[j] == '\'' ? 2 : 1;
                    if (j >= text.Length) throw new FormatException($"Row predicate \"{text}\": unclosed quote.");
                    tokens.Add(text[i..(j + 1)]);
                    i = j + 1;
                    continue;
                }
                if (c == '<' && i + 1 < text.Length && text[i + 1] == '>') { tokens.Add("<>"); i += 2; continue; }
                if (c is '(' or ')' or ',' or '=' or '>') { tokens.Add(c.ToString()); i++; continue; }
                var start = i;
                while (i < text.Length && (char.IsAsciiLetterOrDigit(text[i]) || text[i] == '_')) i++;
                if (i == start) throw new FormatException($"Row predicate \"{text}\": unexpected '{c}'.");
                tokens.Add(text[start..i]);
            }
            return tokens;
        }
    }
}
