using Avalonia.Platform.Storage;
using Olympus_2.Services;
using Olympus_2.Tests.Imaging;

namespace Olympus_2.Tests.Services;

/// <summary>The one list of attachable file types: both pickers build from it and Open only launches those types.</summary>
public class AttachableFileTypesTests
{
    [Fact]
    public void The_list_is_exactly_the_agreed_types()
    {
        Assert.Equal(new[] { "pdf", "doc", "docx", "xls", "xlsx", "ppt", "pptx", "rtf", "txt", "md", "csv", "dcm" }, AttachableFileTypes.Documents);
        Assert.Equal(new[] { "png", "jpg", "jpeg", "gif", "bmp", "webp", "tif", "tiff", "heic" }, AttachableFileTypes.Images);
    }

    [Fact]
    public void The_picker_filter_is_built_from_the_list_and_keeps_All_files()
    {
        var filter = AttachableFileTypes.PickerFilter();

        Assert.Equal(AttachableFileTypes.Documents.Select(e => "*." + e), filter[0].Patterns);
        Assert.Equal(AttachableFileTypes.Images.Select(e => "*." + e), filter[1].Patterns);
        Assert.Same(FilePickerFileTypes.All, filter[^1]);
    }

    [Theory]
    [InlineData("a.exe")]
    [InlineData("a.bat")]
    [InlineData("a.lnk")]
    [InlineData("a.html")]
    [InlineData("a.svg")]
    [InlineData("a.docm")]
    [InlineData("a.PDF.exe")]
    [InlineData("noextension")]
    public async Task Other_types_are_not_allowed_and_nothing_is_launched(string name)
    {
        var launched = false;
        var path = Path.Combine(Path.GetTempPath(), name);

        var result = await LauncherService.OpenFileAsync(null, path, (_, _) => { launched = true; return Task.FromResult(true); });

        Assert.Equal(OpenFileResult.NotAllowed, result);
        Assert.False(launched);
    }

    [Theory]
    [InlineData("report.pdf")]
    [InlineData("REPORT.PDF")]
    [InlineData("photo.heic")]
    [InlineData("image.dcm")]
    public async Task An_attachable_type_is_launched(string name)
    {
        using var t = new TempFolder();
        var path = t.File(name);
        File.WriteAllText(path, "x");
        string? launchedPath = null;

        var result = await LauncherService.OpenFileAsync(null, path, (_, p) => { launchedPath = p; return Task.FromResult(true); });

        Assert.Equal(OpenFileResult.Opened, result);
        Assert.Equal(path, launchedPath);
    }

    [Fact]
    public async Task A_missing_or_failed_launch_is_Failed()
    {
        using var t = new TempFolder();
        var present = t.File("a.pdf");
        File.WriteAllText(present, "x");

        Assert.Equal(OpenFileResult.Failed, await LauncherService.OpenFileAsync(null, t.File("missing.pdf"), (_, _) => Task.FromResult(true)));
        Assert.Equal(OpenFileResult.Failed, await LauncherService.OpenFileAsync(null, present, (_, _) => Task.FromResult(false)));
    }
}
