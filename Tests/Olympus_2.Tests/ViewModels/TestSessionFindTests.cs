using Avalonia.Headless.XUnit;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.ViewModels;
using ShadUI;
using static Olympus_2.Tests.TestSupport.TestUsers;

namespace Olympus_2.Tests.ViewModels;

/// <summary>Q6: Find a reading in the testing dialog (Ctrl+F): matches by section, test and field name; Enter jumps.</summary>
public class TestSessionFindTests
{
    private static SuiteAssignment Assignment()
    {
        var definition = new SuiteDefinition
        {
            Tests =
            {
                new SuiteTest
                {
                    Id = "hvl", Name = "Half-value layer", Section = "X-ray tube", Formula = "{x}", ResultUnit = "mm Al", Decimals = 1,
                    Inputs = { new SuiteInput { Id = "x", Label = "HVL" } }
                },
                new SuiteTest
                {
                    Id = "focal", Name = "Focal spot", Section = "Image quality", Formula = "({p} + {q}) / 2", Decimals = 1,
                    Inputs = { new SuiteInput { Id = "p", Label = "Width" }, new SuiteInput { Id = "q", Label = "Length" } }
                },
                new SuiteTest
                {
                    Id = "k", Name = "Chamber", Section = "X-ray tube", Formula = "{ktp}", Decimals = 3,
                    Inputs = { new SuiteInput { Id = "ktp", Label = "k_TP" } }
                }
            }
        };
        return new SuiteAssignment(
            new SuiteVersion { Id = 30, VersionNumber = 3, State = SuiteStates.Published, Definition = definition.ToJson() },
            new Release { Id = 7, Name = "Spring", ReportTemplate = "standard" },
            AssignmentSources.Default, null, null, null, new TestSuite { Name = "CT annual survey" },
            SuiteResolver.Resolve(definition, null, null));
    }

    private static TestSessionEditorViewModel Open(Sites site, Units unit) =>
        new(new DialogManager(), site, unit, Assignment().Resolved!,
            TestSessionFactory.NewFromSuite(unit.id!.Value, "CT", "Annual survey", new DateTime(2026, 3, 1), "Physicist", Assignment()), false);

    [AvaloniaFact]
    public void Typing_lists_matches_as_section_and_field_with_a_count()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(site, unit);
            editor.OpenFindCommand.Execute(null);
            Assert.True(editor.IsFindOpen);

            editor.FindText = "hvl";
            Assert.Single(editor.FindResults);
            Assert.Equal("X-ray tube › Half-value layer", editor.FindResults[0].Path);
            Assert.Equal("1 match", editor.FindCountText);

            editor.FindText = "focal";
            Assert.Equal(2, editor.FindResults.Count);
            Assert.Equal("Image quality › Focal spot › Width", editor.FindResults[0].Path);
            Assert.Equal("2 matches", editor.FindCountText);

            editor.FindText = "x-ray TUBE";                     // every word, any case, in the section too
            Assert.Equal(2, editor.FindResults.Count);

            editor.FindText = "nothing like it";
            Assert.Empty(editor.FindResults);
            Assert.Equal("No match", editor.FindCountText);

            editor.FindText = "";
            Assert.Equal("", editor.FindCountText);
        }
    }

    [AvaloniaFact]
    public void Enter_jumps_to_the_selected_reading_and_up_down_choose()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(site, unit);
            ReadingViewModel? focused = null;
            editor.ReadingFocusRequested += r => focused = r;
            editor.OpenFindCommand.Execute(null);

            editor.FindText = "focal";
            editor.MoveFindSelection(1);
            editor.JumpToFoundCommand.Execute(null);

            Assert.Equal("q", focused!.Input.Input.Id);
            Assert.Equal(TestSessionEditorViewModel.TestsTab, editor.SelectedTabIndex);
            Assert.True(editor.IsFindOpen);                      // stays open: Enter again goes on

            editor.CloseFindCommand.Execute(null);
            Assert.False(editor.IsFindOpen);
            Assert.Equal("", editor.FindText);
        }
    }

    [AvaloniaFact]
    public void The_dialog_starts_a_wait_timer_in_the_app_wide_service()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(site, unit);
            var before = Olympus_2.Services.WaitTimers.Current.Timers.Count;
            editor.WaitTimerName = "Film development";
            editor.WaitTimerLength = "oops";
            editor.StartWaitTimerCommand.Execute(null);
            Assert.NotEqual("", editor.WaitTimerProblem);
            Assert.Equal(before, Olympus_2.Services.WaitTimers.Current.Timers.Count);

            editor.StartPresetWaitTimerCommand.Execute("2 min");
            var started = Olympus_2.Services.WaitTimers.Current.Timers.Last();
            Assert.Equal("Film development", started.Name);
            Assert.Equal(TimeSpan.FromMinutes(2), started.Total);
            Assert.Equal("", editor.WaitTimerProblem);
            Olympus_2.Services.WaitTimers.Current.Remove(started);   // leave the shared service as found
        }
    }

    [AvaloniaFact]
    public async Task Read_back_says_the_entered_values_and_explains_when_the_voice_is_missing()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(site, unit);
            editor.Tests.Single(t => t.Definition.Id == "hvl").Inputs[0].Readings[0].Value = "3.4";

            Assert.Equal("Half-value layer. HVL 3.4.", editor.ReadbackText());

            editor.Reader = new Olympus_2.Services.ReadAloud(() => false);
            await editor.ReadBackCommand.ExecuteAsync(null);
            Assert.Equal(Olympus_2.Services.ReadAloud.Missing, editor.ValidationMessage);
        }
    }

    [AvaloniaFact]
    public void Metadata_strip_starts_collapsed_updates_summary_and_auto_starts_timer_when_enabled()
    {
        var (db, site, unit) = Setup();
        using (db)
        {
            var editor = Open(site, unit);
            Assert.False(editor.IsMetadataExpanded);
            Assert.Contains(editor.TestDateText!, editor.MetadataSummary);
            Assert.False(editor.IsTimerOn);

            editor.TestType = "Acceptance";
            editor.Physicist = "Zack";
            Assert.Equal($"Acceptance · {editor.TestDateText} · Zack", editor.MetadataSummary);

            editor.ToggleMetadataCommand.Execute(null);
            Assert.True(editor.IsMetadataExpanded);

            Olympus_2.Models.AccountPreferences.CreateTables();
            Assert.True(Olympus_2.Models.AccountPreferences.SaveWork(new Olympus_2.Models.WorkDefaults { AutoStartTestTimer = true }));
            var timed = Open(site, unit);
            Assert.True(timed.IsTimerOn);
            timed.IsTimerOn = false;
        }
    }
}
