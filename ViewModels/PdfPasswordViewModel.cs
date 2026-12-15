using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// Q89: "Lock with a password…" on the Saved toast of a PDF export. Asks for a password twice and saves a locked copy next to the PDF
/// ("Report (locked).pdf"); the saved PDF stays as it is. The password is held only in this dialog: never stored, logged or shown.
/// </summary>
public partial class PdfPasswordViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly string _path;

    public PdfPasswordViewModel(DialogManager dialog, string path)
    {
        _dialog = dialog;
        _path = path;
    }

    public string DialogTitle => "Lock with a password";
    public string Lead => $"Saves a locked copy of {Path.GetFileName(_path)} that opens only with the password. The password is not kept anywhere: write it down for the person who gets the file.";

    [ObservableProperty] private string? _password;
    [ObservableProperty] private string? _confirm;
    [ObservableProperty] private string? _problem;

    /// <summary>The path of the locked copy, once saved.</summary>
    public string? LockedPath { get; private set; }

    /// <summary>"Report (locked).pdf", or "Report (locked 2).pdf" when that name is taken. The saved PDF is never replaced.</summary>
    internal static string LockedNameFor(string path, Func<string, bool>? exists = null)
    {
        exists ??= File.Exists;
        var folder = Path.GetDirectoryName(path) ?? "";
        var stem = Path.GetFileNameWithoutExtension(path);
        var candidate = Path.Combine(folder, $"{stem} (locked).pdf");
        for (var n = 2; exists(candidate); n++) candidate = Path.Combine(folder, $"{stem} (locked {n}).pdf");
        return candidate;
    }

    [RelayCommand]
    private async Task Lock()
    {
        Problem = PdfPassword.Problem(Password) ?? (Password == Confirm ? null : "The two passwords are not the same.");
        if (Problem is not null) return;
        var password = Password;
        var ok = await TryAsync("Lock PDF", async () =>
        {
            var pdf = await File.ReadAllBytesAsync(_path);
            var locked = await Task.Run(() => PdfPassword.Protect(pdf, password));
            var target = LockedNameFor(_path);
            await using (var stream = new FileStream(target, FileMode.CreateNew, FileAccess.Write)) await stream.WriteAsync(locked);
            LockedPath = target;
        }, failure: "Could not lock the PDF with a password.");
        Password = Confirm = null;
        if (!ok) return;
        _dialog.Close(this, new CloseDialogOptions { Success = true });
        if (LockedPath is { } path) UserNotices.FileSaved(path);
    }

    [RelayCommand]
    private void Cancel()
    {
        Password = Confirm = null;
        _dialog.Close(this, new CloseDialogOptions { Success = false });
    }
}
