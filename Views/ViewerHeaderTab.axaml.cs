using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The side panel's Header tab: the header summary of the slice shown, the tag list on demand and its filter.
/// It takes the page's data context.
/// </summary>
public partial class ViewerHeaderTab : UserControl
{
    /// <summary>Left margin of a tag row: 12 px per nesting level, stopping at four levels.</summary>
    public static readonly IValueConverter DepthIndent =
        new FuncValueConverter<int, Thickness>(d => new Thickness(Math.Min(d, 4) * 12, 0, 0, 0));

    public ViewerHeaderTab() => InitializeComponent();

    private async void OnCopySummaryClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not DicomViewerViewModel vm) return;
        var copied = false;
        try
        {
            if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(vm.HeaderSummaryText);
                copied = true;
            }
        }
        catch (Exception)
        {
            // A clipboard that cannot be reached must not break the page.
        }
        vm.NotifySummaryCopied(copied);
    }
}
