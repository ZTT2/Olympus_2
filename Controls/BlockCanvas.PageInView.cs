using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// RPT-06 rest: which sheet is at the top of the canvas, for the canvas bar's "Page 2 of 3". Read from where the sheets already are
/// as the canvas scrolls; the canvas itself draws exactly as before. Null in the Spread view (every page at once) and before a sheet is drawn.
/// </summary>
public partial class BlockCanvas
{
    public static readonly DirectProperty<BlockCanvas, string?> PageInViewTextProperty =
        AvaloniaProperty.RegisterDirect<BlockCanvas, string?>(nameof(PageInViewText), c => c.PageInViewText);

    private string? _pageInViewText;

    /// <summary>"Page 2 of 3": the sheet at the top of the canvas (in Client and internal, of the internal copy); null in Spread.</summary>
    public string? PageInViewText
    {
        get => _pageInViewText;
        private set => SetAndRaise(PageInViewTextProperty, ref _pageInViewText, value);
    }

    private void UpdatePageInView()
    {
        var sheets = View == CanvasView.Spread ? new List<Control>() : SheetsInOrder();
        if (sheets.Count == 0)
        {
            PageInViewText = null;
            return;
        }
        // The sheet whose top has passed a third of the way down the view is the one being read.
        var probe = _scroller.Viewport.Height / 3;
        var index = 0;
        for (var i = 0; i < sheets.Count; i++)
            if (sheets[i].TranslatePoint(default, _scroller) is { } top && top.Y <= probe) index = i;
        PageInViewText = $"Page {index + 1} of {sheets.Count}";
    }

    /// <summary>The sheets one under the other: the page's own, or the internal copy's (the right column) in Client and internal.</summary>
    private List<Control> SheetsInOrder()
    {
        var sheets = _regions.GetVisualDescendants().OfType<Control>().Where(c => c.Classes.Contains(SheetClass)).ToList();
        return View == CanvasView.ClientAndInternal
            ? sheets.Where(s => s.Parent is Control { } column && Grid.GetColumn(column) == 2).ToList()
            : sheets;
    }
}
