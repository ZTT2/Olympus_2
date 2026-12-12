using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Import Accounts… (Administration › Accounts, ADM.12): the Columns step maps each column of a CSV file to a field (guessed
/// from the headers, shared block #17); Preview checks every row and shows the account it creates or why it is skipped; Import
/// creates them in one transaction, each with its own random temporary password, and the Passwords step shows those once so
/// the administrator can hand them out. Every new account must change its password at first sign-in.
/// </summary>
public sealed partial class ImportAccountsViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly CsvTable _table;
    private readonly Func<(IEnumerable<string> Usernames, IReadOnlyList<Sites> Sites)> _existing;
    private readonly Func<IReadOnlyList<AccountImportRow>, IReadOnlyList<ImportedAccount>> _import;

    /// <param name="existing">Reads the usernames and sites the rows are checked against (tests pass their own).</param>
    /// <param name="import">Creates the accounts (<see cref="UserManager.ImportAccounts"/>; tests pass their own).</param>
    public ImportAccountsViewModel(DialogManager dialog, string fileName, CsvTable table,
        Func<(IEnumerable<string> Usernames, IReadOnlyList<Sites> Sites)> existing,
        Func<IReadOnlyList<AccountImportRow>, IReadOnlyList<ImportedAccount>> import)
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
            rows => UserManager.ImportAccounts(rows));

    public string FileName { get; }

    public string Lead => IsDone
        ? $"{Created.GetValueOrDefault().Plural("account")} created. Give each person their temporary password: it shows only now. Each must choose their own at first sign-in."
        : IsPreview
            ? $"{FileName}: {Plan?.Summary}. Existing usernames are skipped, never changed. Each new account gets its own temporary password."
            : $"{FileName}: {_table.Rows.Count.Plural("row")}. Choose the field each column fills; columns set to (don't import) are left out.";

    public ObservableCollection<CsvColumnRow> Columns { get; }

    public ObservableCollection<AccountImportRow> Rows { get; } = new();

    /// <summary>The access levels a row without one can get (an administrator is added one at a time).</summary>
    public IReadOnlyList<string> LevelChoices { get; } = AccountImport.ImportableLevels.Select(l => AccessLevels.Name(l)).ToList();

    /// <summary>The access level of rows whose file has none (Client by default).</summary>
    [ObservableProperty] private string _defaultLevel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsColumns), nameof(IsPreviewStep), nameof(Lead), nameof(PrimaryText))]
    private bool _isPreview;

    /// <summary>The Passwords step: the accounts are created and their temporary passwords show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsColumns), nameof(IsPreviewStep), nameof(Lead), nameof(PrimaryText))]
    private bool _isDone;

    public bool IsColumns => !IsPreview && !IsDone;

    /// <summary>The Preview step is showing (not once the accounts are created).</summary>
    public bool IsPreviewStep => IsPreview && !IsDone;

    public string PrimaryText => IsDone ? "Done" : IsPreview ? "Import" : "Preview";

    [ObservableProperty] private string? _validationMessage;

    /// <summary>A short note after Copy ("Copied.").</summary>
    [ObservableProperty] private string? _copyStatus;

    /// <summary>The checked rows shown in Preview; null in the Columns step.</summary>
    public AccountImportPlan? Plan { get; private set; }

    /// <summary>How many accounts Import created; null until it ran.</summary>
    public int? Created => Imported?.Count;

    /// <summary>The accounts Import created with their temporary passwords; null until it ran. Kept only while the dialog is open.</summary>
    public IReadOnlyList<ImportedAccount>? Imported { get; private set; }

    /// <summary>The Passwords step's text: one "username, temporary password" line per account, to copy.</summary>
    public string PasswordsText => Imported is { } list
        ? string.Join(Environment.NewLine, list.Select(a => $"{a.Username}, {a.TemporaryPassword}"))
        : string.Empty;

    public IReadOnlyList<AccountImportField> Mapping => Columns.Select(c => ((AccountImportFieldInfo)c.Field).Field).ToList();

    /// <summary>Preview in the Columns step, Import in Preview, Done in Passwords (Enter in the dialog).</summary>
    [RelayCommand]
    private void Next()
    {
        ValidationMessage = null;
        if (IsDone)
        {
            _dialog.Close(this, new CloseDialogOptions { Success = true });
            return;
        }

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
        IReadOnlyList<ImportedAccount>? imported = null;
        if (Attempt(() => imported = _import(ready.Ready), "Could not import. No account was created.") is { } error)
        {
            ValidationMessage = error;
            return;
        }
        Imported = imported;
        OnPropertyChanged(nameof(Created));
        OnPropertyChanged(nameof(PasswordsText));
        IsDone = true;
    }

    /// <summary>Back to the Columns step from Preview.</summary>
    [RelayCommand]
    private void Back()
    {
        if (IsDone) return;
        ValidationMessage = null;
        IsPreview = false;
    }

    /// <summary>Copies the usernames and temporary passwords.</summary>
    [RelayCommand]
    private async Task CopyPasswords(Control? anchor)
    {
        if (!IsDone) return;
        if (TopLevel.GetTopLevel(anchor)?.Clipboard is not { } clipboard)
        {
            CopyStatus = "The clipboard can't be reached. Write the passwords down.";
            return;
        }
        await clipboard.SetTextAsync(PasswordsText);
        CopyStatus = "Copied. Give each person only their own line, then clear the clipboard.";
    }

    /// <summary>Cancel, Esc or the close button. Once the accounts are created it closes as Done: they stay created.</summary>
    [RelayCommand]
    private void Cancel() => _dialog.Close(this, new CloseDialogOptions { Success = IsDone });
}
