using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Lucide.Avalonia;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>The study header's one Primary action, chosen by the simulated study state (plan §3.4).</summary>
public enum StudyPrimary
{
    /// <summary>No Primary (Running: Cancel is an Outline button in the job strip).</summary>
    None,
    /// <summary>Draft: Acquire.</summary>
    Acquire,
    /// <summary>Complete: Export DICOM….</summary>
    ExportDicom,
    /// <summary>Failed: Retry.</summary>
    Retry,
    /// <summary>Interrupted, or Complete with its reconstruction files missing and no raw data: Acquire Again.</summary>
    AcquireAgain,
    /// <summary>Complete with its reconstruction files missing but its raw data on this computer: Reconstruct….</summary>
    Reconstruct
}

/// <summary>A status chip: its word, its static icon and its tone (one of the <c>Border.StatusBadge</c> classes).</summary>
public sealed record StudyStateChip(string Label, LucideIconKind Icon, string Tone)
{
    public bool IsNeutral => Tone == StudyStates.Neutral;
    public bool IsInfo => Tone == StudyStates.Info;
    public bool IsPass => Tone == StudyStates.Pass;
    public bool IsWarning => Tone == StudyStates.Warning;
    public bool IsFail => Tone == StudyStates.Fail;
}

/// <summary>One part of a study's recipe line and the Set-up section it opens.</summary>
public sealed record RecipePart(string Text, string Section, string Tip);

/// <summary>How a simulated study state looks and which Primary it offers (glossary: Simulated study state).</summary>
public static class StudyStates
{
    public const string Neutral = "Neutral";
    public const string Info = "Info";
    public const string Pass = "Pass";
    public const string Warning = "Warning";
    public const string Fail = "Fail";

    /// <summary>The Set-up sections a recipe part opens (the Set-up panel arrives in step 6.5a).</summary>
    public const string PhantomSection = "Phantom";
    public const string UnitSection = "Unit";
    public const string PhysicsSection = "Physics";
    public const string TechniqueSection = "Technique";
    public const string ReconstructionSection = "Reconstruction";

    /// <summary>The status chip of a state: the glossary's word, a static icon, and the tone of plan §3.4.</summary>
    public static StudyStateChip ChipFor(SimulatedStudyState state) => state switch
    {
        SimulatedStudyState.Draft => new("Draft", LucideIconKind.Pencil, Neutral),
        SimulatedStudyState.Running => new("Running", LucideIconKind.Loader, Info),
        SimulatedStudyState.Complete => new("Complete", LucideIconKind.CircleCheck, Pass),
        SimulatedStudyState.Failed => new("Failed", LucideIconKind.TriangleExclamationPoint, Fail),
        _ => new("Interrupted", LucideIconKind.TriangleExclamationPoint, Warning),
    };

    /// <summary>A Complete study whose default reconstruction's folder is gone (plan §3.4: warning · file-x).</summary>
    public static StudyStateChip FilesMissingChip { get; } = new("Reconstruction files missing", LucideIconKind.FileX, Warning);

    /// <summary>The header's Primary by state: Draft Acquire, Running none, Complete Export DICOM…, Failed Retry, Interrupted Acquire Again.</summary>
    public static StudyPrimary PrimaryFor(SimulatedStudyState state) => state switch
    {
        SimulatedStudyState.Draft => StudyPrimary.Acquire,
        SimulatedStudyState.Running => StudyPrimary.None,
        SimulatedStudyState.Complete => StudyPrimary.ExportDicom,
        SimulatedStudyState.Failed => StudyPrimary.Retry,
        _ => StudyPrimary.AcquireAgain,
    };

    /// <summary>The label of a Primary (Title Case; an ellipsis where a dialog follows).</summary>
    public static string LabelFor(StudyPrimary primary) => primary switch
    {
        StudyPrimary.Acquire => "Acquire",
        StudyPrimary.ExportDicom => "Export DICOM…",
        StudyPrimary.Retry => "Retry",
        StudyPrimary.AcquireAgain => "Acquire Again",
        StudyPrimary.Reconstruct => "Reconstruct…",
        _ => string.Empty,
    };

    /// <summary>The key shown on the Primary (SRD-06): the study screen's own key for that action, or null when it has none.</summary>
    public static string? KeyFor(StudyPrimary primary) => primary switch
    {
        StudyPrimary.Acquire => "Ctrl+Enter",
        StudyPrimary.Reconstruct => "Ctrl+R",
        _ => null,
    };

    /// <summary>
    /// The recipe line of a study (plan §3.2): phantom · simulated unit · kV · mAs · quality, each opening its Set-up section. The
    /// technique parts come from the stored set-up (the unit's defaults where it stores none); they are left out when the study's
    /// simulated unit can't be read.
    /// </summary>
    public static IReadOnlyList<RecipePart> RecipeOf(SimulatedStudy study)
    {
        var phantom = PhantomNameOf(study);
        var unit = UnitNameOf(study);
        var quality = study.Quality.ToString();
        var parts = new List<RecipePart>
        {
            new(phantom, PhantomSection, "Synthetic phantom: open it in Set-up"),
            new(unit, UnitSection, "Simulated unit: open it in Set-up"),
        };
        var technique = TechniqueOf(study);
        if (technique is { } settings)
        {
            parts.Add(new(string.Create(CultureInfo.CurrentCulture, $"{settings.Kv:0.#} kV"), TechniqueSection, "Tube voltage: open Technique in Set-up"));
            parts.Add(new(string.Create(CultureInfo.CurrentCulture, $"{settings.MAs:0.#} mAs"), TechniqueSection, "Tube current-time product: open Technique in Set-up"));
        }
        parts.Add(new(quality, PhysicsSection, "Simulation quality: open Physics in Set-up"));
        // plan step 8.7: an iterative default reconstruction names its method and strength ("SAFIRE-style 3")
        if (technique is { } recon && IterativeMethods.IsIterative(recon.Method))
            parts.Add(new(IterativeMethods.Summary(recon.Method, recon.IrStrength), ReconstructionSection, "Reconstruction method: open Default reconstruction in Set-up"));
        if (LimitedKernelOf(study) is { } limited)
            parts.Add(new(limited, ReconstructionSection, "Limited kernel: open Default reconstruction in Set-up"));
        return parts;
    }

    /// <summary>
    /// A limited kernel's sentence for the recipe line (step 6.7f): the acquisition's fingerprint's when it has one for the set-up's kernel, else
    /// the calibration's analytic step for the set-up; null when the kernel is not limited (or the set-up can't be read).
    /// </summary>
    private static string? LimitedKernelOf(SimulatedStudy study)
    {
        if (TechniqueOf(study) is not { } settings) return null;
        if (KernelDetails.LimitedSentenceIn(study.FingerprintJson) is { } recorded) return recorded;
        return KernelDetails.LimitedSentence(study, settings);
    }

    private static StudySettings? TechniqueOf(SimulatedStudy study)
    {
        try
        {
            return SimulationRequestMapper.Settings(study);
        }
        catch (System.InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// The detail line of a study row: "phantom · simulated unit", the first two parts of <see cref="RecipeOf"/>. Built from the two
    /// names only (WP-23): the recipe's set-up parts read the whole phantom, which the list does not need.
    /// </summary>
    public static string DetailOf(SimulatedStudy study) => $"{PhantomNameOf(study)} · {UnitNameOf(study)}";

    private static string PhantomNameOf(SimulatedStudy study) => NameIn(study.PhantomSnapshotJson) ?? study.BuiltInPhantomKey ?? "Synthetic phantom";

    private static string UnitNameOf(SimulatedStudy study) => NameIn(study.UnitSnapshotJson) ?? study.BuiltInUnitKey ?? "Simulated unit";

    /// <summary>The created day as the lists show it.</summary>
    public static string CreatedText(SimulatedStudy study) =>
        study.CreatedAt.ToLocalTime().ToString("d MMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>The <c>name</c> of a snapshot (the library's phantom or simulated unit JSON), or null when it has none.</summary>
    internal static string? NameIn(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var property in document.RootElement.EnumerateObject())
                if (property.NameEquals("name") || property.NameEquals("Name"))
                    return property.Value.ValueKind == JsonValueKind.String && property.Value.GetString() is { Length: > 0 } name ? name : null;
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

