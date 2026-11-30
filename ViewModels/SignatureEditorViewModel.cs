using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Signature group of a user account (own profile in Settings, or an administrator's account editor): a preview of the
/// handwritten signature printed on reports the user has signed, Upload Signature… and Remove. Only the account's owner or an
/// administrator may change it.
/// </summary>
public partial class SignatureEditorViewModel : ViewModelBase
{
    private readonly UserSignatures _store;
    private readonly int? _userId;

    /// <summary>The editor for <paramref name="userId"/>'s signature; <paramref name="store"/> defaults to the app's.</summary>
    public SignatureEditorViewModel(int? userId, UserSignatures? store = null)
    {
        _userId = userId;
        _store = store ?? UserSignatures.Default;
        Reload();
    }

    /// <summary>The stored signature, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSignature))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    private Bitmap? _preview;

    /// <summary>What went wrong with the last upload or removal; null when nothing did.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    /// <summary>True when a signature is stored.</summary>
    public bool HasSignature => Preview is not null;

    /// <summary>True when <see cref="Message"/> has text.</summary>
    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);

    /// <summary>True when the signed-in user may change this signature: their own, or any as an administrator.</summary>
    public bool CanEdit => _userId is { } id && (GlobalConfig.currentUser is not { } current || current.UserId == id || current.IsAdministrator);

    /// <summary>Picks a picture and stores it as the signature.</summary>
    [RelayCommand]
    private async Task Upload(Control? anchor)
    {
        if (_userId is not { } id || !CanEdit) return;
        Message = await AttemptAsync(async () =>
        {
            using var picked = await ImageService.PickImageAsync(anchor, "Select Signature Image");
            if (picked is null) return;
            using var stream = new MemoryStream();
            picked.Save(stream, new PngBitmapEncoderOptions());
            _store.Save(id, stream.ToArray());
            Reload();
        }, "Could not save the signature.");
    }

    /// <summary>Removes the stored signature.</summary>
    [RelayCommand(CanExecute = nameof(HasSignature))]
    private void Remove()
    {
        if (_userId is not { } id || !CanEdit) return;
        Message = Attempt(() =>
        {
            _store.Remove(id);
            Reload();
        }, "Could not remove the signature.");
    }

    private void Reload()
    {
        var previous = Preview;
        Preview = _store.Get(_userId) is { } bytes ? Load(bytes) : null;
        if (!ReferenceEquals(previous, Preview)) previous?.Dispose();
    }

    private static Bitmap? Load(byte[] bytes)
    {
        // A file that is not a picture shows as no signature (checked first, so the bitmap never throws on it).
        using (var probe = SkiaSharp.SKCodec.Create(new MemoryStream(bytes)))
        {
            if (probe is null)
            {
                LogService.Warn("The stored signature picture could not be shown.");
                return null;
            }
        }

        using var stream = new MemoryStream(bytes);
        return new Bitmap(stream);
    }
}
