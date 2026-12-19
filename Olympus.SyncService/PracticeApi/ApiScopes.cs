namespace Olympus.SyncService.PracticeApi;

/// <summary>
/// What a practice API token may read (B3.30). Each endpoint of <c>/api/v1/</c> needs one scope; a token carries the ones the
/// administrator ticked. Read-only: there is no scope that writes.
/// </summary>
public static class ApiScopes
{
    /// <summary><c>GET /api/v1/sites</c>: the sites in use (name, facility, city, state).</summary>
    public const string Sites = "sites";

    /// <summary><c>GET /api/v1/units</c>: the units of those sites (modality, make, model, serial, room, service status).</summary>
    public const string Units = "units";

    /// <summary><c>GET /api/v1/due</c>: each unit's due state, last test day and next due day.</summary>
    public const string Due = "due";

    /// <summary><c>GET /api/v1/results/last</c>: each unit's latest completed test (day, type, overall result, signed or not).</summary>
    public const string Results = "results";

    public static IReadOnlyList<string> All { get; } = [Sites, Units, Due, Results];

    /// <summary>The known scopes of a stored or sent list, in <see cref="All"/>'s order, each once.</summary>
    public static IReadOnlyList<string> Parse(string? text) =>
        Normalise((text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) ?? [];

    /// <summary>The scopes in <see cref="All"/>'s order, each once; null when one is not known or none is given.</summary>
    public static IReadOnlyList<string>? Normalise(IEnumerable<string?>? scopes)
    {
        var given = (scopes ?? []).Select(s => s?.Trim().ToLowerInvariant()).ToList();
        if (given.Count == 0 || given.Any(s => s is null || !All.Contains(s))) return null;
        return All.Where(given.Contains).ToList();
    }
}
