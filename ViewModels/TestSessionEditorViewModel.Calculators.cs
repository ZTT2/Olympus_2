using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

// Q12: the physics calculators drawer at the right of the tests. What is typed there stays while the dialog is open.
public partial class TestSessionEditorViewModel
{
    private CalculatorsViewModel? _calculators;

    /// <summary>The drawer's calculators (made when first opened).</summary>
    public CalculatorsViewModel? Calculators => IsCalculatorsOpen ? _calculators ??= new CalculatorsViewModel(() => FocusedReadings) : _calculators;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Calculators))]
    private bool _isCalculatorsOpen;

    partial void OnIsCalculatorsOpenChanged(bool value)
    {
        if (value) Calculators?.Attach();
        else _calculators?.Detach();
    }

    [RelayCommand]
    private void CloseCalculators() => IsCalculatorsOpen = false;
}
