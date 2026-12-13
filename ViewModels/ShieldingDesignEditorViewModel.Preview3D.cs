using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Shielding;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// 3D Preview on the Floorplan toolbar (SHD.19): opens a read-only view of the plan with each wall, door and window extruded and
/// coloured by its row's result in the barrier table. Built when opened; nothing is stored.
/// </summary>
public partial class ShieldingDesignEditorViewModel
{
    internal ShieldingFloorplan3DViewModel? Preview3DDialog { get; private set; }

    /// <summary>The 3D scene of the plan as it is now, each wall with its linked barrier row's result.</summary>
    internal BarrierScene BuildPreview3DScene()
    {
        var results = new Dictionary<string, BarrierPreviewResult>();
        foreach (var row in Barriers.Where(b => b.WallId is not null))
            results.TryAdd(row.WallId!, row.PreviewResult);
        return BarrierScene3D.Build(Floorplan, w => results.GetValueOrDefault(w.Id));
    }

    [RelayCommand]
    private void OpenPreview3D()
    {
        Preview3DDialog = new ShieldingFloorplan3DViewModel(_dialog, Name, BuildPreview3DScene());
        _dialog.CreateDialog(Preview3DDialog).Dismissible().Show();
    }
}
