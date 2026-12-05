namespace Olympus_2.ViewModels;

/// <summary>The input page docked under the formula (redesign C1, stage 2).</summary>
public partial class TestEditorViewModel
{
    private PagePickerViewModel? _pagePicker;

    /// <summary>
    /// The docked input page with Pick From Page; null for a form without the suite (a library test), which has no pages to show.
    /// Built when first shown; it reads the suite's pages again each time the panel asks (<see cref="PagePickerViewModel.Refresh"/>).
    /// </summary>
    public PagePickerViewModel? PagePicker => _pagePicker ??= _context?.Definition is { } definition ? new PagePickerViewModel(definition, Test) : null;
}
