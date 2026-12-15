using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
/// UI check (AGENTS §5) of the writing aids in both themes: the spell-check underline, the ;shortcut popup, a term, Settings › Exports,
/// the Add Site duplicate notice and the mark-up window. Set OLYMPUS_UI_SHOTS to an output folder to save the .png files (skipped otherwise).
/// Popups open in their own surface, which the headless frame does not include; the pictures show the box with them open.
/// </summary>
public class WritingAidsScreenshotTests
{
    private sealed class Engine : ISpellEngine
    {
        public bool IsCorrect(string word) => word is not ("chek" or "wass");
        public IReadOnlyList<string> Suggest(string word) => word == "chek" ? ["check", "chuck"] : ["was"];
    }

    private static string? Folder()
    {
        var folder = Environment.GetEnvironmentVariable("OLYMPUS_UI_SHOTS");
        if (string.IsNullOrWhiteSpace(folder)) return null;
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static async Task Save(Control content, ThemeVariant theme, string file, double width = 1100, double height = 700, Action<Window>? before = null)
    {
        var window = new Window { Width = width, Height = height, Content = content, RequestedThemeVariant = theme };
        window.Show();
        for (var i = 0; i < 4; i++) Dispatcher.UIThread.RunJobs();
        before?.Invoke(window);
        for (var i = 0; i < 15; i++) await Task.Delay(100);
        using var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        frame!.Save(Path.Combine(Folder()!, file), new PngBitmapEncoderOptions());
        var number = 0;
        foreach (var popup in window.GetLogicalDescendants().OfType<Avalonia.Controls.Primitives.Popup>().Where(p => p.IsOpen).ToList())
        {
            if (popup.Child is null || TopLevel.GetTopLevel(popup.Child) is not { } surface || ReferenceEquals(surface, window)) continue;
            using var shot = surface.CaptureRenderedFrame();
            shot?.Save(Path.Combine(Folder()!, $"{Path.GetFileNameWithoutExtension(file)}-popup{++number}.png"), new PngBitmapEncoderOptions());
        }
        window.Close();
    }

    /// <summary>The headless dispatcher does not fire the debounce timer on its own: run the check the timer would run.</summary>
    private static void RunSpellCheckNow(TextBox box)
    {
        var type = typeof(SpellCheckBehavior);
        var states = type.GetField("States", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetValue(null)!;
        var args = new object?[] { box, null };
        states.GetType().GetMethod("TryGetValue")!.Invoke(states, args);
        type.GetMethod("Check", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.Invoke(null, [box, args[1]]);
    }

    private static byte[] Png()
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize(480, 320));
        using (var ctx = bitmap.CreateDrawingContext())
        {
            ctx.DrawRectangle(Brushes.SlateGray, null, new Rect(0, 0, 480, 320));
            ctx.DrawEllipse(Brushes.LightGray, null, new Point(240, 160), 90, 90);
        }
        using var stream = new MemoryStream();
        bitmap.Save(stream, new PngBitmapEncoderOptions());
        return stream.ToArray();
    }

    [AvaloniaTheory]
    [InlineData("light")]
    [InlineData("dark")]
    public async Task Screenshots_of_the_writing_aids(string themeName)
    {
        if (Folder() is null) Assert.Skip("Set OLYMPUS_UI_SHOTS to an output folder to take the screenshots.");
        var theme = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        var saved = UiScaleService.Settings.Writing;
        UiScaleService.Settings.Writing = new WritingOptions();
        SpellCheck.ResetForTests();
        SpellCheck.NameSource = () => [];
        SpellCheck.Engine = new Engine();
        TextShortcuts.Personal = () => new Dictionary<string, string>();
        TextShortcuts.Practice = () => new Dictionary<string, string>();
        try
        {
            // Spell check: the underline, then the menu on the marked word.
            var box = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(40), Height = 120, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            SpellCheckBehavior.SetIsEnabled(box, true);
            await Save(new StackPanel { Children = { box } }, theme, $"spellcheck-underline-{themeName}.png", 600, 260, w => { box.Focus(); w.KeyTextInput("The chek wass passed before service."); RunSpellCheckNow(box); });

            // The ;nsf popup.
            var notes = new TextBox { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(40), Height = 120, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
            TextShortcutsBehavior.SetIsEnabled(notes, true);
            await Save(new StackPanel { Children = { notes } }, theme, $"shortcut-popup-{themeName}.png", 700, 320, w =>
            {
                notes.Focus();
                w.KeyTextInput(";ns");
            });

            // A term in a guide.
            var term = new TextBlock { Text = "Check the kerma and the half-value layer before the exposure.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(40) };
            TermHints.SetIsEnabled(term, true);
            await Save(new StackPanel { Children = { term } }, theme, $"term-hint-{themeName}.png", 700, 200, w => { term.Focus(); w.KeyPress(Avalonia.Input.Key.F1, Avalonia.Input.RawInputModifiers.None, Avalonia.Input.PhysicalKey.F1, null); });

            // Settings > Exports.
            using (var settings = new SettingsViewModel())
            {
                settings.ShowSection(SettingsViewModel.ExportsSection);
                await Save(new SettingsView { DataContext = settings }, theme, $"settings-exports-{themeName}.png", 1300, 850);
            }

            // The mark-up window.
            var markup = new KeyImageMarkupViewModel(new DialogManager(), Png(), MarkupMarks.Empty, "Plate.png") { Title = "Mark up photo" };
            await Save(new KeyImageMarkupView { DataContext = markup }, theme, $"markup-window-{themeName}.png", 1300, 850);

            // The Add Site duplicate notice.
            using var db = TestDatabase.Create();
            db.AddSiteAndUnit("Harbor Clinic", "SN-DUP");
            var existing = EquipmentManager.GetSites()[0];
            var add = new SiteEditorViewModel(new DialogManager(), null)
            {
                FacilityName = "Harbor Health", Name = "Harbour Clinic", Al1 = existing.AddressLine1, City = "Anchorage", State = "Alaska", Zip = existing.ZIP, Shortcode = "HC"
            };
            add.SaveCommand.Execute(null);
            await Save(new SiteEditorView { DataContext = add }, theme, $"add-site-duplicate-{themeName}.png", 1100, 1000);
        }
        finally
        {
            UiScaleService.Settings.Writing = saved ?? new WritingOptions();
            SpellCheck.ResetForTests();
            TextShortcuts.ResetSources();
        }
    }
}
