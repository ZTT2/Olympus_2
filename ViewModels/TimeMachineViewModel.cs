using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Audit;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The time machine (B4.12, glossary): a unit or site as it stood at the end of an "As of" day, rebuilt from the audit trail and the stored
/// records: details then, the suite and limits in force, the QC check limits, the tests signed by then and the follow-ups open then.
/// Read-only, under a banner; what cannot be rebuilt shows as Unknown.
/// </summary>
public sealed partial class TimeMachineViewModel : ViewModelBase
{
    private readonly DialogManager? _dialog;
    private readonly Func<DateTime, RecordAsOf> _read;

    /// <param name="read">Reads the record as of a day (on the pool), such as <see cref="TimeMachineData.Unit"/>.</param>
    public TimeMachineViewModel(DialogManager? dialog, string title, Func<DateTime, RecordAsOf> read, DateTime? day = null)
    {
        _dialog = dialog;
        _read = read;
        Title = "Time Machine · " + title;
        _asOf = (day ?? DateTime.Today.AddYears(-1)).Date;
        _ = LoadAsync();
    }

    public string Title { get; }

    /// <summary>The "As of" day: the record is shown as it stood at its end.</summary>
    [ObservableProperty] private DateTime? _asOf;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Banner), nameof(Sections), nameof(HasRecord))]
    private RecordAsOf? _record;

    public string Banner => Record?.Banner ?? string.Empty;
    public IReadOnlyList<AsOfSection> Sections => Record?.Sections ?? Array.Empty<AsOfSection>();
    public bool HasRecord => Record is not null;

    /// <summary>The latest day the picker offers: today.</summary>
    public DateTime Today => DateTime.Today;

    partial void OnAsOfChanged(DateTime? value) => _ = LoadAsync();

    internal Task LoadAsync()
    {
        if (AsOf is not { } day) return Task.CompletedTask;
        var picked = day.Date > DateTime.Today ? DateTime.Today : day.Date;
        return Loading.RunHeavy("the record as it stood then", () => _read(picked), r =>
        {
            if (AsOf?.Date == day.Date) Record = r;
        });
    }

    /// <summary>Back to today: the dialog closes, since the page itself shows today.</summary>
    [RelayCommand]
    private void Close() => _dialog?.Close(this);
}
