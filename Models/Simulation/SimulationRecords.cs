using System;

namespace Olympus_2.Models.Simulation;

/// <summary>The four workspaces of the simulation study screen (glossary: Workspace (simulation)); stored by name.</summary>
public enum SimulationLayout
{
    /// <summary>Ribbon console (the default).</summary>
    Ribbon,
    /// <summary>Pipeline canvas.</summary>
    Pipeline,
    /// <summary>Instrument console.</summary>
    Instrument,
    /// <summary>Teaching notebook.</summary>
    Notebook
}

/// <summary>Simulation quality (glossary): Preview is fast and approximate, Realistic is full physics; stored by name.</summary>
public enum SimulationQuality
{
    Preview,
    Realistic
}

/// <summary>Where a simulated study is in its life; stored by name.</summary>
public enum SimulatedStudyState
{
    /// <summary>Being set up; autosaved, not audited.</summary>
    Draft,
    /// <summary>Acquire was pressed: the acquisition job is queued or running.</summary>
    Running,
    /// <summary>The acquisition finished; raw data is in the simulation cache.</summary>
    Complete,
    /// <summary>The acquisition stopped with an error (see <see cref="SimulatedStudy.Error"/>).</summary>
    Failed,
    /// <summary>Olympus closed while the acquisition was running (set at the next start-up); it can be acquired again.</summary>
    Interrupted
}

/// <summary>The kind of a study group (glossary: Study group); stored by name.</summary>
public enum StudyGroupKind
{
    /// <summary>A/B comparison: one physics toggle differs.</summary>
    Compare,
    /// <summary>One parameter varies over several studies.</summary>
    Sweep
}

/// <summary>A user-saved synthetic phantom, a row of <c>Phantoms</c>. The definition is the library's phantom JSON.</summary>
public sealed class Phantom
{
    public int Id { get; set; }
    public string? Uid { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>The <c>key@version</c> of the built-in synthetic phantom this one was copied from, if any.</summary>
    public string? BasedOnKey { get; set; }

    public string DefinitionJson { get; set; } = "{}";
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ModifiedAt { get; set; }
}

/// <summary>A user-saved simulated unit, a row of <c>SimulatedUnits</c>. Never a unit of a site.</summary>
public sealed class SimulatedUnit
{
    public int Id { get; set; }
    public string? Uid { get; set; }
    public string Name { get; set; } = string.Empty;

    /// <summary>The simulated unit's modality name (the library's <c>SimulatedUnitModality</c>).</summary>
    public string Modality { get; set; } = string.Empty;

    /// <summary>The <c>key@version</c> of the built-in simulated unit this one was copied from, if any.</summary>
    public string? BasedOnKey { get; set; }

    /// <summary>The real unit (<c>Units.ID</c>) it was based on; cleared when that unit is deleted.</summary>
    public int? SourceUnitId { get; set; }

    /// <summary>How the real unit was named when this was based on it (make, model, serial number); kept after the unit is deleted.</summary>
    public string? SourceLabel { get; set; }

    public string ParametersJson { get; set; } = "{}";
    public string PhysicsJson { get; set; } = "{}";
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime ModifiedAt { get; set; }
}

/// <summary>One account's simulation preferences, the row of <c>UserSimulationSettings</c> (defaults when it has none).</summary>
public sealed record UserSimulationSettings(SimulationLayout Layout, bool AutoPreview, string? LastTab, bool LayoutHintSeen)
{
    /// <summary>What an account that never changed anything gets: the Ribbon console, Preview Image on, no hint seen.</summary>
    public static UserSimulationSettings Default { get; } = new(SimulationLayout.Ribbon, AutoPreview: true, LastTab: null, LayoutHintSeen: false);
}

/// <summary>
/// A simulated study, a row of <c>SimulatedStudies</c> (local only, D90). It keeps snapshots of its phantom and simulated
/// unit; at most one of <see cref="PhantomId"/> / <see cref="BuiltInPhantomKey"/> (and of <see cref="SimulatedUnitId"/> /
/// <see cref="BuiltInUnitKey"/>) is set, exactly one when the study is created.
/// </summary>
public sealed class SimulatedStudy
{
    public int Id { get; set; }
    public string Uid { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int? PhantomId { get; set; }
    public string? BuiltInPhantomKey { get; set; }
    public string PhantomSnapshotJson { get; set; } = "{}";
    public int? SimulatedUnitId { get; set; }
    public string? BuiltInUnitKey { get; set; }
    public string UnitSnapshotJson { get; set; } = "{}";

    /// <summary>The phantom placement (library <c>PhantomPlacement</c>) as JSON.</summary>
    public string PlacementJson { get; set; } = "{}";

    public string ParametersJson { get; set; } = "{}";
    public string PhysicsJson { get; set; } = "{}";
    public SimulationQuality Quality { get; set; } = SimulationQuality.Realistic;
    public long Seed { get; set; }
    public string? FingerprintJson { get; set; }
    public string? GroupUid { get; set; }
    public StudyGroupKind? GroupKind { get; set; }
    public string? GroupRole { get; set; }
    public string? Notes { get; set; }
    public SimulatedStudyState State { get; set; } = SimulatedStudyState.Draft;
    public string? Error { get; set; }

    /// <summary>Size of the raw data in the simulation cache, bytes.</summary>
    public long RawBytes { get; set; }

    /// <summary>True for a demonstration study (a shipped simulated study).</summary>
    public bool IsDemo { get; set; }

    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public double? DurationSeconds { get; set; }
}

/// <summary>A reconstruction (simulated), a row of <c>SimulationReconstructions</c>: an immutable DICOM series of a study.</summary>
public sealed class SimulationReconstruction
{
    public int Id { get; set; }
    public string Uid { get; set; } = string.Empty;
    public int StudyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ParametersJson { get; set; } = "{}";

    /// <summary>The portable folder under Assets, <c>Simulation/Studies/&lt;reconstruction Uid&gt;</c>.</summary>
    public string Path { get; set; } = string.Empty;

    public bool IsDefault { get; set; }
    public long SizeBytes { get; set; }
    public int FileCount { get; set; }
    public DateTime CreatedAt { get; set; }
}
