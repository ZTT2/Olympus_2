using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The drop-down of site groups of a page without a filter bar; its data context is a <see cref="SiteGroupChoice"/>.</summary>
public partial class SiteGroupBox : UserControl
{
    public SiteGroupBox() => InitializeComponent();

    /// <summary>A group in a dialog's drop-down, indented under the group it is in, and the chosen one without the indent.</summary>
    public static readonly IDataTemplate PlaceLine = new FuncDataTemplate<SiteGroupPlace>((p, _) => Line(p?.Label, p?.Level ?? 1));
    public static readonly IDataTemplate PlaceName = new FuncDataTemplate<SiteGroupPlace>((p, _) => Line(p?.Label, 1));

    private static TextBlock Line(string? label, int level) => new() { Text = label, Margin = TreeIndent.Of(level), TextTrimming = TextTrimming.CharacterEllipsis };
}

/// <summary>The left margin of a line in a tree: none at level 1, one step (<c>SpaceLg</c>) for each level below it.</summary>
public sealed class TreeIndent : IValueConverter
{
    public static readonly TreeIndent Instance = new();

    public static Thickness Of(int level) =>
        new(Math.Max(0, level - 1) * (Application.Current?.TryFindResource("SpaceLg", out var step) == true && step is double d ? d : 0), 0, 0, 0);

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Of(value is int level ? level : 1);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
}
