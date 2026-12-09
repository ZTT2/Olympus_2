using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Start Verification side sheet (SHD-08, standards S4): it shows what is being verified and asks for the date,
/// surveyor, method, check source and meter, each instrument with its calibration pill on the survey date, so a lapsed
/// instrument is seen before the survey (see the Instruments part). Nothing is saved here; the editor opens with these
/// values and saves later. Without a <see cref="Sheet"/> (tests, another host) it closes its dialog instead.
/// </summary>
public partial class ShieldingVerificationStartViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public ShieldingVerificationStartViewModel(DialogManager dialog, string siteName, string unitTitle,
        string designName, int barrierCount, IReadOnlyList<TestInstrument>? inventory = null)
    {
        _dialog = dialog;
        SiteName = siteName;
        UnitTitle = unitTitle;
        DesignName = designName;
        BarrierCount = barrierCount;
        _date = DateTime.Today;
        _surveyor = GlobalConfig.currentUser?.DisplayName;
        _inventory = inventory ?? [];
        FillInstruments();
    }

    /// <summary>The page's sheet when shown in one (Start and Cancel close it); null: a dialog.</summary>
    public SideSheetState<ShieldingVerificationStartViewModel>? Sheet { get; init; }

    public string SiteName { get; }
    public string UnitTitle { get; }
    public string DesignName { get; }
    public int BarrierCount { get; }

    public string BarrierSummary => BarrierCount.Plural("barrier to survey", "barriers to survey");

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private DateTime? _date;

    [ObservableProperty] private string? _surveyor;

    /// <summary>The message under the date box; set when Start finds no date, cleared when the date changes.</summary>
    [ObservableProperty] private string? _dateError;

    partial void OnDateChanged(DateTime? value)
    {
        DateError = null;
        FillInstruments();   // the calibration pills are for the survey date
    }

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>The date chosen when the sheet closed with Start.</summary>
    public DateTime? ChosenDate { get; private set; }

    /// <summary>The surveyor chosen when the sheet closed with Start; null when left blank.</summary>
    public string? ChosenSurveyor { get; private set; }

    /// <summary>Returns the message to show for a start date, or null when the date is acceptable.</summary>
    public static string? Validate(DateTime? date) =>
        date is null ? "Choose the date of the verification." : null;

    [RelayCommand]
    private void Start()
    {
        ValidationMessage = Validate(Date);
        DateError = ValidationMessage;
        if (ValidationMessage is not null) return;
        ValidationMessage = MeterProblem();
        if (ValidationMessage is not null) return;
        ChosenDate = Date!.Value.Date;
        ChosenSurveyor = Surveyor.NullIfBlank();
        if (Sheet is { } sheet) sheet.Close(true);
        else _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel()
    {
        if (Sheet is { } sheet) sheet.Close(false);
        else _dialog.Close(this);
    }
}
