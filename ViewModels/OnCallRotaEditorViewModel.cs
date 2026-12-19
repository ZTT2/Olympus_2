using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One line of the rota as the administrator sees it.</summary>
public sealed record OnCallLineRow(OnCallWeek Line)
{
    public string Title => Line.WeekText;
    public string Detail => Line.Text + (string.IsNullOrWhiteSpace(Line.Notes) ? "" : $" ({Line.Notes})");
}

/// <summary>Administration › Practice › On-call rota (B3.03): who is on call each week, their phone and hours. Clients see this week's lines on their dashboard.</summary>
public sealed partial class OnCallRotaEditorViewModel : ViewModelBase
{
    private readonly Func<DateTime> _today;
    private readonly Dictionary<string, int?> _staff;

    public OnCallRotaEditorViewModel(Func<DateTime>? today = null)
    {
        _today = today ?? (() => DateTime.Today);
        _week = OnCallRota.Monday(_today());
        _staff = LoadStaff();
        StaffChoices = _staff.Keys.ToList();
        Load();
    }

    private static Dictionary<string, int?> LoadStaff()
    {
        try
        {
            return UserManager.GetUsers().Where(u => u.AccessLevel != AccessLevels.Client).OrderBy(u => u.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .GroupBy(u => u.DisplayName).ToDictionary(g => g.Key, g => g.First().UserId);
        }
        catch (Microsoft.Data.Sqlite.SqliteException)
        {
            return [];
        }
    }

    public IReadOnlyList<string> StaffChoices { get; }
    public ObservableCollection<OnCallLineRow> Rows { get; } = [];

    [ObservableProperty] private DateTime? _week;
    [ObservableProperty] private string? _person;
    [ObservableProperty] private string? _phone;
    [ObservableProperty] private string? _hours;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _pickedStaff;
    [ObservableProperty] private int _editingId;
    [ObservableProperty] private string _saveText = "Add to Rota";
    [ObservableProperty] private bool _hasRows;

    public int MaxLength => OnCallRota.MaxLength;
    public bool IsEditing => EditingId != 0;

    partial void OnEditingIdChanged(int value) => OnPropertyChanged(nameof(IsEditing));

    partial void OnPickedStaffChanged(string? value)
    {
        if (value is not null) Person = value;
    }

    public void Load()
    {
        Rows.Clear();
        foreach (var line in OnCallRota.Upcoming(_today())) Rows.Add(new OnCallLineRow(line));
        HasRows = Rows.Count > 0;
    }

    private int? PersonUserId => Person is { } p && _staff.TryGetValue(p.Trim(), out var id) ? id : null;

    [RelayCommand]
    private void Save()
    {
        Message = null;
        if (OnCallRota.Problem(Week, Person, Phone, Hours, Notes) is { } problem)
        {
            Message = problem;
            return;
        }

        if (Attempt(() => OnCallRota.Save(EditingId, Week, PersonUserId, Person, Phone, Hours, Notes), "Could not save the rota line.") is { } failed)
        {
            Message = failed;
            return;
        }

        Message = EditingId == 0 ? "Added." : "Saved.";
        ClearForm();
        Load();
    }

    [RelayCommand]
    private void Edit(OnCallLineRow? row)
    {
        if (row is null) return;
        var l = row.Line;
        EditingId = l.Id;
        Week = l.WeekStart;
        Person = l.Person;
        Phone = l.Phone;
        Hours = l.Hours;
        Notes = l.Notes;
        SaveText = "Save Line";
        Message = null;
    }

    [RelayCommand]
    private void Remove(OnCallLineRow? row)
    {
        if (row is null) return;
        if (Attempt(() => OnCallRota.Delete(row.Line.Id), "Could not remove the line.") is { } failed)
        {
            Message = failed;
            return;
        }

        if (EditingId == row.Line.Id) ClearForm();
        Message = "Removed.";
        Load();
    }

    [RelayCommand]
    private void CancelEdit() => ClearForm();

    private void ClearForm()
    {
        EditingId = 0;
        Person = Phone = Hours = Notes = PickedStaff = null;
        SaveText = "Add to Rota";
    }
}
