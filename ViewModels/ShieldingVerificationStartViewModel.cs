using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The small dialog that starts a shielding verification: it shows what is being verified and asks for the
/// date and surveyor. Nothing is saved here; the full-page editor opens with these values and saves later.
/// </summary>
public partial class ShieldingVerificationStartViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;

    public ShieldingVerificationStartViewModel(DialogManager dialog, string siteName, string unitTitle,
        string designName, int barrierCount)
    {
        _dialog = dialog;
        SiteName = siteName;
        UnitTitle = unitTitle;
        DesignName = designName;
        BarrierCount = barrierCount;
        _date = DateTime.Today;
        _surveyor = GlobalConfig.currentUser?.DisplayName;
    }

    public string SiteName { get; }
    public string UnitTitle { get; }
    public string DesignName { get; }
    public int BarrierCount { get; }

    public string BarrierSummary => BarrierCount == 1 ? "1 barrier to survey" : $"{BarrierCount} barriers to survey";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private DateTime? _date;

    [ObservableProperty] private string? _surveyor;

    /// <summary>The message under the date box; set when Start finds no date, cleared when the date changes.</summary>
    [ObservableProperty] private string? _dateError;

    partial void OnDateChanged(DateTime? value) => DateError = null;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasValidationMessage))]
    private string? _validationMessage;

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(ValidationMessage);

    /// <summary>The date chosen when the dialog closed with Start.</summary>
    public DateTime? ChosenDate { get; private set; }

    /// <summary>The surveyor chosen when the dialog closed with Start; null when left blank.</summary>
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
        ChosenDate = Date!.Value.Date;
        ChosenSurveyor = string.IsNullOrWhiteSpace(Surveyor) ? null : Surveyor.Trim();
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);
}
