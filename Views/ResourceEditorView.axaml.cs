using System;
using Avalonia.Controls;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ResourceEditorView : UserControl
{
    public ResourceEditorView()
    {
        InitializeComponent();
    }

    /// <summary>In the Resources page's side sheet (RES-03) the card gives way to the sheet's frame.</summary>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is ResourceEditorViewModel { InSheet: true }) SheetFrame.Use(this, Frame);
    }
}
