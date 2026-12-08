using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Shielding;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Book…: reserves an instrument for the signed-in account from one day to another (both included), with a note. A booking that
/// overlaps another is refused with a message naming its holder.
/// </summary>
public sealed partial class InstrumentBookingViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly int? _userId;
    private readonly string _holderName;

    public InstrumentBookingViewModel(DialogManager dialog, TestInstrument instrument, int? userId, string holderName)
    {
        _dialog = dialog;
        Instrument = instrument;
        _userId = userId;
        _holderName = holderName;
    }

    public TestInstrument Instrument { get; }
    public string DialogTitle => $"Book {Instrument.Name}";
    public string Lead => $"Reserve it for {_holderName}. Bookings of the same instrument can't overlap.";

    [ObservableProperty] private DateTime? _fromDate = DateTime.Today;
    [ObservableProperty] private DateTime? _toDate = DateTime.Today;
    [ObservableProperty] private string? _note;

    [ObservableProperty] private string? _validationMessage;

    public InstrumentBooking? Result { get; private set; }

    partial void OnFromDateChanged(DateTime? value)
    {
        if (value is { } from && (ToDate is null || ToDate < from)) ToDate = from;
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (FromDate is not { } from || ToDate is not { } to)
        {
            ValidationMessage = "Enter the first and last day of the booking.";
            return;
        }

        ValidationMessage = Attempt(() => Result = InstrumentBookings.Book(Instrument.Id ?? 0, from, to, _userId, _holderName, Note),
            "Could not book the instrument.");
        if (ValidationMessage is not null) return;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}

/// <summary>
/// Record Reading (a check source's Constancy section): the activity measured on a day, in a unit, with the instrument used
/// (optional) and notes. The expected activity for the day is shown live.
/// </summary>
public sealed partial class ConstancyReadingViewModel : ViewModelBase
{
    /// <summary>The instrument choice for "not recorded".</summary>
    public const string NoMeter = "Not recorded";

    private readonly DialogManager _dialog;
    private readonly List<TestInstrument> _meters;

    public ConstancyReadingViewModel(DialogManager dialog, TestInstrument source, IReadOnlyList<TestInstrument> meters)
    {
        _dialog = dialog;
        Source = source;
        _meters = new List<TestInstrument>(meters);
        MeterOptions = new[] { NoMeter }.Concat(_meters.ConvertAll(m => m.Label)).ToArray();
        _activityUnit = source.ActivityUnit ?? ActivityUnits.MicroCurie;
    }

    public TestInstrument Source { get; }
    public string DialogTitle => "Record Constancy Reading";
    public string Lead => $"The activity of {Source.Label} as measured, compared with its certificate activity decayed to the day.";

    public IReadOnlyList<string> ActivityUnitOptions => ActivityUnits.All;
    public IReadOnlyList<string> MeterOptions { get; }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ExpectedText))]
    private DateTime? _readingDate = DateTime.Today;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ExpectedText))]
    private string? _measuredText;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ExpectedText))]
    private string _activityUnit;

    [ObservableProperty] private string _meter = NoMeter;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private string? _validationMessage;

    /// <summary>"Expected 9.62 µCi (+1.9 %)", or why there is no expected activity.</summary>
    public string ExpectedText
    {
        get
        {
            if (ReadingDate is not { } day) return "Enter the date of the reading.";
            if (CheckSourceConstancy.ExpectedActivity(Source, day, ActivityUnit) is not { } expected)
                return "No expected activity: the source has no activity, reference date or known half-life.";
            var text = "Expected " + TestInstrument.FormatActivity(expected, ActivityUnit);
            if (InstrumentEditorViewModel.TryParseNumber(MeasuredText, out var measured) && measured > 0
                                                                                       && CheckSourceConstancy.PercentDifference(measured, expected) is { } d)
                text += $" ({CheckSourceConstancy.FormatPercent(d)})";
            return text;
        }
    }

    public ConstancyReading? Result { get; private set; }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (ReadingDate is not { } day)
        {
            ValidationMessage = "Enter the date of the reading.";
            return;
        }

        if (!InstrumentEditorViewModel.TryParseNumber(MeasuredText, out var measured) || measured is not > 0)
        {
            ValidationMessage = "Enter the measured activity as a number greater than zero.";
            return;
        }

        var meter = _meters.Find(m => m.Label == Meter);
        var reading = new ConstancyReading
        {
            SourceId = Source.Id ?? 0, ReadingDate = day.Date, MeasuredActivity = measured, ActivityUnit = ActivityUnit, MeterId = meter?.Id,
            MeterName = meter?.Label, Notes = Notes, RecordedBy = GlobalConfig.currentUser?.DisplayName
        };
        ValidationMessage = Attempt(() => Result = CheckSourceConstancy.Record(reading), "Could not record the reading.");
        if (ValidationMessage is not null) return;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
