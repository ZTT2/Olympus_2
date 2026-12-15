using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The "Visit prep list" dialog (Q65) of a site or of one planned visit: what the site gets ready before the physicist comes, one
/// line each. An empty list takes the site's list (for a visit) or the practice's list (for a site) again.
/// </summary>
public partial class PrepListViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly string _scope;
    private readonly int _id;

    public PrepListViewModel(DialogManager dialog, string scope, int id, string name)
    {
        _dialog = dialog;
        _scope = scope;
        _id = id;
        Lead = name;
        Text = string.Join(Environment.NewLine, VisitReminders.PrepOf(scope, id) ?? []);
        Hint = scope == VisitReminders.ScopeVisit
            ? "One line each. Leave it empty to use the site's list. The reminder goes two days before the visit, when visit reminders are switched on in Settings."
            : "One line each. Leave it empty to use the practice's list. It is used for every visit of this site.";
        Defaults = string.Join(Environment.NewLine, VisitReminders.PracticePrep());
    }

    public string Title => "Visit prep list";
    public string Lead { get; }
    public string Hint { get; }

    /// <summary>The list this one replaces, shown so the user can start from it.</summary>
    public string Defaults { get; }

    [ObservableProperty] private string? _text;
    [ObservableProperty] private string? _validationMessage;

    [RelayCommand]
    private void UseDefaults() => Text = Defaults;

    [RelayCommand]
    private void Save()
    {
        var lines = (Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (lines.Any(l => l.Length > 200)) { ValidationMessage = "Keep each line to 200 characters."; return; }
        if (lines.Count > 12) { ValidationMessage = "Keep the list to 12 lines."; return; }
        if (Attempt(() => VisitReminders.SetPrep(_scope, _id, lines), "Could not save the list.") is { } failed)
        {
            ValidationMessage = failed;
            return;
        }

        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this);

    /// <summary>Opens the dialog for a site or a visit; returns the problem to tell the user, or null.</summary>
    public static string? Open(DialogManager dialog, string scope, int id, string name)
    {
        if (!ClientAccess.CanEdit(GlobalConfig.currentUser)) return "Only staff who can edit sites change a prep list.";
        UnitTabDialogs.Ensure<Views.PrepListView, PrepListViewModel>(dialog);
        dialog.CreateDialog(new PrepListViewModel(dialog, scope, id, name)).Dismissible().Show();
        return null;
    }
}
