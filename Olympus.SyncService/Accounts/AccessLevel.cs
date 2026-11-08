namespace Olympus.SyncService.Accounts;

/// <summary>Account access levels, by the names the desktop app stores (<c>AccessLevels.Names</c>).</summary>
public static class AccessLevel
{
    public const string Administrator = "Administrator";
    public const string Physicist = "Physicist";
    public const string Client = "Client";

    public static bool IsValid(string? level) => level is Administrator or Physicist or Client;

    /// <summary>Administrators and physicists: they may push everything and pull everything (design §10.2).</summary>
    public static bool IsStaff(string? level) => level is Administrator or Physicist;
}
