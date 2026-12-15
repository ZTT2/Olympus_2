namespace Olympus.Sync.Contracts;

/// <summary>The limits of nested site groups (table HealthSystems), the same in the app and on the sync service.</summary>
public static class SiteGroupLimits
{
    /// <summary>The most levels of groups, the top one included.</summary>
    public const int MaxLevels = 5;
}
