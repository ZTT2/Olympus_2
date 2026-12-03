namespace Olympus.SyncService.Accounts;

/// <summary>
/// Account access levels, by the names the desktop app shows (<c>AccessLevels.Names</c>). The app stores the level as a number
/// (<c>Users.AccessLevel</c>: 0 administrator, 1 physicist, 2 client, 3 trainee), and that number is what a pushed <c>Users</c> record
/// carries; <see cref="FromPayload"/> reads either form (D164).
/// </summary>
public static class AccessLevel
{
    public const string Administrator = "Administrator";
    public const string Physicist = "Physicist";
    public const string Client = "Client";

    /// <summary>Education and training only (D163); pushes and pulls by the same owner and site rules as a client (no sites).</summary>
    public const string Trainee = "Trainee";

    public static bool IsValid(string? level) => level is Administrator or Physicist or Client or Trainee;

    /// <summary>The level a <c>Users</c> payload names: the app's number (0, 1, 2, 3) or a name; null for anything else.</summary>
    public static string? FromPayload(System.Text.Json.Nodes.JsonNode? node)
    {
        if (node is not System.Text.Json.Nodes.JsonValue value) return null;
        if (value.TryGetValue<string>(out var name)) return IsValid(name) ? name : null;
        return value.TryGetValue<long>(out var number) ? number switch
        {
            0 => Administrator,
            1 => Physicist,
            2 => Client,
            3 => Trainee,
            _ => null
        } : null;
    }

    /// <summary>Administrators and physicists: they may push everything and pull everything (design §10.2).</summary>
    public static bool IsStaff(string? level) => level is Administrator or Physicist;
}
