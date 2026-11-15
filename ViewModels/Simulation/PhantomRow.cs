using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Phantoms.Generators;
using Olympus_2.Models.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// A row of the Phantoms tab (glossary: Worklist row): a built-in synthetic phantom (read-only, by <c>key@version</c>) or a saved
/// one (by id), its definition, its kind and source, and its axial thumbnail once drawn.
/// </summary>
public sealed partial class PhantomRow : ObservableObject, IDisposable
{
    public const string BuiltInSource = "Built-in";
    public const string MineSource = "Mine";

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

    public PhantomDefinition Definition { get; }

    /// <summary>The definition JSON (a study's snapshot; thumbnails are keyed by it).</summary>
    public string Json { get; }

    /// <summary>The saved phantom, or null for a built-in.</summary>
    public Phantom? Saved { get; }

    /// <summary>The generator parameters this phantom can be edited with, or null when it has none.</summary>
    public ParametricPhantom? Parametric { get; }

    public bool IsBuiltIn => Saved is null;

    public string Name => Saved?.Name ?? Definition.Name;

    public string Source => IsBuiltIn ? BuiltInSource : MineSource;

    public string Kind => QaKind;

    public int RegionCount => Definition.AllRegions.Count();

    public string RegionsText => RegionCount == 1 ? "1 region" : string.Create(CultureInfo.CurrentCulture, $"{RegionCount} regions");

    /// <summary>"QA · 117 regions".</summary>
    public string Detail => $"{Kind} · {RegionsText}";

    /// <summary>The key of a built-in, or the built-in a saved one was copied from.</summary>
    public string? BasedOn => IsBuiltIn ? Definition.KeyAtVersion : Saved!.BasedOnKey;

    /// <summary>Text the filter matches: the name, source and what it is based on.</summary>
    public bool Matches(string filter) =>
        Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
        || Source.Contains(filter, StringComparison.CurrentCultureIgnoreCase)
        || (BasedOn?.Contains(filter, StringComparison.OrdinalIgnoreCase) ?? false);

    /// <summary>The preview pane's facts.</summary>
    public IReadOnlyList<StudyFact> Facts =>
    [
        new("Kind", Kind),
        new("Source", IsBuiltIn ? $"Built-in ({Definition.KeyAtVersion})" : MineSource),
        new("Based on", BasedOn ?? "Nothing (made from scratch)"),
        new("Modules", Definition.Modules.Count.ToString(CultureInfo.CurrentCulture)),
        new("Regions", RegionCount.ToString(CultureInfo.CurrentCulture)),
        new("Created by", IsBuiltIn ? "Olympus" : string.IsNullOrWhiteSpace(Saved!.CreatedBy) ? "Unknown" : Saved.CreatedBy),
    ];

    public string Description => Definition.Description;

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
