using System;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Olympus_2.Data;

namespace Olympus_2.Services.Imaging;

/// <summary>An account's Phantom analysis choices: the criteria table (key@version) and the baseline tolerances.</summary>
public sealed record PhantomAnalysisChoices(string? CriteriaKey, decimal? NoiseTolerancePercent, decimal? ResolutionToleranceLpPerCm);

/// <summary>Keeps each account's Phantom analysis choices in <see cref="AppSettings"/> ("PhantomAnalysis.&lt;user id&gt;.…").</summary>
public static class PhantomAnalysisChoicesStore
{
    private static string? Prefix => GlobalConfig.currentUser?.UserId is { } id ? $"PhantomAnalysis.{id}." : null;

    /// <summary>The signed-in account's choices; empty when no one is signed in or they cannot be read (logged).</summary>
    public static PhantomAnalysisChoices Load()
    {
        if (Prefix is not { } prefix) return new PhantomAnalysisChoices(null, null, null);
        try
        {
            return new PhantomAnalysisChoices(AppSettings.Get(prefix + "Criteria"), Number(AppSettings.Get(prefix + "NoiseTolerance")),
                Number(AppSettings.Get(prefix + "ResolutionTolerance")));
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the phantom analysis settings.", e);
            return new PhantomAnalysisChoices(null, null, null);
        }
    }

    /// <summary>Keeps the signed-in account's choices (nothing when no one is signed in; a failure is logged).</summary>
    public static void Save(PhantomAnalysisChoices choices)
    {
        if (Prefix is not { } prefix) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, prefix + "Criteria", choices.CriteriaKey);
            AppSettings.Set(connection, prefix + "NoiseTolerance", choices.NoiseTolerancePercent?.ToString(CultureInfo.InvariantCulture));
            AppSettings.Set(connection, prefix + "ResolutionTolerance", choices.ResolutionToleranceLpPerCm?.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the phantom analysis settings.", e);
        }
    }

    private static decimal? Number(string? s) => decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
