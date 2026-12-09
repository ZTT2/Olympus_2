using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Dosimetry;

namespace Olympus_2.ViewModels;

// Administration › Practice › Dose Notification Levels (the notification-levels decision): one list of levels per exam type, empty by default.
public partial class AdminViewModel
{
    /// <summary>Each exam type's notification levels, in <see cref="Models.Dosimetry.DoseReport.ExamTypes"/> order.</summary>
    public BulkObservableCollection<NotificationLevelsRow> NotificationLevels { get; } = new();

    /// <summary>Saves a row's levels with Undo (ADM-08); false (and the row keeps its text) when the save failed.</summary>
    private bool SaveNotificationLevels(NotificationLevelsRow row, IReadOnlyList<double> was, IReadOnlyList<double> levels)
    {
        string Shown(IReadOnlyList<double> l) => l.Count == 0 ? "none" : $"{DoseNotificationLevels.Display(l)} {row.Unit}";
        return DoWithUndo("Dose notification levels", $"{row.ExamType} levels: {Shown(was)} → {Shown(levels)}",
            () => DoseNotificationLevels.Set(row.ExamType, levels),
            () => DoseNotificationLevels.Set(row.ExamType, was),
            () => _ = PracticeContent.ReloadAsync(), "Could not save the notification levels.");
    }
}

/// <summary>
/// An exam type and its dose notification levels on the Administration page: typed as "1; 3; 5" in the level quantity's
/// unit and saved when the field is left or Enter is pressed (ADM-08; an empty field removes them).
/// </summary>
public partial class NotificationLevelsRow : ObservableObject
{
    private readonly Func<NotificationLevelsRow, IReadOnlyList<double>, IReadOnlyList<double>, bool> _save;
    private IReadOnlyList<double> _savedLevels;
    private string _saved;

    public NotificationLevelsRow(DoseLevelQuantity quantity, IReadOnlyList<double> levels,
        Func<NotificationLevelsRow, IReadOnlyList<double>, IReadOnlyList<double>, bool> save)
    {
        Quantity = quantity;
        _save = save;
        _savedLevels = levels;
        _saved = _text = DoseNotificationLevels.Display(levels);
    }

    public DoseLevelQuantity Quantity { get; }
    public string ExamType => Quantity.ExamType;
    public string Unit => Quantity.Unit;

    /// <summary>"Estimated skin dose (Gy)": what the levels are compared with.</summary>
    public string QuantityLabel => Quantity.Label;

    /// <summary>The field's text; the view updates it when the field is left or Enter is pressed, which saves it.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsChanged))] [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private string _text;

    /// <summary>The field differs from what is saved.</summary>
    public bool IsChanged => !string.Equals((Text ?? string.Empty).Trim(), _saved, StringComparison.Ordinal);

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string? _problem;

    public bool HasProblem => Problem is not null;

    partial void OnTextChanged(string value)
    {
        Problem = null;
        if (IsChanged) Apply();
    }

    /// <summary>Saves the typed levels; a typing problem shows under the field and nothing is saved.</summary>
    [RelayCommand(CanExecute = nameof(IsChanged))]
    private void Apply()
    {
        if (!IsChanged) return;
        if (DoseNotificationLevels.ParseTyped(Text, out var problem) is not { } levels)
        {
            Problem = problem;
            return;
        }

        if (!_save(this, _savedLevels, levels)) return;
        _savedLevels = levels;
        _saved = DoseNotificationLevels.Display(levels);
        Text = _saved;
        OnPropertyChanged(nameof(IsChanged));
        ApplyCommand.NotifyCanExecuteChanged();
    }
}
