using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

// Administration › Accounts › Import Accounts… (ADM.12): a CSV file of names, access levels and sites creates many accounts at once.
public partial class AdminViewModel
{
    private const string ImportAccountsTitle = "Import Accounts";

    /// <summary>Picks a CSV file and opens the Columns and Preview steps (<see cref="ImportAccountsViewModel"/>); the table is read again after an import.</summary>
    [RelayCommand]
    private async Task ImportAccounts(Control? anchor)
    {
        var topLevel = (anchor is null ? null : TopLevel.GetTopLevel(anchor))
                       ?? (Avalonia.Application.Current?.ApplicationLifetime as
                           Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (topLevel is null) return;
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import accounts (CSV)",
            AllowMultiple = false,
            FileTypeFilter = new[] { ExportService.CsvFile }
        });
        if (files.FirstOrDefault() is not { } file) return;

        CsvTable? table = null;
        var failed = await AttemptAsync(async () =>
        {
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream, detectEncodingFromByteOrderMarks: true);
            table = CsvReader.Read(await reader.ReadToEndAsync());
        }, "Could not read the file.");
        if (failed is not null)
        {
            NotifyUser(ImportAccountsTitle, failed, success: false);
            return;
        }
        if (table is null || table.Headers.Count == 0 || table.Rows.Count == 0)
        {
            NotifyUser(ImportAccountsTitle, "The file has no rows to import (the first row must name the columns).", success: false);
            return;
        }
        ShowImportAccounts(ImportAccountsViewModel.Create(Dialog, file.Name, table));
    }

    /// <summary>Opens the import dialog; after an import the accounts are read again.</summary>
    internal void ShowImportAccounts(ImportAccountsViewModel import) =>
        Dialog.CreateDialog(import)
            .WithSuccessCallback(_ =>
            {
                if (import.Created is { } created)
                    NotifyUser(ImportAccountsTitle, $"{created.Plural("account")} created. Each must change its own temporary password at first sign-in.");
                Refresh();
            })
            .Show();

    /// <summary>Invite a Client… (ADM.11): the wizard for one new client account; the table is read again once the account is made.</summary>
    [RelayCommand]
    private void InviteClient()
    {
        InviteClientViewModel? invite = null;
        if (Attempt(() => invite = InviteClientViewModel.Create(Dialog), "Could not read the accounts and sites.") is { } error)
        {
            NotifyUser("Invite a Client", error, success: false);
            return;
        }
        Dialog.CreateDialog(invite!)
            .WithSuccessCallback(_ =>
            {
                if (invite!.Created is { } created) NotifyUser("Invite a Client", $"Client account {created.Username} created.");
                Refresh();
            })
            .Show();
    }
}