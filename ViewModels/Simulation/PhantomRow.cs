using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Generators;
using Olympus_2.Models.Simulation;
using Olympus_2.Models;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// A row of the Phantoms tab (glossary: Worklist row): a built-in synthetic phantom (read-only, by <c>key@version</c>) or a saved
/// one (by id), its definition, its kind and source, and its axial thumbnail once drawn.
/// </summary>
public sealed partial class PhantomRow : ObservableObject, IDisposable
{
    public const string BuiltInSource = "Built-in";
    public const string MineSource = "Mine";
    public const string RealSource = "Real anatomy";
    public const string RealKind = "Real CT";

    /// <summary>The kind every v1 phantom is (plan §3.5: QA / anthropomorphic / block); anthropomorphic and block phantoms come with the editor.</summary>
    public const string QaKind = "QA";

    public PhantomRow(PhantomDefinition definition, string json, Phantom? saved = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Definition = definition;
        Json = json;
        Saved = saved;
        Parametric = ParametricPhantoms.For(definition);
    }

    /// <summary>
    /// A real-anatomy phantom (D259): its file, what its header says (null when the file is not on this computer) and whether the file is
    /// there and intact.
    /// </summary>
    public PhantomRow(Olympus_2.Services.SimRad.SimRadRealPhantom real, Olympus.Simulation.Phantoms.Voxel.OvoxFormat.HeaderInfo? header, bool present)
        : this(new PhantomDefinition(1, real.File.Key, real.File.Version, real.Name, real.UsedFor, [new PhantomModule("patient", [])]), "")
    {
        Real = real;
        RealHeader = header;
        RealPresent = present;
    }

    /// <summary>The real-anatomy phantom of this row (D259), or null for a synthetic one.</summary>
    public Olympus_2.Services.SimRad.SimRadRealPhantom? Real { get; }

    /// <summary>The real phantom's .ovox header, or null when its file is not here.</summary>
    public Olympus.Simulation.Phantoms.Voxel.OvoxFormat.HeaderInfo? RealHeader { get; }

    /// <summary>True when the real phantom's file is on this computer and intact.</summary>
    public bool RealPresent { get; }

    public bool IsReal => Real is not null;

    public PhantomDefinition Definition { get; }

    /// <summary>The definition JSON (a study's snapshot; thumbnails are keyed by it).</summary>
    public string Json { get; }

    /// <summary>The saved phantom, or null for a built-in.</summary>
    public Phantom? Saved { get; }

    /// <summary>The generator parameters this phantom can be edited with, or null when it has none.</summary>
    public ParametricPhantom? Parametric { get; }

    public bool IsBuiltIn => Saved is null;

    public string Name => Saved?.Name ?? Definition.Name;

    public string Source => IsReal ? RealSource : IsBuiltIn ? BuiltInSource : MineSource;

    public string Kind => IsReal ? RealKind : QaKind;

    public int RegionCount => Definition.AllRegions.Count();

    /// <summary>The row's right column: "117 regions"; a real phantom (no regions) its length, or that its file is missing.</summary>
    public string RegionsText => !IsReal ? RegionCount.Plural("region")
        : RealHeader is { } h ? string.Create(CultureInfo.CurrentCulture, $"{h.Nz * h.DzMm / 10:0} cm long") : "Not downloaded";

    /// <summary>"QA · 117 regions".</summary>
    public string Detail => IsReal
        ? RealHeader is { } h ? string.Create(CultureInfo.CurrentCulture, $"{Kind} · {h.Nx} × {h.Ny} × {h.Nz} voxels") : $"{Kind} · not on this computer"
        : $"{Kind} · {RegionsText}";

    /// <summary>The key of a built-in, or the built-in a saved one was copied from.</summary>
    public string? BasedOn => IsBuiltIn ? Definition.KeyAtVersion : Saved!.BasedOnKey;   // a real phantom: its key@version

    /// <summary>Text the filter matches: the name, source and what it is based on.</summary>
    public bool Matches(string filter) =>
        Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
        || Source.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
        || BasedOn.ContainsText(filter);

    /// <summary>The preview pane's facts.</summary>
    public IReadOnlyList<StudyFact> Facts => IsReal ? RealFacts :
    [
        new("Kind", Kind),
        new("Source", IsBuiltIn ? $"Built-in ({Definition.KeyAtVersion})" : MineSource),
        new("Based on", BasedOn ?? "Nothing (made from scratch)"),
        new("Modules", Definition.Modules.Count.ToString(CultureInfo.CurrentCulture)),
        new("Regions", RegionCount.ToString(CultureInfo.CurrentCulture)),
        new("Created by", IsBuiltIn ? "Olympus" : string.IsNullOrWhiteSpace(Saved!.CreatedBy) ? "Unknown" : Saved.CreatedBy),
    ];

    public string Description => Definition.Description;

    /// <summary>A real phantom's facts (D259): what it is, its grid, its source scan and licence, and where its file is.</summary>
    private IReadOnlyList<StudyFact> RealFacts
    {
        get
        {
            var file = Real!.File;
            var facts = new List<StudyFact> { new("Kind", RealKind), new("Source", $"{RealSource} ({file.Key}@{file.Version})") };
            if (RealHeader is { } h)
            {
                facts.Add(new("Voxels", string.Create(CultureInfo.CurrentCulture, $"{h.Nx} × {h.Ny} × {h.Nz}")));
                facts.Add(new("Voxel size", string.Create(CultureInfo.CurrentCulture, $"{h.DxMm:0.###} × {h.DyMm:0.###} × {h.DzMm:0.###} mm")));
                facts.Add(new("Size", string.Create(CultureInfo.CurrentCulture, $"{h.Nx * h.DxMm / 10:0} × {h.Ny * h.DyMm / 10:0} × {h.Nz * h.DzMm / 10:0} cm")));
                facts.Add(new("Scanned at", string.Create(CultureInfo.CurrentCulture, $"{h.SourceKv:0} kV")));
            }
            facts.Add(new("Scan", file.Source));
            facts.Add(new("File", RealPresent ? $"{file.FileName} (on this computer)" : $"{file.FileName}: not on this computer yet (it downloads on first use)"));
            return facts;
        }
    }

    /// <summary>The thumbnail's accessible name.</summary>
    public string ThumbnailName => $"Axial slice of {Name}";

    /// <summary>The axial slice (40 px in the row), or null until it is drawn.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasThumbnail))]
    private Bitmap? _thumbnail;

    public bool HasThumbnail => Thumbnail is not null;

    public void Dispose()
    {
        var bitmap = Thumbnail;
        Thumbnail = null;
        bitmap?.Dispose();
    }
}
