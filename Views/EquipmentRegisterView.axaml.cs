using Avalonia.Controls;
using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Views;

/// <summary>
/// The Equipment Manager's unit register (EQM-01): every unit at every site; Enter or a double-click opens the unit in the Site
/// Workspace.
/// </summary>
public partial class EquipmentRegisterView : UserControl
{
    public EquipmentRegisterView()
    {
        InitializeComponent();
        // The Map view (EQM.17) fits the shown sites once the map has a size, as the Site Map does.
        RegisterMap.SizeChanged += (_, e) => (DataContext as EquipmentRegisterViewModel)?.SetMapSize(e.NewSize.Width, e.NewSize.Height);
    }

    /// <summary>A double-click on a unit row opens it in the Site Workspace (a site heading only expands).</summary>
    private void OnGridDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is EquipmentRegisterViewModel { SelectedRow: not null } register && register.OpenCommand.CanExecute(null))
            register.OpenCommand.Execute(null);
    }
}
