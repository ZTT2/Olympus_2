using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Olympus_2.Models.Reporting;
using Olympus_2.Services.Reporting;
using ReportStyle = Olympus_2.Services.Reporting.Blocks.ReportStyle;
using RenderOptions = Olympus_2.Services.Reporting.RenderOptions;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// The picture of a block palette entry (D288, the palette's Pictures switch): the block the entry inserts, drawn by the real renderer
/// with the canvas's sample data at the page body's width and shown small. Nothing shows until the picture is drawn.
/// </summary>
public sealed class BlockPaletteThumb : Decorator
{
    /// <summary>The palette entry to draw.</summary>
    public static readonly StyledProperty<PaletteEntry?> EntryProperty =
        AvaloniaProperty.Register<BlockPaletteThumb, PaletteEntry?>(nameof(Entry));

    /// <summary>The palette (its sample data, page settings and Pictures switch).</summary>
    public static readonly StyledProperty<BlockPaletteViewModel?> PaletteProperty =
        AvaloniaProperty.Register<BlockPaletteThumb, BlockPaletteViewModel?>(nameof(Palette));

    private const double MaxThumbHeight = 120;
    private const double Dpi = 110;
    private readonly Image _image = new() { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    private BlockPaletteViewModel? _hooked;
    private bool _attached;

    /// <summary>Creates an empty picture.</summary>
    public BlockPaletteThumb()
    {
        IsVisible = false;
        IsHitTestVisible = false;
        Child = new Border
        {
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            MaxHeight = MaxThumbHeight,
            ClipToBounds = true,
            Child = _image,
        };
    }

    /// <summary>The palette entry to draw.</summary>
    public PaletteEntry? Entry
    {
        get => GetValue(EntryProperty);
        set => SetValue(EntryProperty, value);
    }

    /// <summary>The palette.</summary>
    public BlockPaletteViewModel? Palette
    {
        get => GetValue(PaletteProperty);
        set => SetValue(PaletteProperty, value);
    }

    /// <inheritdoc />
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == PaletteProperty) Hook(_attached ? Palette : null);
        if (change.Property == EntryProperty || change.Property == PaletteProperty) Refresh();
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        Hook(Palette);
        BlockPictureCache.Shared.Changed += Refresh;
        Refresh();
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _attached = false;
        Hook(null);
        BlockPictureCache.Shared.Changed -= Refresh;
    }

    private void Hook(BlockPaletteViewModel? palette)
    {
        if (ReferenceEquals(palette, _hooked)) return;
        if (_hooked is not null) _hooked.PropertyChanged -= OnPaletteChanged;
        _hooked = palette;
        if (_hooked is not null) _hooked.PropertyChanged += OnPaletteChanged;
    }

    private void OnPaletteChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BlockPaletteViewModel.ShowPictures) or nameof(BlockPaletteViewModel.Sample)) Refresh();
    }

    /// <summary>Shows the entry's picture when the Pictures switch is on and the picture is drawn; asks for it otherwise.</summary>
    private void Refresh()
    {
        if (!_attached || Palette is not { ShowPictures: true, Sample: { } sample } palette || Entry is not { } entry)
        {
            IsVisible = false;
            return;
        }

        var page = palette.Layout.Page ?? new PageSettings();
        var scratch = new ReportLayout { Page = page, Styles = palette.Layout.Styles };
        var region = BlockPresets.PreferredRegion(entry.Id.StartsWith(BlockPresets.PresetPrefix, StringComparison.Ordinal)
            ? entry.Id[BlockPresets.PresetPrefix.Length..] : entry.Id) ?? BlockTarget.Body;
        var edit = BlockPresets.Insert(scratch, entry.Id, new BlockTarget(region, null, 0, 0));
        if (!edit.Ok && region != BlockTarget.Body) edit = BlockPresets.Insert(scratch, entry.Id, new BlockTarget(BlockTarget.Header, null, 0, 0));
        var block = edit.Ok ? ReportContextBuilder.AllBlocks(edit.Layout).FirstOrDefault(b => b.Id == edit.BlockId) : null;
        if (block is null || block.Type is "pageBreak" or "columns" or "spacer")
        {
            IsVisible = false;
            return;
        }

        var context = sample.Context with { Layout = edit.Layout, Options = new RenderOptions(false) };
        var width = BlockPictures.RegionWidth(page, block.Type == "coverPage");
        double? height = block.Type == "coverPage" ? ReportStyle.PaperSize(page).Height : null;
        var picture = region switch
        {
            BlockTarget.Header => ReportRenderer.PictureRegion.Header,
            BlockTarget.Footer => ReportRenderer.PictureRegion.Footer,
            _ => block.Type == "coverPage" ? ReportRenderer.PictureRegion.Cover : ReportRenderer.PictureRegion.Body,
        };
        var key = BlockPictureCache.KeyOf(sample.Key, block, edit.Layout, picture, width, height, false, Dpi);
        var entryPicture = BlockPictureCache.Shared.GetOrRequest(key, () => BlockPictures.Draw(block, context, picture, width, height, Dpi));
        if (entryPicture?.Image is not { } image)
        {
            IsVisible = false;
            return;
        }

        _image.Source = image;
        IsVisible = true;
    }
}
