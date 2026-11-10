using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The Edit Formula dialog: formula editor, problems list and formula reference.</summary>
public partial class FormulaDialogView : UserControl
{
    /// <summary>Creates the view.</summary>
    public FormulaDialogView()
    {
        InitializeComponent();
    }

    /// <summary>Focuses the formula editor once the dialog is shown.</summary>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(() => FormulaBox.Focus());
    }

    /// <summary>Esc cancels the dialog, unless a child (such as the editor's completion popup) already handled it.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None
            && DataContext is FormulaDialogViewModel vm && vm.CancelCommand.CanExecute(null))
        {
            vm.CancelCommand.Execute(null);
            e.Handled = true;
        }
    }
}
