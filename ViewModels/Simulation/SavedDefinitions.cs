using System;
using System.IO;
using System.Text.Json;
using Olympus.Simulation.Phantoms;
using Olympus_2.Services;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// Reads a saved phantom or simulated unit definition for a list. A definition this version can't read is left out and logged once;
/// one saved by a newer Olympus (a schema version above this build's) is counted so a dialog can say so.
/// </summary>
internal static class SavedDefinitions
{
    /// <summary>The definition, or null when it is malformed or saved by a newer version (<paramref name="newer"/> is true for the latter).</summary>
    public static T? TryRead<T>(string json, Func<string, T> read, string kind, string name, out bool newer) where T : class
    {
        newer = false;
        try
        {
            return read(json);
        }
        catch (SchemaVersionException e)
        {
            newer = true;
            return Skipped<T>(kind, name, e);
        }
        catch (InvalidDataException e)
        {
            return Skipped<T>(kind, name, e);
        }
        catch (JsonException e)
        {
            return Skipped<T>(kind, name, e);
        }
    }

    /// <summary>The note naming how many saved definitions a newer version wrote and this one leaves out; null for none.</summary>
    public static string? NewerNote(int phantoms, int units)
    {
        if (phantoms + units == 0) return null;
        var parts = new System.Collections.Generic.List<string>();
        if (phantoms > 0) parts.Add(phantoms == 1 ? "1 saved phantom" : $"{phantoms} saved phantoms");
        if (units > 0) parts.Add(units == 1 ? "1 saved simulated unit" : $"{units} saved simulated units");
        return $"{string.Join(" and ", parts)} {(phantoms + units == 1 ? "was" : "were")} made by a newer version of Olympus and can't be offered here. Update Olympus to use them.";
    }

    private static T? Skipped<T>(string kind, string name, Exception e) where T : class
    {
        LogService.Warn($"The saved {kind} '{name}' can't be read by this version and is not listed", e);
        return null;
    }
}
