using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services.Dicom;
using Olympus_2.Services.Imaging;
using Olympus_2.Tests.Imaging;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using Olympus_2.Views;
using ShadUI;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>The imaging dialogs (batch "ImagingDialogs") and the Sign Test dialog's no-Enter rule.</summary>
public partial class DialogAnatomyTests
{
    /// <summary>
    ///     The converted imaging dialogs. SignTestView is deliberately not here: it has no default button
    ///     (see <see cref="Sign_Test_is_never_signed_by_a_plain_Enter" />).
    /// </summary>
    private static readonly Dictionary<Type, Func<TestDatabase, object>> BatchImagingDialogs = new()
    {
        [typeof(BlackoutEditorView)] = _ => new BlackoutEditorViewModel(new DialogManager(), OneSliceSeries()),
        [typeof(SaveSeriesView)] = db => new SaveSeriesViewModel(new DialogManager(), Array.Empty<ImportedSeries>(),
            new SaveSeriesContext(db.AddSiteAndUnit().Unit.id!.Value, null, null)),
        [typeof(SuiteViewerView)] = _ => OneTestSuiteViewer(),
        [typeof(ShieldingVerificationStartView)] = _ => new ShieldingVerificationStartViewModel(new DialogManager(), "Site", "Unit", "Design", 2),
    };

    /// <summary>A small synthetic CT series on disk (the temporary folder is left to the OS temp cleaner).</summary>
    private static ImportedSeries OneSliceSeries()
    {
        var folder = new TempFolder();
        SyntheticDicom.WriteCtSeries(folder.Path, 1, size: 16);
        var scan = DicomSeriesLoader.ScanAsync(new[] { folder.Path }, null, CancellationToken.None).GetAwaiter().GetResult();
        return scan.Series.Single();
    }

    private static SuiteViewerViewModel OneTestSuiteViewer()
    {
        var definition = new SuiteDefinition
        {
            Tests = { new SuiteTest { Id = "hvl", Name = "Half-value layer", Section = "Beam quality", Criteria = "2.5 mm Al or more" } }
        };
        var assignment = new SuiteAssignment(
            new SuiteVersion { Id = 1, VersionNumber = 1, State = SuiteStates.Published, Definition = definition.ToJson() },
            null, AssignmentSources.Default, null, null, null, new TestSuite { Name = "X-ray annual survey" },
            SuiteResolver.Resolve(definition, null, null));
        return new SuiteViewerViewModel(new DialogManager(), assignment, "Assignment line");
    }

    /// <summary>Signing locks a regulated record: a plain Enter (even in a text box) never signs; Ctrl+S does.</summary>
    [AvaloniaFact]
    public void Sign_Test_is_never_signed_by_a_plain_Enter()
    {
        var signed = 0;
        var vm = new SignTestViewModel(new DialogManager(), "Sign Verification", "Rad Room · Pass", "T. Physicist",
            (_, _) => signed++) { SignedBy = "T. Physicist", Credentials = "DABR" };
        var view = new SignTestView { DataContext = vm };
        var window = new Window { Width = 1800, Height = 1200, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            // No default button anywhere in the dialog, and no plain-Enter key binding.
            Assert.DoesNotContain(view.GetVisualDescendants().OfType<Button>(), b => b.IsDefault);
            Assert.DoesNotContain(view.KeyBindings, b => b.Gesture is { Key: Key.Enter or Key.Return, KeyModifiers: KeyModifiers.None });

            var box = view.GetVisualDescendants().OfType<TextBox>().First();
            box.Focus();
            Dispatcher.UIThread.RunJobs();
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, signed);

            box.Focus();
            Dispatcher.UIThread.RunJobs();
            window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.Control);
            window.KeyReleaseQwerty(PhysicalKey.S, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, signed);
        }
        finally
        {
            window.Close();
        }
    }
}
