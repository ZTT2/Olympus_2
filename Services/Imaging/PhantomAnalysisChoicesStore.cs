using System;
using System.Collections.Generic;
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

    /// <summary>The account's Show history switch of the analysis results (DCM.07); on when unset, no one is signed in or it cannot be read.</summary>
    public static bool LoadShowHistory() => LoadSwitch("ShowHistory");

    /// <summary>Keeps the account's Show history switch (nothing when no one is signed in; a failure is logged).</summary>
    public static void SaveShowHistory(bool on) => SaveSwitch("ShowHistory", on);

    /// <summary>The account's Analyse phantoms after import switch of the DICOM Viewer (DCM.09); on when unset.</summary>
    public static bool LoadAnalyseAfterImport() => LoadSwitch("AnalyseAfterImport");

    /// <summary>Keeps the account's Analyse phantoms after import switch.</summary>
    public static void SaveAnalyseAfterImport(bool on) => SaveSwitch("AnalyseAfterImport", on);

    /// <summary>The option values the account last applied with analyzer <paramref name="analyzerId"/> (B4.05: the grid phantom's definition), or null.</summary>
    public static IReadOnlyDictionary<string, double>? LoadOptions(string analyzerId)
    {
        if (Prefix is not { } prefix) return null;
        try
        {
            return AppSettings.Get(prefix + "Options." + analyzerId) is { Length: > 0 } json
                ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, double>>(json) : null;
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException or System.Text.Json.JsonException)
        {
            LogService.Warn("Could not read the phantom analysis options.", e);
            return null;
        }
    }

    /// <summary>Keeps the option values the account applied with analyzer <paramref name="analyzerId"/> (nothing when no one is signed in; a failure is logged).</summary>
    public static void SaveOptions(string analyzerId, IReadOnlyDictionary<string, double> options)
    {
        if (Prefix is not { } prefix) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, prefix + "Options." + analyzerId, System.Text.Json.JsonSerializer.Serialize(options));
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the phantom analysis options.", e);
        }
    }

    private static bool LoadSwitch(string name)
    {
        if (Prefix is not { } prefix) return true;
        try
        {
            return AppSettings.Get(prefix + name) != "0";
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not read the phantom analysis settings.", e);
            return true;
        }
    }

    private static void SaveSwitch(string name, bool on)
    {
        if (Prefix is not { } prefix) return;
        try
        {
            using var connection = Db.Open();
            AppSettings.Set(connection, prefix + name, on ? "1" : "0");
        }
        catch (Exception e) when (e is SqliteException or InvalidOperationException)
        {
            LogService.Warn("Could not keep the phantom analysis settings.", e);
        }
    }

    private static decimal? Number(string? s) => decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;
}
