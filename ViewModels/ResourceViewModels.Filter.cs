namespace Olympus_2.ViewModels;

/// <summary>
/// The Simple view's filter box (RES-04, P6): typing filters the tables after <see cref="FilterBarState.SearchDelay"/> instead of on
/// every key. Tests have no timer (<see cref="FilterBarState.TimerFactory"/> is null), so there the filter applies at once.
/// </summary>
public partial class ModalityResourcesViewModel
{
    private IDraftTimer? _filterTimer;

    /// <summary>Filters the tables once typing pauses.</summary>
    private void ApplyFiltersSoon()
    {
        if (_filterTimer is null && FilterBarState.TimerFactory?.Invoke() is { } timer)
        {
            _filterTimer = timer;
            timer.Tick += () =>
            {
                timer.Stop();
                ApplyFilters();
            };
        }
        if (_filterTimer is null) ApplyFilters();
        else _filterTimer.Start(FilterBarState.SearchDelay);
    }
}
