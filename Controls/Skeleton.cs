using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Olympus_2.Controls;

/// <summary>
/// Skeleton (feedback kit, FND-05 / standard S7): grey pulsing bars in place of content that has not loaded yet, so a page
/// never shows 0 or "Nothing here" before it knows. While <see cref="IsActive"/> the content is hidden and
/// <see cref="Rows"/> bars stand in for it; after that the content shows as usual.
/// <para>A number or a word: wrap it, <c>&lt;controls:Skeleton IsActive="{Binding Loading.ShowsSkeleton}"&gt;&lt;TextBlock
/// Text="{Binding OverdueCount}" /&gt;&lt;/controls:Skeleton&gt;</c> (one short bar). A list: wrap the list with
/// <c>Rows="5"</c> (one full-width bar per row). A tab read on first open binds
/// <c>LazyTab.ShowsSkeleton</c> instead of the page's <c>Loading.ShowsSkeleton</c>. The look is in
/// <c>Controls/Feedback.axaml</c>.</para>
/// </summary>
public class Skeleton : ContentControl
{
    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<Skeleton, bool>(nameof(IsActive));

    public static readonly StyledProperty<int> RowsProperty =
        AvaloniaProperty.Register<Skeleton, int>(nameof(Rows), 1, coerce: (_, rows) => Math.Clamp(rows, 1, 50));

    public static readonly DirectProperty<Skeleton, IReadOnlyList<SkeletonRow>> RowSlotsProperty =
        AvaloniaProperty.RegisterDirect<Skeleton, IReadOnlyList<SkeletonRow>>(nameof(RowSlots), s => s.RowSlots);

    private IReadOnlyList<SkeletonRow> _rowSlots = SlotsFor(1);

    /// <summary>True: show the bars instead of the content (bind the page's <c>Loading.ShowsSkeleton</c>).</summary>
    public bool IsActive { get => GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }

    /// <summary>How many bars: 1 (default) for a value, the number of rows a list usually shows for a list.</summary>
    public int Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }

    /// <summary>The bars the template draws, one per row.</summary>
    public IReadOnlyList<SkeletonRow> RowSlots
    {
        get => _rowSlots;
        private set => SetAndRaise(RowSlotsProperty, ref _rowSlots, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RowsProperty) RowSlots = SlotsFor(Rows);
        else if (change.Property == IsActiveProperty) PseudoClasses.Set(":active", IsActive);
    }

    /// <summary>
    /// One bar for a value (short, as wide as a number); for a list, one full-width bar per row.
    /// </summary>
    internal static IReadOnlyList<SkeletonRow> SlotsFor(int rows) =>
        rows <= 1
            ? [new SkeletonRow(IsShort: true)]
            : Enumerable.Range(0, rows).Select(_ => new SkeletonRow(IsShort: false)).ToArray();
}

/// <summary>One bar of a <see cref="Skeleton"/>: short (a value) or full width (a list's row).</summary>
public sealed record SkeletonRow(bool IsShort)
{
    /// <summary>A short bar sits at the left at its least width; a full one stretches.</summary>
    public HorizontalAlignment Alignment => IsShort ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
}
