using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Avalonia.Markup.Xaml;

namespace Olympus.Look;

/// <summary>
/// The text of the client pages (B3.10): the web client and Daily QC, in the language of the signed-in client account. Each language is one JSON
/// file in <c>Olympus.Look/Text</c> (<c>client.en.json</c>, <c>client.es.json</c>; key to text), embedded, so a new language is a new file and its
/// code in <c>ClientLanguages</c>. A key a language lacks shows the English text; an unknown key shows itself. Physicist screens never use it.
/// No reflection: the files are read with <see cref="JsonDocument"/>, so the trimmed browser build keeps working.
/// </summary>
public static class ClientText
{
    public const string English = "en";

    private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Loaded = new(StringComparer.Ordinal);
    private static readonly object Gate = new();

    /// <summary>The language shown now (a code such as <c>es</c>); English until <see cref="Use"/> picks another.</summary>
    public static string Language { get; private set; } = English;

    /// <summary>Raised after <see cref="Language"/> changed: pages built from the text build again.</summary>
    public static event EventHandler? Changed;

    /// <summary>The codes there is a text file for.</summary>
    public static IReadOnlyList<string> Available { get; } = [English, "es"];

    /// <summary>Shows <paramref name="code"/> from now on (unknown or null: English). True when that changed the language.</summary>
    public static bool Use(string? code)
    {
        var next = code is not null && Available.Contains(code) ? code : English;
        if (next == Language) return false;
        Language = next;
        Changed?.Invoke(null, EventArgs.Empty);
        return true;
    }

    /// <summary>The text of <paramref name="key"/> in the current language.</summary>
    public static string Get(string key) =>
        Table(Language).TryGetValue(key, out var text) || Table(English).TryGetValue(key, out text) ? text : key;

    /// <summary>The text of <paramref name="key"/> with its {0}, {1}… filled in.</summary>
    public static string Format(string key, params object?[] args) => string.Format(CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>The text of <paramref name="key"/> in the language <paramref name="code"/>, whatever is shown now (tests, previews).</summary>
    public static string In(string code, string key) =>
        Table(code).TryGetValue(key, out var text) || Table(English).TryGetValue(key, out text) ? text : key;

    /// <summary>"<paramref name="count"/> one" or "<paramref name="count"/> many": the key <c>Count.X</c> for 1, <c>Count.Xs</c> otherwise.</summary>
    public static string Count(int count, string oneKey, string manyKey) =>
        Format(count == 1 ? oneKey : manyKey, count.ToString(CultureInfo.InvariantCulture));

    /// <summary>"8 Nov 2026" with the current language's month names (the browser build has no culture data).</summary>
    public static string Date(DateOnly date) => $"{date.Day} {Month(date.Month)} {date.Year}";

    /// <summary>"Sun 8 Nov 2026" with the current language's day and month names.</summary>
    public static string LongDate(DateOnly date) => $"{Part("Date.Days", (int)date.DayOfWeek)} {Date(date)}";

    /// <summary>"8 Nov" with the current language's month name.</summary>
    public static string DayMonth(DateTime time) => $"{time.Day} {Month(time.Month)}";

    private static string Month(int month) => Part("Date.Months", month - 1);

    private static string Part(string key, int index)
    {
        var parts = Get(key).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return index < parts.Length ? parts[index] : (index + 1).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Every key of a language's file (tests: each language has the English keys).</summary>
    public static IReadOnlyDictionary<string, string> Table(string code)
    {
        lock (Gate)
        {
            if (Loaded.TryGetValue(code, out var table)) return table;
            var read = new Dictionary<string, string>(StringComparer.Ordinal);
            using var stream = typeof(ClientText).Assembly.GetManifestResourceStream($"Olympus.Look.Text.client.{code}.json");
            if (stream is not null)
            {
                using var document = JsonDocument.Parse(stream);
                foreach (var property in document.RootElement.EnumerateObject())
                    if (property.Value.ValueKind == JsonValueKind.String) read[property.Name] = property.Value.GetString()!;
            }
            Loaded[code] = read;
            return read;
        }
    }
}

/// <summary><c>{look:Text Key}</c> in a client page's XAML: the key's text in the current language, read when the view is built.</summary>
public sealed class TextExtension(string key) : MarkupExtension
{
    public string Key { get; } = key;

    public override object ProvideValue(IServiceProvider serviceProvider) => ClientText.Get(Key);
}
