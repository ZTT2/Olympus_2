using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Olympus.Simulation.Phantoms;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// A row of the Simulated Units tab: a built-in simulated unit (read-only) or a saved one, its definition and physics defaults, and
/// whether it starts its group (Built-in, Mine) so the list draws the group's heading above it.
/// </summary>
public sealed class SimulatedUnitRow
{
    public SimulatedUnitRow(SimulatedUnitDefinition definition, string json, SimulatedUnitPhysics physics, SimulatedUnit? saved = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Definition = definition;
        Json = json;
        Physics = physics;
        Saved = saved;
    }

    public SimulatedUnitDefinition Definition { get; }

    /// <summary>The definition JSON (a study's snapshot).</summary>
    public string Json { get; }

    public SimulatedUnitPhysics Physics { get; }

    /// <summary>The saved simulated unit, or null for a built-in.</summary>
    public SimulatedUnit? Saved { get; }

    public bool IsBuiltIn => Saved is null;

    public string Name => Saved?.Name ?? Definition.Name;

    public string Modality => NewStudyViewModel.ModalityName(Definition.Modality);

    public string Source => IsBuiltIn ? PhantomRow.BuiltInSource : PhantomRow.MineSource;

    /// <summary>The real unit it was based on (plan §3.6 "Based on"), or the built-in it was copied from.</summary>
    public string BasedOn => Saved?.SourceLabel ?? (IsBuiltIn ? "Generic (no real unit)" : Saved!.BasedOnKey ?? "Nothing");

    /// <summary>"CT · Based on …".</summary>
    public string Detail => $"{Modality} · {BasedOn}";

    /// <summary>The group heading shown above this row when it is the group's first ("Built-in (1)"), else null.</summary>
    public string? GroupHeading { get; init; }

    public bool StartsGroup => GroupHeading is not null;

    /// <summary>The preview pane's key parameters.</summary>
    public IReadOnlyList<StudyFact> Parameters
    {
        get
        {
            if (Definition.Ct is not { } ct) return [];
            var c = CultureInfo.CurrentCulture;
            var t = ct.Technique;
            var g = ct.Geometry;
            var d = ct.Detector;
            return
            [
                new("Tube voltage", string.Create(c, $"{t.KvDefault:0} kV (range {t.KvMin:0}–{t.KvMax:0} kV)")),
                new("Tube current-time", string.Create(c, $"{t.MAs:0.#} mAs, rotation {t.RotationTimeS:0.##} s")),
                new("Detector", string.Create(c, $"{d.Rows} × {d.RowWidthAtIsocentreMm:0.###} mm, {d.Channels} channels")),
                new("Quarter-detector offset", d.QuarterDetectorOffset ? "On" : "Off"),
                new("Fan and views", string.Create(c, $"{g.FanAngleDeg:0.#}° fan, {g.ViewsPerRotation} views per rotation")),
                new("Distances", string.Create(c, $"Source to isocentre {g.SourceToIsocentreMm:0} mm, to detector {g.SourceToDetectorMm:0} mm")),
                new("Scan field", string.Create(c, $"{g.ScanFieldDiameterMm:0} mm")),
                new("Filtration", string.Create(c, $"{ct.Filtration.AluminiumEquivalentMm:0.##} mm Al + {ct.Filtration.CopperMm:0.##} mm Cu")),
                new("Bowtie", $"{ct.DefaultBowtie} (of {string.Join(", ", ct.Bowties.Select(b => b.Name))})"),
                new("Anti-scatter grid", ct.AntiScatterGrid ? "On" : "Off"),
            ];
        }
    }

    /// <summary>The preview pane's physics defaults.</summary>
    public IReadOnlyList<StudyFact> PhysicsFacts =>
    [
        new("Scatter", EditSimulatedUnitViewModel.ScatterLabel(Physics.Scatter)),
        new("Scatter correction", Physics.ScatterCorrection ? "On" : "Off"),
        new("Bone correction", Physics.BoneCorrection ? "On" : "Off"),
        new("Noise", Physics.Noise ? "On" : "Off"),
    ];
}
