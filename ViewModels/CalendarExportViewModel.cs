using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One choice of the Export to Calendar dialog's range list.</summary>
public sealed record CalendarRangeChoice(CalendarExportRange Range, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// The Export to Calendar dialog: the range, "Only my tasks" (administrators, who see every account's tasks) and the units'
/// due dates. Export closes it with <see cref="Result"/>; the page then asks where to save the file.
/// </summary>
public partial class CalendarExportViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public CalendarExportViewModel(DialogManager dialog, bool seesEveryonesTasks)
    {
        _dialog = dialog;
        CanChooseOnlyMyTasks = seesEveryonesTasks;
        _selectedRange = Ranges[0];
    }

    public IReadOnlyList<CalendarRangeChoice> Ranges { get; } = new[]
    {
        new CalendarRangeChoice(CalendarExportRange.Next30Days, "Next 30 days"),
        new CalendarRangeChoice(CalendarExportRange.Next90Days, "Next 90 days"),
        new CalendarRangeChoice(CalendarExportRange.AllFuture, "All future tasks")
    };

    [ObservableProperty] private CalendarRangeChoice _selectedRange;

    /// <summary>Only an administrator sees other accounts' tasks, so only an administrator chooses.</summary>
    public bool CanChooseOnlyMyTasks { get; }

    [ObservableProperty] private bool _onlyMyTasks;

    [ObservableProperty] private bool _includeDueUnits = true;

    /// <summary>Exports only the tasks and due dates of one site group, and of the groups in it.</summary>
    public SiteGroupChoice GroupChoice { get; } = new();

    public CalendarExportOptions? Result { get; private set; }

    [RelayCommand]
    private void Export()
    {
        var range = SelectedRange ?? Ranges.First();
        Result = new CalendarExportOptions(range.Range, CanChooseOnlyMyTasks && OnlyMyTasks, IncludeDueUnits) { SiteIds = GroupChoice.Sites };
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        Result = null;
        _dialog.Close(this);
    }
}
