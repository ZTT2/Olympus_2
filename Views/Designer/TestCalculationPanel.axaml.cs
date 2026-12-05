using System;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The calculation and limits of a test: on the Edit Test screen's Definition tab and in the editor beside the outline. A reference
/// picked on the docked input page goes in at the formula box's caret.
/// </summary>
public partial class TestCalculationPanel : UserControl
{
    private PagePickerViewModel? _picker;
    private TestEditorViewModel? _form;

    /// <summary>Creates the panel.</summary>
    public TestCalculationPanel()
    {
        InitializeComponent();
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_picker is not null) _picker.ReferencePicked -= OnReferencePicked;
        if (_form is not null) _form.PropertyChanged -= OnFormChanged;
        _form = DataContext as TestEditorViewModel;
        if (_form is not null) _form.PropertyChanged += OnFormChanged;
        _picker = _form?.PagePicker;
        if (_picker is null) return;
        _picker.ReferencePicked += OnReferencePicked;
        _picker.Refresh();   // the suite's pages may have changed since the form was built
    }

    /// <summary>The form added or removed its own page: the dock lists the pages again.</summary>
    private void OnFormChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(TestEditorViewModel.OwnedPage) or nameof(TestEditorViewModel.SharedPagesRead)) _picker?.Refresh();
    }

    private void OnReferencePicked(string reference)
    {
        // Two panels can show the same form (Tests and Outline, and the hidden Edit Test screen): only the one on screen inserts.
        if (IsEffectivelyVisible) FormulaTextEditor.InsertReference(reference);
    }
}
