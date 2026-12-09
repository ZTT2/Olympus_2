using System.ComponentModel;
using System.Linq;
using Avalonia.Controls;
using Olympus_2.ViewModels;
namespace Olympus_2.Views;
public partial class InputPagesScreen : UserControl
{
    private InputPagesCardViewModel? _card;

    public InputPagesScreen()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Watch(DataContext as InputPagesCardViewModel);
    }

    /// <summary>Hosted one screen at a time (TST-03): a screen taken off screen stops watching the card.</summary>
    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Watch(null);
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Watch(DataContext as InputPagesCardViewModel);
    }

    private void Watch(InputPagesCardViewModel? card)
    {
        if (ReferenceEquals(card, _card)) return;
        if (_card is not null) _card.PropertyChanged -= OnCardChanged;
        _card = card;
        if (_card is not null) _card.PropertyChanged += OnCardChanged;
    }

    /// <summary>Copies the selected row into <see cref="InputPagesCardViewModel.SelectedPage"/>.</summary>
    private void OnPageSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not InputPagesCardViewModel card) return;
        card.SelectedPage = (e.AddedItems.Count > 0 ? e.AddedItems[0] as PageCardRow : null)?.Item;
    }

    /// <summary>Shows a selection made in the view model (a shared-page link, a refresh after a write) in the list.</summary>
    private void OnCardChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(InputPagesCardViewModel.SelectedPage) || _card is not { } card) return;
        if (card.SelectedPage is not { } selected)
        {
            // The view model cleared the selection (a page id that is not in the scope): clear the highlighted row too.
            if (PageList.SelectedItem is not null) PageList.SelectedItem = null;
            return;
        }
        var row = card.Rows.FirstOrDefault(r => ReferenceEquals(r.Item, selected));
        if (row is not null && !ReferenceEquals(PageList.SelectedItem, row)) PageList.SelectedItem = row;
    }
}
