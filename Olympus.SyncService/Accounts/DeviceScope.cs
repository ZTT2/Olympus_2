namespace Olympus.SyncService.Accounts;

/// <summary>
/// <c>Devices.ScopeState</c>: the scope reset of one client computer (§6.5, Q77). Each computer holds its own copy, so each has its own state, and a
/// reset that stopped half-way is asked for again until its last page was read.
/// </summary>
public static class DeviceScope
{
    /// <summary>The computer holds what it may hold.</summary>
    public const int Done = 0;

    /// <summary>It must pull from the start and drop the rest.</summary>
    public const int Required = 1;

    /// <summary>It has begun to.</summary>
    public const int Begun = 2;
}
