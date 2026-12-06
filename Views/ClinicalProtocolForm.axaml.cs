using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>The clinical protocol form. Ctrl+Shift+V adds rows pasted from a spreadsheet to the series or sequence table.</summary>
public partial class ClinicalProtocolForm : UserControl
{
    public ClinicalProtocolForm()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    private async void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.V || e.KeyModifiers != (KeyModifiers.Control | KeyModifiers.Shift)) return;
        if (DataContext is not ClinicalProtocolEditorViewModel vm || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        e.Handled = true;
        // async void: nothing may escape to the dispatcher (the platform clipboard can throw).
        try
        {
            vm.PasteRows(await clipboard.TryGetTextAsync());
        }
        catch (System.Exception ex)
        {
            Services.LogService.Warn("Could not paste protocol rows.", ex);
            vm.ValidationMessage = "Could not read the clipboard.";
        }
    }
}
