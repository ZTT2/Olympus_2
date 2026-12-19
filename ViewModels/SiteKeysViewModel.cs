using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>One line of the keys list: the item, where it stands, and the button for the next step (Sign Out, Return or Found).</summary>
public sealed class SiteKeyRow(SiteKey key, DateTime today, IRelayCommand<SiteKeyRow> next, IRelayCommand<SiteKeyRow> edit)
{
    public SiteKey Key { get; } = key;

    public string Title => string.IsNullOrWhiteSpace(Key.Identifier) ? Key.Label : $"{Key.Label} ({Key.Identifier})";

    public string Detail => Key.KindText + (string.IsNullOrWhiteSpace(Key.Notes) ? "" : " · " + Key.Notes);

    public string StateText => Key.StateText(today);

    public string StatusText => Key.StateOn(today) switch { KeyState.Lost => "Lost", KeyState.Overdue => "Overdue", KeyState.Out => "Out", _ => "In office" };

    public string Tone => Key.Tone(today);

    /// <summary>"Sign Out…" for an item in the office, "Return" for one that is out or overdue, "Found" for one that is lost.</summary>
    public string NextText => Key.StateOn(today) switch { KeyState.InOffice => "Sign Out…", KeyState.Lost => "Found", _ => "Return" };

    public IRelayCommand<SiteKeyRow> NextCommand { get; } = next;

    public IRelayCommand<SiteKeyRow> EditCommand { get; } = edit;
}

/// <summary>
/// Keys and Badges (B3.01): a site's keys, badges, fobs and codes the practice holds, who has each, when it is due back, and which are lost. The list is first; Add, Edit and
/// Sign Out open one small form under it. An item past its due-back day shows in Do next on the Dashboard.
/// </summary>
public sealed partial class SiteKeysViewModel : ViewModelBase
{
    public const int DefaultDays = 7;

    private readonly DialogManager? _dialog;
    private readonly int _siteId;
    private readonly Func<DateTime> _today;
    private int _editId;
    private SiteKey? _signing;

    public SiteKeysViewModel(DialogManager? dialog, Sites site, Func<DateTime>? today = null)
    {
        _dialog = dialog;
        _siteId = site.SiteID ?? 0;
        _today = today ?? (() => DateTime.Today);
        Lead = site.Name ?? "Site";
        KindChoices = SiteKeys.Kinds.Select(k => k.Text).ToList();
        HolderChoices = UserManager.GetUsers().Where(u => u.CanUsePhysicistApplications).Select(u => u.DisplayName).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToList();
        Reload();
    }

    public string Lead { get; }

    public IReadOnlyList<string> KindChoices { get; }

    public IReadOnlyList<string> HolderChoices { get; }

    public ObservableCollection<SiteKeyRow> Rows { get; } = [];

    public bool HasNoRows => Rows.Count == 0;

    [ObservableProperty] private string _summary = "";

    // ---- the form under the list

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(ShowEditForm), nameof(ShowSignOutForm), nameof(ShowForm), nameof(FormTitle), nameof(CanDelete))]
    private FormMode _mode;

    public bool ShowEditForm => Mode == FormMode.Edit;

    public bool ShowSignOutForm => Mode == FormMode.SignOut;

    public bool ShowForm => Mode != FormMode.None;

    public bool CanDelete => ShowEditForm && _editId != 0;

    public string FormTitle => Mode switch
    {
        FormMode.SignOut => $"Sign out {_signing?.Label}",
        FormMode.Edit => _editId == 0 ? "Add an item" : "Change the item",
        _ => ""
    };

    [ObservableProperty] private string? _kind = "Key";
    [ObservableProperty] private string? _label;
    [ObservableProperty] private string? _identifier;
    [ObservableProperty] private string? _notes;
    [ObservableProperty] private string? _holder;
    [ObservableProperty] private DateTime? _dueBack;
    [ObservableProperty] private string? _validationMessage;

    public enum FormMode { None, Edit, SignOut }

    private void Reload()
    {
        var today = _today();
        var keys = SiteKeys.ForSite(_siteId, today);
        Rows.Clear();
        foreach (var key in keys) Rows.Add(new SiteKeyRow(key, today, NextCommand, EditRowCommand));
        OnPropertyChanged(nameof(HasNoRows));
        var out_ = keys.Count(k => k.StateOn(today) is KeyState.Out);
        var overdue = keys.Count(k => k.StateOn(today) == KeyState.Overdue);
        var lost = keys.Count(k => k.StateOn(today) == KeyState.Lost);
        Summary = keys.Count == 0 ? "" : string.Join(", ", new[]
        {
            $"{keys.Count} item{(keys.Count == 1 ? "" : "s")}", out_ > 0 ? $"{out_} out" : null, overdue > 0 ? $"{overdue} overdue" : null, lost > 0 ? $"{lost} lost" : null
        }.OfType<string>());
    }

    [RelayCommand]
    private void Add()
    {
        ValidationMessage = null;
        (_editId, _signing) = (0, null);
        (Kind, Label, Identifier, Notes) = ("Key", null, null, null);
        Mode = FormMode.Edit;
        OnPropertyChanged(nameof(FormTitle));
    }

    [RelayCommand]
    private void EditRow(SiteKeyRow? row)
    {
        if (row is null) return;
        ValidationMessage = null;
        (_editId, _signing) = (row.Key.Id, null);
        (Kind, Label, Identifier, Notes) = (row.Key.KindText, row.Key.Label, row.Key.Identifier, row.Key.Notes);
        Mode = FormMode.Edit;
        OnPropertyChanged(nameof(FormTitle));
    }

    /// <summary>Sign Out… opens the form; Return and Found act at once.</summary>
    [RelayCommand]
    private void Next(SiteKeyRow? row)
    {
        if (row is null) return;
        ValidationMessage = null;
        var today = _today();
        switch (row.Key.StateOn(today))
        {
            case KeyState.InOffice:
                _signing = row.Key;
                Holder = GlobalConfig.currentUser?.DisplayName is { } me && HolderChoices.Contains(me) ? me : null;
                DueBack = today.AddDays(DefaultDays);
                Mode = FormMode.SignOut;
                OnPropertyChanged(nameof(FormTitle));
                break;
            case KeyState.Lost:
                Run(() => SiteKeys.SetLost(row.Key.Id, false, today), "Could not mark it found.");
                break;
            default:
                Run(() => SiteKeys.Return(row.Key.Id, today), "Could not take it back.");
                break;
        }
    }

    [RelayCommand]
    private void MarkLost(SiteKeyRow? row)
    {
        if (row is null) return;
        Run(() => SiteKeys.SetLost(row.Key.Id, true, _today()), "Could not mark it lost.");
    }

    [RelayCommand]
    private void Save()
    {
        ValidationMessage = null;
        if (Mode == FormMode.SignOut)
        {
            if (_signing is null) return;
            var today = _today();
            if (SiteKeys.SignOutProblem(_signing, Holder, DueBack, today) is { } problem) { ValidationMessage = problem; return; }
            var holder = UserManager.GetUsers().FirstOrDefault(u => u.DisplayName == Holder);
            Run(() => SiteKeys.SignOut(_signing.Id, holder?.UserId, Holder!, DueBack, today), "Could not sign it out.");
            return;
        }

        var key = SiteKeys.Kinds.FirstOrDefault(k => k.Text == Kind).Key;
        if (SiteKeys.Problem(key, Label, Identifier) is { } bad) { ValidationMessage = bad; return; }
        Run(() => SiteKeys.Save(_editId, _siteId, key!, Label, Identifier, Notes), "Could not save the item.");
    }

    [RelayCommand]
    private void Delete()
    {
        if (_editId == 0) return;
        Run(() => SiteKeys.Delete(_editId), "Could not delete the item.");
    }

    [RelayCommand]
    private void CancelForm()
    {
        ValidationMessage = null;
        Mode = FormMode.None;
    }

    private void Run(Action action, string failure)
    {
        if (Attempt(action, failure) is { } problem)
        {
            ValidationMessage = problem;
            return;
        }

        Mode = FormMode.None;
        Reload();
    }

    [RelayCommand]
    private void Close() => _dialog?.Close(this, new CloseDialogOptions { Success = true });
}
