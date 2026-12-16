using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Services.Reporting;

namespace Olympus_2.ViewModels;

/// <summary>
/// Certificate signature in Settings › Profile and signature (Q88): the person's own PFX file, kept on this computer only. Shows who it is
/// for, who issued it and its end, with a warning 30 days before. The password is used once to open the file and is not kept.
/// </summary>
public sealed partial class SigningCertificateViewModel : ViewModelBase
{
    private readonly SigningCertificates _store;
    private readonly Func<DateTime> _now;
    private byte[]? _file;

    public SigningCertificateViewModel(SigningCertificates store, Func<DateTime>? now = null)
    {
        (_store, _now) = (store, now ?? (() => DateTime.Now));
        Read();
    }

    /// <summary>The certificate kept here, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCertificate), nameof(SubjectText), nameof(IssuerText), nameof(EndText), nameof(WarningText), nameof(ChooseText))]
    private SigningCertificateInfo? _certificate;

    /// <summary>A certificate is kept but can't be read any more.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WarningText), nameof(CanRemove))]
    private bool _isUnreadable;

    public bool HasCertificate => Certificate is not null;
    public bool CanRemove => HasCertificate || IsUnreadable;
    public string SubjectText => Certificate is { } c ? $"For: {c.Subject}" : string.Empty;
    public string IssuerText => Certificate is { } c ? $"Issued by: {c.Issuer}" : string.Empty;
    public string EndText => Certificate is { } c ? $"Valid until: {c.Ends.ToIsoDay()}" : string.Empty;

    public string? WarningText => IsUnreadable
        ? "The certificate on this computer can't be read. New reports have no certificate signature until you add it again."
        : Certificate?.Warning(_now());

    public string ChooseText => CanRemove ? "Replace Certificate…" : "Choose Certificate…";

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFile))] private string? _fileName;

    /// <summary>A file was chosen and waits for its password.</summary>
    public bool HasFile => FileName is not null;

    [ObservableProperty] private string? _password;
    [ObservableProperty] private string? _message;

    private void Read()
    {
        Message = Attempt(() =>
        {
            Certificate = _store.Info();
            IsUnreadable = Certificate is null && _store.Exists;
        }, "Could not read the certificate.");
        OnPropertyChanged(nameof(CanRemove));
        OnPropertyChanged(nameof(ChooseText));
    }

    [RelayCommand]
    private async Task Choose(Control? anchor)
    {
        if (TopLevel.GetTopLevel(anchor) is not { } top) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose the certificate file",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Certificate with private key") { Patterns = ["*.pfx", "*.p12"], AppleUniformTypeIdentifiers = ["com.rsa.pkcs-12"], MimeTypes = ["application/x-pkcs12"] }]
        });
        if (files.FirstOrDefault() is not { } file) return;
        byte[]? bytes = null;
        Message = await AttemptAsync(async () =>
        {
            await using var stream = await file.OpenReadAsync();
            var buffer = new byte[SigningCertificates.MaxFileBytes + 1];
            var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false);
            if (read > SigningCertificates.MaxFileBytes) throw new InvalidOperationException("This file is too large for a certificate.");
            bytes = buffer[..read];
        }, "Could not read the file.");
        if (bytes is not null) Use(file.Name, bytes);
    }

    /// <summary>Takes a chosen file; Save Certificate then opens it with the password.</summary>
    internal void Use(string name, byte[] bytes) => (_file, FileName, Password, Message) = (bytes, name, null, null);

    [RelayCommand]
    private void Save()
    {
        if (_file is not { } file) return;
        var password = Password;
        Password = null;
        Message = Attempt(() => _store.Save(file, password, _now()), "Could not save the certificate.");
        if (Message is not null) return;
        (_file, FileName) = (null, null);
        Read();
    }

    [RelayCommand]
    private void CancelFile() => (_file, FileName, Password, Message) = (null, null, null, null);

    /// <summary>Takes the certificate off this computer; the reports signed with it stay as they are.</summary>
    [RelayCommand]
    private void Remove()
    {
        var failure = Attempt(_store.Remove, "Could not remove the certificate.");
        Read();
        Message = failure ?? Message;
    }
}
