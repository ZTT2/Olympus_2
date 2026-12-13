using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// The Signature group of a user account (own profile in Settings, or an administrator's account editor): a preview of the
/// handwritten signature printed on reports the user has signed, Upload Signature… and Remove. Only the account's owner or an
/// administrator may change it. SET.04: Full or Initials (two pictures kept), Draw… on a pad with the mouse or a pen instead of
/// importing a picture, and a preview of the signature block as it stamps on a report.
/// </summary>
public partial class SignatureEditorViewModel : ViewModelBase
{
    private readonly UserSignatures _store;
    private readonly int? _userId;

    /// <summary>The editor for <paramref name="userId"/>'s signature; <paramref name="store"/> defaults to the app's.</summary>
    /// <param name="stampName">The name and credentials printed under the signature ("Dana Reyes, MSc, DABR"); none hides the stamp preview.</param>
    public SignatureEditorViewModel(int? userId, UserSignatures? store = null, string? stampName = null)
    {
        _userId = userId;
        _store = store ?? UserSignatures.Default;
        StampName = string.IsNullOrWhiteSpace(stampName) ? null : stampName.Trim();
        Reload();
    }

    /// <summary>The picture shown and changed: the full signature or the initials.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFull), nameof(IsInitials), nameof(EmptyText), nameof(UploadText), nameof(ShowsStamp))]
    private SignatureKind _kind = SignatureKind.Full;

    public bool IsFull
    {
        get => Kind == SignatureKind.Full;
        set { if (value) Kind = SignatureKind.Full; }
    }

    public bool IsInitials
    {
        get => Kind == SignatureKind.Initials;
        set { if (value) Kind = SignatureKind.Initials; }
    }

    partial void OnKindChanged(SignatureKind value)
    {
        IsDrawing = false;
        Ink.Clear();
        Message = null;
        Reload();
    }

    [RelayCommand]
    private void ShowFull() => Kind = SignatureKind.Full;

    [RelayCommand]
    private void ShowInitials() => Kind = SignatureKind.Initials;

    /// <summary>The stored picture of the chosen kind, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSignature), nameof(ShowsStamp))]
    [NotifyCanExecuteChangedFor(nameof(RemoveCommand))]
    private Bitmap? _preview;

    /// <summary>What went wrong with the last upload or removal; null when nothing did.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string? _message;

    /// <summary>True when a picture of the chosen kind is stored.</summary>
    public bool HasSignature => Preview is not null;

    /// <summary>True when <see cref="Message"/> has text.</summary>
    public bool HasMessage => !string.IsNullOrWhiteSpace(Message);

    public string EmptyText => IsInitials ? "No initials yet" : "No signature uploaded";

    public string UploadText => IsInitials ? "Upload Initials…" : "Upload Signature…";

    /// <summary>The name and credentials under the signature on a report.</summary>
    public string? StampName { get; }

    /// <summary>The report stamp preview shows: a full signature is stored and the name is known.</summary>
    public bool ShowsStamp => IsFull && HasSignature && StampName is not null && !IsDrawing;

    /// <summary>True when the signed-in user may change this signature: their own, or any as an administrator.</summary>
    public bool CanEdit => _userId is { } id && (GlobalConfig.currentUser is not { } current || current.UserId == id || current.IsAdministrator);

    /// <summary>The pad's strokes while drawing.</summary>
    public SignatureInk Ink { get; } = new();

    /// <summary>The draw pad shows in place of the preview.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsStamp))]
    private bool _isDrawing;

    /// <summary>Draw…: an empty pad in place of the preview.</summary>
    [RelayCommand]
    private void Draw()
    {
        if (!CanEdit) return;
        Ink.Clear();
        Message = null;
        IsDrawing = true;
    }

    /// <summary>Clear: the pad is empty again.</summary>
    [RelayCommand]
    private void ClearInk() => Ink.Clear();

    /// <summary>Cancel: the pad closes and nothing changes.</summary>
    [RelayCommand]
    private void CancelDrawing()
    {
        Ink.Clear();
        IsDrawing = false;
    }

    /// <summary>Use Drawing: the strokes become the picture of the chosen kind, as an uploaded one would.</summary>
    [RelayCommand]
    private void SaveDrawing()
    {
        if (_userId is not { } id || !CanEdit) return;
        if (Ink.ToPng() is not { } png)
        {
            Message = "Draw on the pad first.";
            return;
        }
        var kind = Kind;
        Message = Attempt(() =>
        {
            _store.Save(id, png, kind);
            Ink.Clear();
            IsDrawing = false;
            Reload();
        }, IsInitials ? "Could not save the initials." : "Could not save the signature.");
    }

    /// <summary>Picks a picture and stores it as the signature (or the initials).</summary>
    [RelayCommand]
    private async Task Upload(Control? anchor)
    {
        if (_userId is not { } id || !CanEdit) return;
        var kind = Kind;
        Message = await AttemptAsync(async () =>
        {
            using var picked = await ImageService.PickImageAsync(anchor, kind == SignatureKind.Initials ? "Select Initials Image" : "Select Signature Image");
            if (picked is null) return;
            using var stream = new MemoryStream();
            picked.Save(stream, new PngBitmapEncoderOptions());
            _store.Save(id, stream.ToArray(), kind);
            Reload();
        }, "Could not save the signature.");
    }

    /// <summary>Removes the stored picture of the chosen kind.</summary>
    [RelayCommand(CanExecute = nameof(HasSignature))]
    private void Remove()
    {
        if (_userId is not { } id || !CanEdit) return;
        var kind = Kind;
        Message = Attempt(() =>
        {
            _store.Remove(id, kind);
            Reload();
        }, "Could not remove the signature.");
    }

    private void Reload()
    {
        var previous = Preview;
        Preview = _store.Get(_userId, Kind) is { } bytes ? Load(bytes) : null;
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
