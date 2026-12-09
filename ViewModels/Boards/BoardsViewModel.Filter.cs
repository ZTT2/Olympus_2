namespace Olympus_2.ViewModels.Boards;

/// <summary>
/// Filter tasks applies after <see cref="FilterBarState.SearchDelay"/> of no typing (BRD-07), so each keystroke no longer
/// rebuilds every card; at once in tests, which have no timer. The assignee filter and Clear apply at once.
/// </summary>
public partial class BoardsViewModel
{
    /// <summary>The debounce timer the running app supplies (<see cref="FilterBarState.TimerFactory"/>); null in tests.</summary>
    private IDraftTimer? _filterTimer;
    private bool _filterTimerTaken;

    partial void OnFilterTextChanged(string value)
    {
        if (!_filterTimerTaken)
        {
            _filterTimerTaken = true;
            _filterTimer = FilterBarState.TimerFactory?.Invoke();
            if (_filterTimer is { } taken)
                taken.Tick += () =>
                {
                    taken.Stop();
                    ApplyFilter();
                };
        }

        if (_filterTimer is null || string.IsNullOrEmpty(value)) ApplyFilterNow();
        else _filterTimer.Start(FilterBarState.SearchDelay);
    }

    private void ApplyFilterNow()
    {
        _filterTimer?.Stop();
        ApplyFilter();
    }
}
