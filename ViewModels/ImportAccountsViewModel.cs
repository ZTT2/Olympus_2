using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Import Accounts… (Administration › Accounts, ADM.12): the Columns step maps each column of a CSV file to a field (guessed
/// from the headers, shared block #17); Preview checks every row and shows the account it creates or why it is skipped, with
/// the temporary password every new account must change at first sign-in; Import creates them in one transaction.
/// </summary>
public sealed partial class ImportAccountsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly CsvTable _table;
    private readonly Func<(IEnumerable<string> Usernames, IReadOnlyList<Sites> Sites)> _existing;
    private readonly Func<IReadOnlyList<AccountImportRow>, string, int> _import;

    /// <param name="existing">Reads the usernames and sites the rows are checked against (tests pass their own).</param>
    /// <param name="import">Creates the accounts (<see cref="UserManager.ImportAccounts"/>; tests pass their own).</param>
    public ImportAccountsViewModel(DialogManager dialog, string fileName, CsvTable table,
        Func<(IEnumerable<string> Usernames, IReadOnlyList<Sites> Sites)> existing, Func<IReadOnlyList<AccountImportRow>, string, int> import)
    {
        _dialog = dialog;
        _table = table;
        _existing = existing;
        _import = import;
        FileName = fileName;
        Columns = CsvColumnRow.For(table, AccountImport.Fields, AccountImport.GuessMapping(table.Headers).Select(AccountImport.Info).ToList());
        _defaultLevel = LevelChoices[0];
    }

    /// <summary>The dialog over the database of this installation.</summary>
    public static ImportAccountsViewModel Create(DialogManager dialog, string fileName, CsvTable table) =>
        new(dialog, fileName, table,
            () => (UserManager.GetUsers().Select(u => u.Username ?? string.Empty), EquipmentManager.GetSites()),
            UserManager.ImportAccounts);

    public string FileName { get; }

    public string Lead => IsPreview
        ? $"{FileName}: {Plan?.Summary}. Existing usernames are skipped, never changed."
        : $"{FileName}: {_table.Rows.Count.Plural("row")}. Choose the field each column fills; columns set to (don't import) are left out.";

    public ObservableCollection<CsvColumnRow> Columns { get; }

    public ObservableCollection<AccountImportRow> Rows { get; } = new();

    /// <summary>The access levels a row without one can get (an administrator is added one at a time).</summary>
    public IReadOnlyList<string> LevelChoices { get; } = AccountImport.ImportableLevels.Select(l => AccessLevels.Name(l)).ToList();

    /// <summary>The access level of rows whose file has none (Client by default).</summary>
    [ObservableProperty] private string _defaultLevel;

    /// <summary>The password every new account signs in with once, then must change.</summary>
    [ObservableProperty] private string? _temporaryPassword;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsColumns), nameof(Lead), nameof(PrimaryText))]
    private bool _isPreview;

    public bool IsColumns => !IsPreview;

    public string PrimaryText => IsPreview ? "Import" : "Preview";

    [ObservableProperty] private string? _validationMessage;

    /// <summary>The checked rows shown in Preview; null in the Columns step.</summary>
    public AccountImportPlan? Plan { get; private set; }

    /// <summary>How many accounts Import created; null until it ran.</summary>
    public int? Created { get; private set; }

    public IReadOnlyList<AccountImportField> Mapping => Columns.Select(c => ((AccountImportFieldInfo)c.Field).Field).ToList();

    /// <summary>Preview in the Columns step, Import in Preview (Enter in the dialog).</summary>
    [RelayCommand]
    private void Next()
    {
        ValidationMessage = null;
        if (!IsPreview)
        {
            if (AccountImport.MappingProblem(Mapping) is { } problem)
            {
                ValidationMessage = problem;
                return;
            }
            AccountImportPlan? plan = null;
            if (Attempt(() =>
                {
                    var (usernames, sites) = _existing();
                    plan = AccountImport.Plan(_table, Mapping, AccessLevels.FromName(DefaultLevel), usernames, sites);
                }, "Could not read the accounts and sites to compare with.") is { } failed)
            {
                ValidationMessage = failed;
                return;
            }
            Plan = plan;
            Rows.Clear();
            foreach (var row in plan!.Rows) Rows.Add(row);
            IsPreview = true;
            return;
        }

        if (Plan is not { } ready || ready.Ready.Count == 0)
        {
            ValidationMessage = "Nothing to import: every row is skipped.";
            return;
        }
        if (UserManager.PasswordProblem(TemporaryPassword) is { } passwordProblem)
        {
            ValidationMessage = $"Temporary password: {passwordProblem}";
            return;
        }
        int created = 0;
        if (Attempt(() => created = _import(ready.Ready, TemporaryPassword!), "Could not import. No account was created.") is { } error)
        {
            ValidationMessage = error;
            return;
        }
        Created = created;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
    }

    /// <summary>Back to the Columns step from Preview.</summary>
    [RelayCommand]
    private void Back()
    {
        ValidationMessage = null;
        IsPreview = false;
    }

    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = false });
}
