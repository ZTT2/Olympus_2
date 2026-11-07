using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Olympus_2.Models.Shielding;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

public partial class ShieldingVerificationEditorView : UserControl
{
    public ShieldingVerificationEditorView()
    {
        InitializeComponent();
    }

    /// <summary>Ctrl+S saves (a draft, or the amendment when amending).</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.S || (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) == 0 ||
            DataContext is not ShieldingVerificationEditorViewModel vm) return;
        if (vm.IsAmending) vm.SaveAmendmentCommand.Execute(null);
        else if (vm.CanSaveDraft) vm.Save(VerificationStatuses.Draft);
        e.Handled = true;
    }

    private void OnZoomToFit(object? sender, RoutedEventArgs e) => Canvas.ZoomToFit();
}
