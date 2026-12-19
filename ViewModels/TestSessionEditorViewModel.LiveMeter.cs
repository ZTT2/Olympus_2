using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Olympus_2.ViewModels;

// B3.27: the live meter link panel beside the tests (Data menu › Live meter link). Off until opened; closing the dialog disconnects.
public partial class TestSessionEditorViewModel
{
    private LiveMeterViewModel? _liveMeter;

    /// <summary>The panel's link (made when first opened).</summary>
    public LiveMeterViewModel? LiveMeter => IsLiveMeterOpen ? _liveMeter ??= NewLiveMeter() : _liveMeter;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(LiveMeter))]
    private bool _isLiveMeterOpen;

    private LiveMeterViewModel NewLiveMeter()
    {
        var link = new LiveMeterViewModel(() => FocusedReadings);
        FocusedReadings.Changed += link.TargetChanged;
        Closing += () =>
        {
            FocusedReadings.Changed -= link.TargetChanged;
            link.Close();
        };
        return link;
    }

    partial void OnIsLiveMeterOpenChanged(bool value)
    {
        if (!value) _liveMeter?.Close();
    }

    [RelayCommand]
    private void CloseLiveMeter() => IsLiveMeterOpen = false;
}
