using System;
using System.Text.Json;
using Olympus.Simulation.Pipeline;

namespace Olympus_2.Services.Simulation;

/// <summary>
/// The physics version a study was acquired with (its fingerprint's <c>physicsVersion</c>) against this copy of Olympus's
/// (<see cref="PhysicsDataVersion.PhysicsVersion"/>), M08-1. Reconstruct… runs the pipeline against the stage cache, whose keys contain the
/// physics version, so after a change every stage is computed again: a new acquisition with the study's seed, not its stored projections.
/// The Reconstruct dialog says so before it starts and the new series carries the same words in its Image Comments.
/// </summary>
public static class SimulationPhysicsVersion
{
    /// <summary>The study's physics version differs from this copy of Olympus's.</summary>
    public const string EarlierMessage =
        "This study was acquired with an earlier physics version; the new series will be computed from a new acquisition.";

    /// <summary>The study's fingerprint has no physics version (acquired before Olympus recorded it).</summary>
    public const string UnrecordedMessage =
        "This study's physics version was not recorded (it was acquired before Olympus kept it), so the new series may be computed from a new acquisition.";

    /// <summary>The physics version in <paramref name="fingerprintJson"/>; null when it has none or can't be read.</summary>
    public static string? Recorded(string? fingerprintJson)
    {
        if (string.IsNullOrWhiteSpace(fingerprintJson)) return null;
        try
        {
            using var doc = JsonDocument.Parse(fingerprintJson);
            return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("physicsVersion", out var v)
                                                                       && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// What Reconstruct… says before it starts: <see cref="EarlierMessage"/> when the recorded version differs from this copy's,
    /// <see cref="UnrecordedMessage"/> when the fingerprint has none, null when they agree or the study has no fingerprint.
    /// </summary>
    public static string? Notice(string? fingerprintJson)
    {
        if (string.IsNullOrWhiteSpace(fingerprintJson)) return null;
        return Recorded(fingerprintJson) switch
        {
            null => UnrecordedMessage,
            var v when string.Equals(v, PhysicsDataVersion.PhysicsVersion, StringComparison.Ordinal) => null,
            _ => EarlierMessage,
        };
    }
}
