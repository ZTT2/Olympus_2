using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Lucide.Avalonia;
using Olympus_2.Models.Reporting;
using Olympus_2.Models;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>One entry of the block palette: a block type of the block catalogue, or a preset (a block type with some properties already set).</summary>
/// <param name="Id">What is inserted and dragged: the block type, or "preset:" plus the preset key (see <see cref="BlockPresets"/>).</param>
/// <param name="Label">The name shown in the palette.</param>
/// <param name="Icon">The icon of the block type.</param>
/// <param name="IsPreset">True for a preset.</param>
/// <param name="Hint">Where the block may go, for example "Body, columns".</param>
public sealed record PaletteEntry(string Id, string Label, LucideIconKind Icon, bool IsPreset, string Hint);

/// <summary>A titled list of palette entries ("Blocks" or "Presets").</summary>
/// <param name="Name">The group heading.</param>
/// <param name="Entries">The entries of the group, in palette order.</param>
public sealed record PaletteGroup(string Name, IReadOnlyList<PaletteEntry> Entries);

/// <summary>
/// The block palette of the report designer: every block type of the block catalogue, then the presets. An entry is inserted after the
/// selected block of the open draft (double-click or Enter in the pane) or dragged onto the canvas by the view. Every insert goes through
/// <see cref="BlockPresets.Insert"/> and then <see cref="ILayoutHost.Apply"/>; a refused insert puts its reason in <see cref="Message"/>.
/// It holds no Avalonia control type.
/// </summary>
public sealed class BlockPaletteViewModel : ViewModelBase, IDisposable
{
    /// <summary>The group heading of the catalogue's block types.</summary>
    public const string BlocksGroupName = "Blocks";

    /// <summary>The group heading of the presets.</summary>
    public const string PresetsGroupName = "Presets";

    private readonly ILayoutHost _host;
    private string _message = string.Empty;

    /// <summary>Creates the palette for an open template draft.</summary>
    /// <param name="host">The open draft the blocks are inserted into.</param>
    public BlockPaletteViewModel(ILayoutHost host)
    {
        _host = host;
        var blocks = BlockCatalogue.All
            .Select(d => new PaletteEntry(d.Type, d.Label, IconFor(d.Icon), false, HintFor(d.Placement)))
            .ToList();
        var presets = BlockPresets.All
            .Select(p => BlockCatalogue.Find(p.Type) is { } d
                ? new PaletteEntry(BlockPresets.PresetPrefix + p.Key, p.Label, IconFor(d.Icon), true, HintFor(d.Placement))
                : null)
            .OfType<PaletteEntry>()
            .ToList();
        Groups = new[] { new PaletteGroup(BlocksGroupName, blocks), new PaletteGroup(PresetsGroupName, presets) };
        Entries = blocks.Concat(presets).ToList();
        InsertCommand = new RelayCommand<PaletteEntry?>(entry => InsertAfterSelected(entry), _ => _host.CanEdit);
        _host.PropertyChanged += OnHostChanged;
    }

    /// <summary>The palette in two groups: every catalogue block type, then the presets.</summary>
    public IReadOnlyList<PaletteGroup> Groups { get; }

    /// <summary>Every entry, the catalogue block types first and then the presets.</summary>
    public IReadOnlyList<PaletteEntry> Entries { get; }

    /// <summary>The count shown in the palette header, such as "24 blocks".</summary>
    public string CountText => Entries.Count.Plural("block");

    /// <summary>Inserts the entry after the selected block (see <see cref="InsertAfterSelected"/>); disabled while the draft cannot be edited.</summary>
    public IRelayCommand<PaletteEntry?> InsertCommand { get; }

    /// <summary>True when the draft can be edited; the palette inserts nothing otherwise.</summary>
    public bool CanEdit => _host.CanEdit;

    /// <summary>The reason the last insert was refused; empty when there is none.</summary>
    public string Message
    {
        get => _message;
        private set
        {
            if (SetProperty(ref _message, value)) OnPropertyChanged(nameof(HasMessage));
        }
    }

    /// <summary>True when <see cref="Message"/> has text.</summary>
    public bool HasMessage => _message.Length > 0;

    private bool _showPictures;
    private SampleReport? _sample;

    /// <summary>True when each entry shows a picture of the block it inserts, drawn with the canvas's sample data (the Pictures switch).</summary>
    public bool ShowPictures
    {
        get => _showPictures;
        set => SetProperty(ref _showPictures, value);
    }

    /// <summary>The sample data the entry pictures are drawn with (the canvas's); set by the report designer.</summary>
    public SampleReport? Sample
    {
        get => _sample;
        set => SetProperty(ref _sample, value);
    }

    /// <summary>The page and style settings of the open draft, for the entry pictures.</summary>
    public ReportLayout Layout => _host.Layout;

    /// <summary>
    /// Inserts the entry. The new block goes right after the selected block (in its region and column) when the block type may be placed
    /// there, otherwise at the end of the body, or of the header or footer when the block type is only allowed there (a preset such as the
    /// page header text goes to its own region). The new block is selected. Returns false, with the reason in <see cref="Message"/>, when
    /// the entry is unknown, the draft is read-only or <see cref="LayoutEditor"/> refuses the placement.
    /// </summary>
    public bool InsertAfterSelected(PaletteEntry? entry)
    {
        if (entry is null) return false;
        if (!_host.CanEdit)
        {
            Message = BlockPropertiesViewModel.ReadOnlyMessage;
            return false;
        }

        var layout = _host.Layout;
        var target = TargetFor(layout, entry);
        if (target is null)
        {
            Message = $"{entry.Label} can't be inserted.";
            return false;
        }

        var edit = BlockPresets.Insert(layout, entry.Id, target);
        if (!edit.Ok)
        {
            Message = edit.Problem ?? "That block could not be inserted.";
            return false;
        }

        if (!_host.Apply(edit))
        {
            Message = "That block could not be inserted.";
            return false;
        }

        Message = string.Empty;
        _host.SelectedBlockId = edit.BlockId;
        return true;
    }

    /// <summary>Stops following the draft.</summary>
    public void Dispose() => _host.PropertyChanged -= OnHostChanged;

    private void OnHostChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not nameof(ILayoutHost.CanEdit) and not null and not "") return;
        OnPropertyChanged(nameof(CanEdit));
        InsertCommand.NotifyCanExecuteChanged();
    }

    // ---- where an entry goes ----

    private BlockTarget? TargetFor(ReportLayout layout, PaletteEntry entry)
    {
        var type = TypeOf(entry);
        if (type is null || BlockCatalogue.Find(type) is not { } description) return null;

        var selected = _host.SelectedBlockId;
        var preferred = entry.IsPreset ? BlockPresets.PreferredRegion(entry.Id[BlockPresets.PresetPrefix.Length..]) : null;
        if (!string.IsNullOrEmpty(selected))
        {
            var at = BlockTargets.Locate(layout, selected);
            if (at is not null && (preferred is null || preferred == at.Region)
                && BlockTargets.After(layout, selected) is { } after && Allows(description.Placement, after))
                return after;
        }

        var region = preferred is not null && Allows(description.Placement, preferred) ? preferred : DefaultRegion(description.Placement);
        return region is null ? null : BlockTargets.EndOf(layout, region);
    }

    private static string? TypeOf(PaletteEntry entry) =>
        entry.IsPreset ? BlockPresets.Find(entry.Id[BlockPresets.PresetPrefix.Length..])?.Type : entry.Id;

    private static bool Allows(BlockPlacement placement, BlockTarget target) =>
        Allows(placement, target.Region) && (target.ParentColumnsId is null || placement.HasFlag(BlockPlacement.Column));

    private static bool Allows(BlockPlacement placement, string region) => region switch
    {
        BlockTarget.Header => placement.HasFlag(BlockPlacement.Header),
        BlockTarget.Footer => placement.HasFlag(BlockPlacement.Footer),
        _ => placement.HasFlag(BlockPlacement.Body)
    };

    private static string? DefaultRegion(BlockPlacement placement) =>
        placement.HasFlag(BlockPlacement.Body) ? BlockTarget.Body
        : placement.HasFlag(BlockPlacement.Header) ? BlockTarget.Header
        : placement.HasFlag(BlockPlacement.Footer) ? BlockTarget.Footer
        : null;

    // ---- labels ----

    private static LucideIconKind IconFor(string name)
    {
        var pascal = string.Concat((name ?? string.Empty).Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpper(part[0], CultureInfo.InvariantCulture) + part[1..]));
        return Enum.TryParse<LucideIconKind>(pascal, out var kind) ? kind : LucideIconKind.Square;
    }

    private static string HintFor(BlockPlacement placement)
    {
        var parts = new List<string>();
        if (placement.HasFlag(BlockPlacement.Header)) parts.Add("header");
        if (placement.HasFlag(BlockPlacement.Body)) parts.Add("body");
        if (placement.HasFlag(BlockPlacement.Footer)) parts.Add("footer");
        if (placement.HasFlag(BlockPlacement.Column)) parts.Add("columns");
        var text = parts.Count == 0 ? "nowhere" : string.Join(", ", parts);
        if (parts.Count == 1 || !placement.HasFlag(BlockPlacement.Column)) text += " only";
        return char.ToUpper(text[0], CultureInfo.InvariantCulture) + text[1..];
    }
}
