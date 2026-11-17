using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// One step card in the walkthrough editor: an editable view of a <see cref="WalkthroughStep"/> (its text, its step image and
/// the image caption). It edits the model step in place and holds no Avalonia type: the view loads the bitmap from
/// <see cref="ReadImageBytes"/>.
/// </summary>
public sealed class WalkthroughStepViewModel : ObservableObject
{
    /// <summary>The message the view shows in a toast when a picture was refused.</summary>
    public const string ImageRejectedMessage = "That picture could not be added: it is not a readable image or is over 20 MB.";

    private readonly Action _changed;
    private readonly ContentImageStore _store;
    private int _number;
    private bool _isImageLoading;

    /// <summary>The walkthrough step this card edits.</summary>
    public WalkthroughStep Step { get; }

    /// <summary>Creates a card; <paramref name="changed"/> runs after every edit.</summary>
    /// <param name="step">The step to edit in place.</param>
    /// <param name="changed">Called after every edit.</param>
    /// <param name="imageStore">The step image store; null means the store for <c>TestSuites/images</c>.</param>
    public WalkthroughStepViewModel(WalkthroughStep step, Action changed, ContentImageStore? imageStore = null)
    {
        Step = step ?? throw new ArgumentNullException(nameof(step));
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
        _store = imageStore ?? new ContentImageStore("TestSuites/images");
        if (HasImage) _ = LoadImageBytesAsync();
    }

    private byte[]? _imageBytes;
    private int _bytesVersion;
    private Task _poolRead = Task.CompletedTask;

    /// <summary>
    /// The bytes of the stored step image, read on the thread pool (not on the UI thread) for the view to turn into a bitmap;
    /// null until they are read, when the step has no picture, or when its file is missing.
    /// </summary>
    public byte[]? ImageBytes
    {
        get => _imageBytes;
        private set => SetProperty(ref _imageBytes, value);
    }

    /// <summary>
    /// Every pool read of the picture files that may still be running (finished when none is; never faulted), so tests may wait for the
    /// files to be closed before deleting them: setting two pictures in a row starts two reads, and the first may still hold its file.
    /// </summary>
    internal Task PoolRead => _poolRead;

    /// <summary>Reads the stored step image on the thread pool and then publishes it as <see cref="ImageBytes"/>; a newer call, or <see cref="ReleaseImage"/>, makes an older result be ignored.</summary>
    public Task LoadImageBytesAsync()
    {
        var version = Interlocked.Increment(ref _bytesVersion);
        if (!HasImage)
        {
            ImageBytes = null;
            return Task.CompletedTask;
        }

        var path = Step.Image;
        var read = Task.Run(() => _store.ReadBytes(path));
        Task settled = read.ContinueWith(_ => { }, TaskScheduler.Default);
        _poolRead = _poolRead.IsCompleted ? settled : Task.WhenAll(_poolRead, settled);
        return PublishAsync(read, version);
    }

    private async Task PublishAsync(Task<byte[]?> read, int version)
    {
        var bytes = await read;
        if (version == Volatile.Read(ref _bytesVersion)) ImageBytes = bytes;
    }

    /// <summary>Lets go of the loaded picture bytes and ignores a read that is still running (the editor was replaced or closed).</summary>
    public void ReleaseImage()
    {
        Interlocked.Increment(ref _bytesVersion);
        ImageBytes = null;
    }

    /// <summary>Raised with a plain message when a picture could not be added (the view shows it as a toast); the step is left as it was.</summary>
    public event Action<string>? ImageRejected;

    /// <summary>The step number as shown on the card, starting at 1; the walkthrough editor updates it after every add, remove and move.</summary>
    public int Number
    {
        get => _number;
        set => SetProperty(ref _number, value);
    }

    /// <summary>What to do in this step (multi-line plain text); blank is stored as null.</summary>
    public string Text
    {
        get => Step.Text ?? string.Empty;
        set
        {
            var v = string.IsNullOrWhiteSpace(value) ? null : value;
            if (Step.Text == v) return;
            Step.Text = v;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>The caption shown with the step image; blank is stored as null. The caption box shows only when there is a picture.</summary>
    public string Caption
    {
        get => Step.Caption ?? string.Empty;
        set
        {
            var v = string.IsNullOrWhiteSpace(value) ? null : value;
            if (Step.Caption == v) return;
            Step.Caption = v;
            OnPropertyChanged();
            _changed();
        }
    }

    /// <summary>The stored path of the step image (for example <c>TestSuites/images/&lt;name&gt;.png</c>), or null when the step has none.</summary>
    public string? ImagePath => Step.Image;

    /// <summary>True when the step has a step image.</summary>
    public bool HasImage => !string.IsNullOrWhiteSpace(Step.Image);

    /// <summary>True when the caption box is shown, that is when the step has a step image.</summary>
    public bool IsCaptionVisible => HasImage;

    /// <summary>True when the step names a picture whose file is not in the image folder (the card shows "Image missing").</summary>
    public bool ImageMissing => HasImage && !_store.Exists(Step.Image);

    /// <summary>True while a picture is being decoded and stored (the card shows a placeholder).</summary>
    public bool IsImageLoading
    {
        get => _isImageLoading;
        private set => SetProperty(ref _isImageLoading, value);
    }

    /// <summary>The bytes of the stored step image for the view to turn into a bitmap, or null when there is none or its file is missing.</summary>
    public byte[]? ReadImageBytes() => HasImage ? _store.ReadBytes(Step.Image) : null;

    /// <summary>
    /// Adds or replaces the step image from the bytes of a picture file or clipboard bitmap. The picture is decoded, scaled,
    /// named by its content and written by the image store before the step names it. When the store cannot use the bytes
    /// (not a readable image, or over 20 MB) nothing changes and <see cref="ImageRejected"/> is raised.
    /// </summary>
    public async Task SetImageFromBytesAsync(byte[] sourceBytes, CancellationToken ct = default)
    {
        IsImageLoading = true;
        try
        {
            var stored = await _store.AddAsync(sourceBytes, ct);
            if (stored is null)
            {
                ImageRejected?.Invoke(ImageRejectedMessage);
                return;
            }

            if (string.Equals(Step.Image, stored, StringComparison.Ordinal))
            {
                OnImageStateChanged();   // same picture again: the file may have been missing and is now written
                return;
            }

            Step.Image = stored;
            OnImageStateChanged();
            _changed();
        }
        catch (OperationCanceledException)
        {
            // cancelled: the step is left as it was
        }
        finally
        {
            IsImageLoading = false;
        }
    }

    /// <summary>Removes the step image and its caption.</summary>
    public void RemoveImage()
    {
        if (Step.Image is null && Step.Caption is null) return;
        Step.Image = null;
        Step.Caption = null;
        OnPropertyChanged(nameof(Caption));
        OnImageStateChanged();
        _changed();
    }

    /// <summary>Tells the view to re-read the image state (for example after the image folder was restored).</summary>
    public void RefreshImageState() => OnImageStateChanged();

    private void OnImageStateChanged()
    {
        OnPropertyChanged(nameof(ImagePath));
        OnPropertyChanged(nameof(HasImage));
        OnPropertyChanged(nameof(IsCaptionVisible));
        OnPropertyChanged(nameof(ImageMissing));
        _ = LoadImageBytesAsync();
    }
}
