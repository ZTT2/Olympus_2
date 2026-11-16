using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;
using SiemensName = Olympus.Simulation.Physics.Ct.ReconKernels.KernelName;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// The kernel's lines outside the KernelPicker (step 6.7f, Siemens-kernels addendum §3): the Details tab's kernel rows from a
/// reconstruction's fingerprint (kernel, decode line, nominal, target and reached 50 % and 10 % MTF at the isocentre, filter peak gain),
/// and a limited kernel's sentence ("Br69: this unit reaches 50 % MTF at 7.5 lp/cm (Br69 aims at 8.7)") for the recipe line, the
/// reconstruction row and Details. Pure apart from a per-process cache of the analytic step.
/// </summary>
public static class KernelDetails
{
    private static readonly ConcurrentDictionary<string, KernelCalibration> Analytic = new(StringComparer.Ordinal);

    /// <summary>The set-up's kernel's limited sentence on its unit (the calibration's analytic step); null when it is not limited or can't be read.</summary>
    public static string? LimitedSentence(SimulatedStudy study, StudySettings settings)
    {
        ArgumentNullException.ThrowIfNull(study);
        ArgumentNullException.ThrowIfNull(settings);
        try
        {
            if (Olympus.Simulation.Physics.Ct.FbpKernel.TryByName(settings.Kernel) is not null) return null;
            var unit = SimulationRequestMapper.WithSetup(SimulationRequestMapper.Unit(study), settings);
            if (SimulationRequestMapper.KernelOf(settings.Kernel, unit) is not SiemensStyleKernel kernel) return null;
            var system = KernelPickerViewModel.SystemOf(unit, SimulationRequestMapper.RecipeFor(settings.Quality, settings.Physics));
            var calibration = Analytic.GetOrAdd(KernelCalibrator.KeyText(kernel, system), _ => KernelCalibrator.Analytic(kernel, system));
            return calibration.LimitedSentence;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The limited sentence in a fingerprint's kernel part (its reached and target ρ50); null when it is not limited or there is none.</summary>
    public static string? LimitedSentenceIn(string? fingerprintJson) =>
        Read(fingerprintJson) is { Limited: true } k ? Sentence(k.ShortName, k.Reached50, k.Target50) : null;

    /// <summary>"Br69: this unit reaches 50 % MTF at 7.5 lp/cm (Br69 aims at 8.7)".</summary>
    public static string Sentence(string shortName, double reached50, double target50) => string.Create(CultureInfo.CurrentCulture,
        $"{shortName}: this unit reaches 50 % MTF at {reached50:0.0} lp/cm ({shortName} aims at {target50:0.0})");

    /// <summary>The Details tab's kernel rows from a fingerprint; empty when it has no kernel part (OS-SART) or can't be read.</summary>
    public static IReadOnlyList<DetailRow> Rows(string? fingerprintJson)
    {
        if (Read(fingerprintJson) is not { } k) return [];
        var c = CultureInfo.CurrentCulture;
        var rows = new List<DetailRow>();
        if (!k.IsSiemensStyle)
        {
            rows.Add(new("Kernel", $"{k.Name} (generic)"));
            if (double.IsFinite(k.Reached50)) rows.Add(new("50 % MTF", string.Create(c, $"reached {k.Reached50:0.0} lp/cm at the isocentre")));
            if (double.IsFinite(k.Reached10)) rows.Add(new("10 % MTF", string.Create(c, $"reached {k.Reached10:0.0} lp/cm at the isocentre")));
            return rows;
        }
        rows.Add(new("Kernel", $"{k.Name} (Siemens-style)"));
        var parsed = SiemensName.Parse(k.Name);
        if (parsed.DecodeLines.Count > 0) rows.Add(new("Decode line", string.Join(" / ", parsed.DecodeLines)));
        if (parsed.Kernel?.ScanMode is not null) rows.Add(new("Scan mode", SiemensName.ScanModeNote));
        rows.Add(new("50 % MTF", string.Create(c, $"nominal {k.Nominal50:0.0} (Siemens table) · target {k.Target50:0.0} · reached {k.Reached50:0.0} lp/cm at the isocentre")));
        var target10 = parsed.Kernel is { } name && SiemensStyleKernels.IsOffered(name) ? SiemensStyleKernels.Target(name).Rho10LpPerCm : double.NaN;
        rows.Add(new("10 % MTF", double.IsFinite(target10)
            ? string.Create(c, $"target {target10:0.0} · reached {k.Reached10:0.0} lp/cm at the isocentre")
            : string.Create(c, $"reached {k.Reached10:0.0} lp/cm at the isocentre")));
        if (double.IsFinite(k.PeakGain)) rows.Add(new("Filter peak gain", string.Create(c, $"{k.PeakGain:0.00}")));
        if (k.Limited) rows.Add(new("Limited kernel", Sentence(k.ShortName, k.Reached50, k.Target50)));
        rows.Add(new("Note", SiemensName.MeasuredScannersNote + " Olympus approximations of Siemens kernels, not Siemens' filters."));
        return rows;
    }

    /// <summary>A fingerprint's kernel part (<c>reconKernel</c>).</summary>
    private sealed record KernelPart(string Name, bool IsSiemensStyle, string ShortName, double Nominal50, double Target50, double Reached50, double Reached10,
        double PeakGain, bool Limited);

    private static KernelPart? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("reconKernel", out var k) || k.ValueKind != JsonValueKind.Object)
                return null;
            var name = k.TryGetProperty("name", out var n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? string.Empty : string.Empty;
            var siemens = k.TryGetProperty("family", out var f) && f.ValueKind == JsonValueKind.String && f.GetString() == "siemens-style";
            var shortName = SiemensName.Parse(name).Kernel?.ShortName ?? name;
            return new KernelPart(name, siemens, shortName, Number(k, "nominalRho50LpPerCm"), Number(k, "targetRho50LpPerCm"), Number(k, "reachedRho50LpPerCm"),
                Number(k, "reachedRho10LpPerCm"), Number(k, "peakGain"), k.TryGetProperty("limited", out var l) && l.ValueKind == JsonValueKind.True);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static double Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : double.NaN;
}
