using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Olympus_2.Views;

/// <summary>
/// Administration › Practice (ADM-08): the practice brand, then the test intervals and dose notification levels as tables whose
/// fields save when they are left or Enter is pressed.
/// </summary>
public partial class AdminPracticeTab : UserControl
{
    public AdminPracticeTab()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnCellKeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }

    // Enter in a table field saves it now (its binding updates when the field is left; Enter pushes it at once).
    private static void OnCellKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || (e.Source as Avalonia.Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is not { } box
            || !box.Classes.Contains("CommitCell")) return;
        BindingOperations.GetBindingExpressionBase(box, TextBox.TextProperty)?.UpdateSource();
        e.Handled = true;
    }
}
