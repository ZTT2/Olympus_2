using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.ViewModels;
using SkiaSharp;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Signature draw pad and initials (SET.04): strokes become a picture like an uploaded one (dark ink, transparent paper), the full
/// signature and the initials are kept apart, and the stamp preview shows the name under the signature.
/// </summary>
public sealed class SignatureDrawTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "olympus-sign-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Strokes_render_to_a_cropped_png_and_an_empty_pad_to_nothing()
    {
        var ink = new SignatureInk();
        Assert.Null(ink.ToPng());
        ink.Begin(10, 10);
        Assert.False(ink.HasInk);
        ink.Extend(60, 30);
        ink.Begin(20, 40);
        ink.Extend(40, 40);
        Assert.True(ink.HasInk);

        var png = ink.ToPng(scale: 2, penWidth: 3)!;
        using var bitmap = SKBitmap.Decode(png);
        // cropped to the ink (50 x 30 pad units) plus a margin of two pen widths each side, at twice the size
        Assert.Equal((50 + 12) * 2, bitmap.Width);
        Assert.Equal((30 + 12) * 2, bitmap.Height);

        var normalised = UserSignatures.Normalise(png);
        using var clean = SKBitmap.Decode(normalised);
        Assert.Equal(0, clean.GetPixel(0, 0).Alpha);   // the paper became transparent

        ink.Clear();
        Assert.Empty(ink.Strokes);
    }

    [Fact]
    public void The_full_signature_and_the_initials_are_kept_apart()
    {
        var store = new UserSignatures(_folder);
        var ink = new SignatureInk();
        ink.Begin(0, 0);
        ink.Extend(30, 10);
        store.Save(5, ink.ToPng()!, SignatureKind.Initials);

        Assert.Null(store.Get(5));
        Assert.NotNull(store.Get(5, SignatureKind.Initials));
        Assert.EndsWith("initials.png", store.PathOf(5, SignatureKind.Initials));

        store.Save(5, ink.ToPng()!, SignatureKind.Full);
        store.Remove(5, SignatureKind.Initials);
        Assert.Null(store.Get(5, SignatureKind.Initials));
        Assert.NotNull(store.Get(5, SignatureKind.Full));
    }

    [AvaloniaFact]
    public void Use_drawing_saves_the_chosen_kind_and_the_stamp_preview_shows_the_name()
    {
        var store = new UserSignatures(_folder);
        GlobalConfig.currentUser = null;   // no signed-in account: the editor may change the signature (as in the admin editor's tests)
        var vm = new SignatureEditorViewModel(9, store, stampName: "Dana Reyes, MSc, DABR");
        Assert.False(vm.HasSignature);
        Assert.False(vm.ShowsStamp);

        vm.DrawCommand.Execute(null);
        Assert.True(vm.IsDrawing);
        vm.SaveDrawingCommand.Execute(null);
        Assert.Equal("Draw on the pad first.", vm.Message);

        vm.Ink.Begin(5, 5);
        vm.Ink.Extend(80, 25);
        vm.SaveDrawingCommand.Execute(null);
        Assert.False(vm.IsDrawing);
        Assert.True(vm.HasSignature);
        Assert.True(vm.ShowsStamp);
        Assert.Equal("Dana Reyes, MSc, DABR", vm.StampName);

        vm.IsInitials = true;
        Assert.False(vm.HasSignature);
        Assert.False(vm.ShowsStamp);
        Assert.Equal("Upload Initials…", vm.UploadText);
        vm.DrawCommand.Execute(null);
        vm.Ink.Begin(0, 0);
        vm.Ink.Extend(20, 20);
        vm.SaveDrawingCommand.Execute(null);
        Assert.True(vm.HasSignature);
        Assert.NotNull(store.Get(9, SignatureKind.Initials));
        Assert.NotNull(store.Get(9));
    }
}
