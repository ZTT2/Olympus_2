using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;

namespace Olympus_2.ViewModels;

/// <summary>CAD layout inspector switcher (Selected item vs Room &amp; Workload summary) for the Shielding Design Editor.</summary>
public partial class ShieldingDesignEditorViewModel
{
    /// <summary>True when the right-hand inspector shows the Room &amp; Workload summary instead of the selected item.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectedInspectorShown))]
    private bool _isRoomInspectorShown;

    /// <summary>True when the right-hand inspector shows the selected barrier/item properties.</summary>
    public bool IsSelectedInspectorShown => !IsRoomInspectorShown;

    [RelayCommand]
    private void ShowSelectedInspector() => IsRoomInspectorShown = false;

    [RelayCommand]
    private void ShowRoomInspector() => IsRoomInspectorShown = true;

    [RelayCommand]
    private void OpenFullDetailsTab() => SelectedTabIndex = DetailsTab;

    /// <summary>Effective calculation method shown in the CAD Room &amp; Workload inspector.</summary>
    public string CadMethodDisplay => ShieldingOptions.EffectiveCalculationMethod(CalculationMethod);

    /// <summary>Workload line shown in the CAD Room &amp; Workload inspector.</summary>
    public string CadWorkloadDisplay => IsCtMethod
        ? $"Head: {MethodInputs.HeadProceduresText ?? "0"}/wk · Body: {MethodInputs.BodyProceduresText ?? "0"}/wk"
        : Workload.TotalWorkloadDisplay;

    /// <summary>Barrier count text shown in the CAD Room &amp; Workload inspector.</summary>
    public string CadBarrierCountText => Barriers.Count == 1 ? "1 barrier" : $"{Barriers.Count} barriers";
}
