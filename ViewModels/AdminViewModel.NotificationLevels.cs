using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.ViewModels;

// Administration › Practice › Dose Notification Levels (the notification-levels decision): one list of levels per exam type, empty by default.
public partial class AdminViewModel
{
    /// <summary>Each exam type's notification levels, in <see cref="Models.Dosimetry.DoseReport.ExamTypes"/> order.</summary>
    public BulkObservableCollection<NotificationLevelsRow> NotificationLevels { get; } = new();

    private void LoadNotificationLevels()
    {
        _ = Loading.Run("the dose notification levels", DoseNotificationLevels.GetAll,
            levels => NotificationLevels.ReplaceAll(DoseNotificationLevels.Quantities
                .Select(q => new NotificationLevelsRow(q, levels.TryGetValue(q.ExamType, out var l) ? l : Array.Empty<double>(), SaveNotificationLevels))));
    }

    /// <summary>Saves a row's levels; false (and the row keeps its text) when the save failed.</summary>
    private bool SaveNotificationLevels(NotificationLevelsRow row, IReadOnlyList<double> levels)
    {
        var done = levels.Count == 0 ? $"{row.ExamType}: no notification level set"
            : $"{row.ExamType}: notification levels {DoseNotificationLevels.Display(levels)} {row.Unit}";
        return Try("Dose notification levels", () => DoseNotificationLevels.Set(row.ExamType, levels), done,
            "Could not save the notification levels.");
    }
}

/// <summary>
/// An exam type and its dose notification levels on the Administration page: typed as "1; 3; 5" in the level quantity's
/// unit and saved with Apply (an empty field removes them).
/// </summary>
public partial class NotificationLevelsRow : ObservableObject
{
    private readonly Func<NotificationLevelsRow, IReadOnlyList<double>, bool> _save;
    private string _saved;

    public NotificationLevelsRow(DoseLevelQuantity quantity, IReadOnlyList<double> levels, Func<NotificationLevelsRow, IReadOnlyList<double>, bool> save)
    {
        Quantity = quantity;
        _save = save;
        _saved = _text = DoseNotificationLevels.Display(levels);
    }

    public DoseLevelQuantity Quantity { get; }
    public string ExamType => Quantity.ExamType;
    public string Unit => Quantity.Unit;

    /// <summary>"Estimated skin dose (Gy)": what the levels are compared with.</summary>
    public string QuantityLabel => Quantity.Label;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsChanged))] [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private string _text;

    /// <summary>The field differs from what is saved: Apply is offered.</summary>
    public bool IsChanged => !string.Equals((Text ?? string.Empty).Trim(), _saved, StringComparison.Ordinal);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => Problem is not null;

    partial void OnTextChanged(string value) => Problem = null;

    [RelayCommand(CanExecute = nameof(IsChanged))]
    private void Apply()
    {
        if (DoseNotificationLevels.ParseTyped(Text, out var problem) is not { } levels)
        {
            Problem = problem;
            return;
        }

        if (!_save(this, levels)) return;
        _saved = DoseNotificationLevels.Display(levels);
        Text = _saved;
        OnPropertyChanged(nameof(IsChanged));
        ApplyCommand.NotifyCanExecuteChanged();
    }
}
