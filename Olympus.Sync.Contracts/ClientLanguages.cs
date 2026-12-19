using System.Text.Json.Nodes;

namespace Olympus.Sync.Contracts;

/// <summary>
/// The languages of the client pages (B3.10): the web client and Daily QC. An account's own choice is <c>Users.Language</c> (null: English); the
/// account sets it itself, or an administrator does. Physicist screens stay English. More languages follow by adding a code here and its text file
/// in <c>Olympus.Look/Text</c>.
/// </summary>
public static class ClientLanguages
{
    public const string Column = "Language";
    public const string English = "en", Spanish = "es";

    /// <summary>The codes with their names in their own language, English first.</summary>
    public static IReadOnlyList<(string Code, string Name)> All { get; } = [(English, "English"), (Spanish, "Español")];

    public static bool IsKnown(string? code) => code is not null && All.Any(l => l.Code == code);

    /// <summary>The language to show for a stored value: a known code, else English.</summary>
    public static string Of(string? stored) => IsKnown(stored) ? stored! : English;

    /// <summary>True when a synced <c>Users</c> row's value is empty or a known code (the sync service refuses anything else).</summary>
    public static bool IsValidValue(JsonNode? value) =>
        value is null || (value is JsonValue v && v.TryGetValue<string>(out var s) && (s.Length == 0 || IsKnown(s)));
}
