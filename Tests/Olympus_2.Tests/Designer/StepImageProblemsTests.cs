using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;

namespace Olympus_2.Tests.Designer;

/// <summary>S410 (a step names a picture that is missing) where the designer checks a draft while editing: the test editor's Problems strip and the trial run's note.</summary>
public sealed class StepImageProblemsTests : IDisposable
{
    private readonly TestDatabase _db;
    private readonly string _name = "problems" + Guid.NewGuid().ToString("N") + ".png";

    public StepImageProblemsTests()
    {
        _db = TestDatabase.Create(includeSuites: true);
        TestEnvironment.UseInvariantNumbers();
    }

    public void Dispose()
    {
        if (File.Exists(FilePath())) File.Delete(FilePath());
        _db.Dispose();
    }

    private string FilePath() => Path.Combine(GlobalConfig.assetsRoot, "TestSuites", "images", _name);

    private SuiteDefinition DraftWithPicture()
    {
        var test = new SuiteTest
        {
            Id = "t", Name = "T", Section = "Alpha", Formula = "{x}",
            Inputs = { new SuiteInput { Id = "x", Label = "X" } }, Limits = new SuiteLimits { Min = "1", Max = "5" }
        };
        test.Walkthrough.Steps.Add(new WalkthroughStep { Text = "Look", Image = "TestSuites/images/" + _name });
        return new SuiteDefinition { Tests = { test } };
    }

    private void CreatePicture()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath())!);
        File.WriteAllBytes(FilePath(), new byte[] { 1, 2, 3 });
    }

    [AvaloniaFact]
    public void The_test_editors_Problems_strip_reports_a_missing_step_picture_until_the_file_exists()
    {
        var definition = DraftWithPicture();
        var form = new TestEditorViewModel(definition.Tests[0], () => { }, null, new TestEditorContext { Definition = definition, Modality = "CT" });

        form.RefreshProblems();
        Assert.Contains(form.Problems, p => p.Code == "S410" && p.Message.Contains(_name));

        CreatePicture();
        form.RefreshProblems();
        Assert.DoesNotContain(form.Problems, p => p.Code == "S410");
    }

    [AvaloniaFact]
    public void The_trial_run_note_counts_a_missing_step_picture_as_an_error()
    {
        var picker = new TryDraftViewModel(new DialogManager(), DraftWithPicture(), "CT");
        Assert.True(picker.HasProblemsNote);
        Assert.Contains("1 error", picker.ProblemsNote);

        CreatePicture();
        var fixedPicker = new TryDraftViewModel(new DialogManager(), DraftWithPicture(), "CT");
        Assert.False(fixedPicker.HasProblemsNote);
    }
}
