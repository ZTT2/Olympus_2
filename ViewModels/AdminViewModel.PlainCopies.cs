using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>Administration › Backups and recovery: the unencrypted copies that the encryption upgrade kept (<see cref="DatabaseEncryption.PlainCopies"/>).</summary>
public partial class AdminViewModel
{
    public bool HasPlainCopies => DatabaseEncryption.PlainCopies().Count > 0;

    public string PlainCopiesText
    {
        get
        {
            var copies = DatabaseEncryption.PlainCopies();
            var sentence = copies.Count == 1 ? "1 unencrypted copy" : $"{copies.Count.ToString(CultureInfo.CurrentCulture)} unencrypted copies";
            return $"{sentence} of the database from before encryption ({BackupService.FormatSize(copies.Sum(c => c.Size))}): {DatabaseEncryption.BeforeEncryptionFolder}. " +
                   "Everybody who can open this folder can read the records. " +
                   (DatabaseEncryption.KeepsPlainCopies
                       ? "Olympus keeps them because it started with an empty database: delete them when you have your records back, or do not need them."
                       : $"Olympus deletes each one {DatabaseEncryption.BeforeEncryptionKeep.Days.Plural("day")} after it was made.");
        }
    }

    [RelayCommand]
    private async Task OpenPlainCopiesFolder(Control? anchor)
    {
        if (!await LauncherService.OpenFolderAsync(anchor, DatabaseEncryption.BeforeEncryptionFolder))
            NotifyUser("Backups", "The folder could not be opened.", success: false);
    }

    [RelayCommand]
    private void DeletePlainCopies() =>
        Dialog.CreateDialog("Delete the unencrypted copies?",
                DatabaseEncryption.KeepsPlainCopies
                    ? "They can be all that is left of the lost database. They cannot be brought back. The encrypted backups stay."
                    : "They cannot be brought back. The encrypted backups stay.")
            .WithPrimaryButton("Delete Copies", DeletePlainCopiesNow, DialogButtonStyle.Destructive)
            .WithCancelButton("Cancel")
            .Dismissible()
            .Show();

    internal void DeletePlainCopiesNow()
    {
        var left = 0;
        if (Try("Backups", () => left = DatabaseEncryption.DeletePlainCopies(), failure: "The copies could not be deleted."))
            NotifyUser("Backups", left == 0 ? "The unencrypted copies are deleted" : $"{left.Plural("copy", "copies")} could not be deleted. Another program can have the file open.", success: left == 0);
        OnPropertyChanged(nameof(HasPlainCopies));
        OnPropertyChanged(nameof(PlainCopiesText));
    }
}
