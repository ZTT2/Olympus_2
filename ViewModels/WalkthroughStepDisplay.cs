using System;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
/// One step of a walkthrough as the testing dialog (and the designer preview and View Suite) shows it: its number, text, step image and caption.
/// The step image arrives later than the step: <see cref="Image"/> is null until the entry has loaded it, and a picture whose file is gone
/// shows <see cref="IsImageMissing"/> instead.
/// </summary>
public sealed partial class WalkthroughStepDisplay : ObservableObject
{
    private Func<ContentImageStore>? _store;
    private Action<string, string>? _openViewer;

    /// <summary>Creates the display of one step.</summary>
    /// <param name="number">The step's place in the walkthrough, counting from 1.</param>
    /// <param name="text">What to do; null or blank for a step that has only a picture.</param>
    /// <param name="imagePath">The stored path of the step image, or null when the step has none.</param>
    /// <param name="caption">The caption shown under the step image, or null.</param>
    public WalkthroughStepDisplay(int number, string? text, string? imagePath, string? caption)
    {
        Number = number;
        Text = text;
        ImagePath = imagePath;
        Caption = caption;
    }

    /// <summary>The step's place in the walkthrough, counting from 1.</summary>
    public int Number { get; }

    /// <summary>What to do; null or blank for a step that has only a picture.</summary>
    public string? Text { get; }

    /// <summary>The stored path of the step image, or null when the step has none.</summary>
    public string? ImagePath { get; }

    /// <summary>The caption shown under the step image, or null.</summary>
    public string? Caption { get; }

    /// <summary>True when the step has text to show.</summary>
    public bool HasText => !string.IsNullOrWhiteSpace(Text);

    /// <summary>True when the step names a step image (the file may still be missing).</summary>
    public bool HasImage => !string.IsNullOrWhiteSpace(ImagePath);

    /// <summary>True when there is a caption to show: a caption belongs to a step image, so a step without one shows none.</summary>
    public bool HasCaption => HasImage && !string.IsNullOrWhiteSpace(Caption);

    /// <summary>The loaded step image; null until it has been loaded, or when it is missing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImageLoading), nameof(HasBitmap))]
    private Bitmap? _image;

    /// <summary>True when the step names a step image whose file is absent or can't be read ("Image missing").</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsImageLoading))]
    private bool _isImageMissing;

    /// <summary>True when the step image is still being loaded: it has a picture that is neither loaded nor missing yet.</summary>
    public bool IsImageLoading => HasImage && Image is null && !IsImageMissing;

    /// <summary>True when the step image has been loaded and can be drawn.</summary>
    public bool HasBitmap => Image is not null;

    /// <summary>Where the entry that owns this step looks up the image file, and what it uses to open the picture full size.</summary>
    internal void Attach(Func<ContentImageStore> store, Action<string, string>? openViewer)
    {
        _store = store;
        _openViewer = openViewer;
    }

    /// <summary>Sets the opener of the picture (the testing dialog shows it in the document viewer).</summary>
    internal void SetOpener(Action<string, string>? openViewer) => _openViewer = openViewer;

    /// <summary>Shows a loaded picture, or "Image missing" when there is none.</summary>
    internal void ShowImage(Bitmap? picture)
    {
        var old = Image;
        Image = picture;
        IsImageMissing = picture is null;
        if (!ReferenceEquals(old, picture)) old?.Dispose();
    }

    /// <summary>Lets go of the loaded picture (the testing dialog has closed).</summary>
    internal void ReleaseImage()
    {
        var old = Image;
        Image = null;
        old?.Dispose();
    }

    /// <summary>Opens the step image full size in the document viewer; does nothing when the step has no picture or its file is missing.</summary>
    [RelayCommand]
    private void OpenImage()
    {
        if (_openViewer is null || _store is null || !HasImage) return;
        if (_store().Resolve(ImagePath) is not { } file) return;
        _openViewer(HasCaption ? Caption! : $"Step {Number}", file);
    }
}
