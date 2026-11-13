using System.Threading;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models;
using Olympus_2.Models.Imaging;
using Olympus_2.Models.Qc;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.Tests.ViewModels;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     The shared dialog anatomy (Controls/DialogFooter.cs): every converted dialog has a token width, one
///     <see cref="DialogHeader" />, one <see cref="DialogFooter" /> with Cancel before the one default Primary button,
///     and Ctrl+S and Esc bound through <see cref="DialogKeys" />.
/// </summary>
public partial class DialogAnatomyTests
{
    /// <summary>
    ///     The converted dialogs: view type and how to build its view model. Converting a dialog adds one line to a table.
    ///     The tables are static fields of this partial class whose names start with "Batch" (one file per batch of
    ///     dialogs, e.g. DialogAnatomyTests.SiteDialogs.cs), so batches converted in parallel never edit the same file.
    /// </summary>
    private static Dictionary<Type, Func<TestDatabase, object>> Dialogs => _dialogs ??= Collect();

    private static Dictionary<Type, Func<TestDatabase, object>>? _dialogs;

    private static Dictionary<Type, Func<TestDatabase, object>> Collect()
    {
        var all = new Dictionary<Type, Func<TestDatabase, object>>();
        var tables = typeof(DialogAnatomyTests)
            .GetFields(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            .Where(f => f.Name.StartsWith("Batch", StringComparison.Ordinal))
            .OrderBy(f => f.Name, StringComparer.Ordinal);
        foreach (var table in tables)
        foreach (var (view, factory) in (Dictionary<Type, Func<TestDatabase, object>>)table.GetValue(null)!)
            all.Add(view, factory);
        return all;
    }

    /// <summary>The six dialogs that set the pattern (step 3.1).</summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchPattern = new()
    {
        [typeof(SetPasswordView)] = _ => new SetPasswordViewModel(new DialogManager(), new User { Username = "x" }),
        [typeof(QcCheckEditorView)] = db => new QcCheckEditorViewModel(new DialogManager(), new QcCheck { UnitId = db.AddSiteAndUnit().Unit.id!.Value }),
        [typeof(ImageSeriesDetailsView)] = db => new ImageSeriesDetailsViewModel(new DialogManager(), new ImageSeries { UnitId = db.AddSiteAndUnit().Unit.id!.Value, ScanSetting = "Head" }),
        [typeof(ServiceCallEditorView)] = db => new ServiceCallEditorViewModel(new DialogManager(), db.AddSiteAndUnit().Unit, null),
        [typeof(ImageSeriesLinkView)] = _ => new ImageSeriesLinkViewModel(new DialogManager(), [], [("t1", "Test one")]),
        [typeof(UnitReportEditorView)] = db => new UnitReportEditorViewModel(new DialogManager(), db.AddSiteAndUnit().Unit),
    };

    private static readonly string[] WidthTokens =
        ["DialogWidthSm", "DialogWidthMd", "DialogWidthLg", "DialogWidthXl", "DialogWidthEditor", "DialogWidthEditorWide"];

    public static TheoryData<string> DialogNames()
    {
        var names = new TheoryData<string>();
        foreach (var view in Dialogs.Keys) names.Add(view.Name);
        return names;
    }

    private static double Resource(Control control, string key)
    {
        Assert.True(control.TryFindResource(key, control.ActualThemeVariant, out var value), $"{key} not found");
        return (double)value!;
    }

    [AvaloniaTheory]
    [MemberData(nameof(DialogNames))]
    public void The_dialog_follows_the_shared_anatomy(string name)
    {
        using var db = TestDatabase.Create();
        var (viewType, viewModel) = Dialogs.Single(d => d.Key.Name == name);
        var view = (UserControl)Activator.CreateInstance(viewType)!;
        view.DataContext = viewModel(db);
        // A plain window, not MainWindow (popups and flyouts cannot open inside it headlessly).
        var window = new Window { Width = 1800, Height = 1200, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            // Width: one of the DialogWidth* tokens.
            var card = view.GetVisualDescendants().OfType<Card>().First();
            Assert.Contains(card.Width, WidthTokens.Select(k => Resource(view, k)));

            // One header and one footer; the header's Close runs the footer's Cancel.
            var header = Assert.Single(view.GetVisualDescendants().OfType<DialogHeader>());
            var footer = Assert.Single(view.GetVisualDescendants().OfType<DialogFooter>());
            Assert.NotNull(footer.CancelCommand);
            Assert.Same(footer.CancelCommand, header.CloseCommand);
            Assert.False(string.IsNullOrWhiteSpace(header.Title));

            // Footer: Cancel (Outline) left of the one Primary button, which is the only default button.
            var buttons = footer.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).ToList();
            var cancel = Assert.Single(buttons, b => b.Classes.Contains("Outline"));
            if (footer.PrimaryCommand is null)
            {
                // A viewer: Close only. No Primary button, nothing for Ctrl+S, Esc closes.
                Assert.DoesNotContain(buttons, b => b.Classes.Contains("Primary"));
                Assert.Null(DialogKeys.GetSaveCommand(view));
                Assert.Same(footer.CancelCommand, DialogKeys.GetCancelCommand(view));
                Assert.Contains(view.KeyBindings, b => new KeyGesture(Key.Escape).Equals(b.Gesture));
                return;
            }

            var primary = Assert.Single(buttons, b => b.Classes.Contains("Primary"));
            // Enter is the Primary button through DialogKeys (the innermost dialog wins), never through IsDefault.
            Assert.Same(primary, DialogKeys.PrimaryButton(view));
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.IsDefault);
            Assert.True(buttons.IndexOf(cancel) < buttons.IndexOf(primary));
            Assert.True(cancel.Bounds.X < primary.Bounds.X);
            Assert.Same(footer.PrimaryCommand, primary.Command);

            // Keys: Ctrl+S runs the primary command, Esc the cancel command.
            Assert.Same(footer.PrimaryCommand, DialogKeys.GetSaveCommand(view));
            Assert.Same(footer.CancelCommand, DialogKeys.GetCancelCommand(view));
            Assert.Contains(view.KeyBindings, b => new KeyGesture(Key.S, KeyModifiers.Control).Equals(b.Gesture));
            Assert.Contains(view.KeyBindings, b => new KeyGesture(Key.Escape).Equals(b.Gesture));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void A_dialog_with_a_header_replaces_the_hosts_own_close_button()
    {
        var manager = new DialogManager();
        manager.Register<SetPasswordView, SetPasswordViewModel>();
        var (window, host) = DialogProbe.Show(manager);
        try
        {
            var vm = new SetPasswordViewModel(manager, new User { Username = "x" });
            manager.CreateDialog(vm).Dismissible().Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Contains(DialogHeader.HostClass, host.Classes);
            var hostClose = host.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Name == "PART_CloseButton" && ReferenceEquals(b.TemplatedParent, host));
            Assert.False(hostClose.IsVisible);
            Assert.False(hostClose.IsEnabled);

            var header = host.GetVisualDescendants().OfType<DialogHeader>().Single();
            var close = header.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_CloseButton");
            Assert.Equal("Close", ToolTip.GetTip(close));
            Assert.Same(vm.CancelCommand, close.Command);

            close.Command!.Execute(null);
            // ShadUI takes the dialog out of the host after its closing animation (an awaited delay), not at once.
            for (var i = 0; i < 60 && DialogProbe.IsOpen(host); i++)
            {
                Thread.Sleep(50);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.False(DialogProbe.IsOpen(host));
            Assert.DoesNotContain(DialogHeader.HostClass, host.Classes);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void The_confirm_dialog_title_and_message_use_the_type_scale()
    {
        var manager = new DialogManager();
        var (window, host) = DialogProbe.Show(manager);
        try
        {
            manager.CreateDialog("Delete the check?", "The check will be removed.")
                .WithPrimaryButton("Delete", () => { })
                .WithCancelButton("Cancel")
                .Show();
            Dispatcher.UIThread.RunJobs();

            var texts = host.GetVisualDescendants().OfType<TextBlock>().ToList();
            var title = texts.Single(t => t.Text == "Delete the check?");
            var message = texts.Single(t => t.Text == "The check will be removed.");
            Assert.Equal(Resource(host, "FontSizeSubtitle"), title.FontSize);
            Assert.Equal(Resource(host, "FontSizeBody"), message.FontSize);
            Assert.Equal(Resource(host, "LineHeightBody"), message.LineHeight);
        }
        finally
        {
            window.Close();
        }
    }
}
