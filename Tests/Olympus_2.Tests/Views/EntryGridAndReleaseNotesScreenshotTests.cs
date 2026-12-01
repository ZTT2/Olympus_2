using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Data;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Tests.Suites.Practice;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// UI check (AGENTS §5): the testing dialog's input page tables (x-ray ESE, CT dosimetry, mammo AEC, NM intrinsic flood) and the
/// release notes panel for the Imported protocols → Practice defaults change, dark theme. Set OLYMPUS_UI_SHOTS to an output folder
/// to save the .png files (skipped otherwise); OLYMPUS_UI_SHOTS_TAG prefixes the file names.
/// </summary>
public sealed class EntryGridAndReleaseNotesScreenshotTests
{
    private static string? Folder()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) return null;
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static string Tag => Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS_TAG") is { Length: > 0 } t ? t + " " : "";

    private static void Save(Control content, double width, double height, string file)
    {
        var window = new Window { Width = width, Height = height, Content = content, RequestedThemeVariant = ThemeVariant.Dark };
        window.Show();
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(Folder()!, Tag + file), new PngBitmapEncoderOptions());
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("xray", "xray-room.olympus-suite.json", "ese")]
    [InlineData("ct", "ct.olympus-suite.json", "dosimetry")]
    [InlineData("mammo", "mammo-room.olympus-suite.json", "aec")]
    [InlineData("nm", "nm-gamma-camera.olympus-suite.json", "intrinsicFlood")]
    public void Screenshot_of_an_input_page(string folder, string file, string pageId)
    {
        if (Folder() is null) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var definition = PracticeHarness.ReadSuite(folder, file);
        var page = definition.Pages.Single(p => p.Id == pageId);
        var vm = new InputPageViewModel(page, PageDemoData.Fill(page));
        var slots = new Dictionary<string, PageSlots>(StringComparer.Ordinal) { [page.Id] = PageSlots.From(page, vm.Entries()) };
        PageEvaluator.Evaluate(slots, definition.Tests, definition.Constants, everyItem: true);   // as the testing dialog does
        vm.Show(slots[page.Id]);
        Save(new ScrollViewer { Content = new InputPageEntryView { DataContext = vm } }, 1100, 1500, $"page {folder} {pageId}.png");
    }

    [AvaloniaFact]
    public void Screenshot_of_the_release_notes_panel()
    {
        if (Folder() is null) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var older = LegacyProtocolMapper.Map(TestProtocolService.Default(Modalities.NMGammaCamera)!).Definition!;
        var newer = PracticeHarness.ReadSuite("nm", "nm-gamma-camera.olympus-suite.json");
        var diff = SuiteDiff.Compare(older, newer);
        var rows = new[]
        {
            new ReleaseNoteRow(Modalities.NMGammaCamera, "v1 → v2", SuiteDiffBullets.Build(diff, older, newer), new[] { "Version 2: From the practice's Gamma Camera templates." })
        };
        var vm = new ReleaseNotesViewModel(new DialogManager(), 1, 1, "Practice defaults", rows);
        Save(new ReleaseNotesView { DataContext = vm }, 900, 900, "release notes.png");
    }
}
