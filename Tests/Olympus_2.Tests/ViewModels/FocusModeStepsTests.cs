using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Models.Testing.Suites;
using Olympus_2.Services;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;
using ShadUI;
using Xunit;

namespace Olympus_2.Tests.ViewModels;

/// <summary>
/// Focus mode's step layouts (glossary: Focus mode): tables, rows or readings become steps; Enter, auto-advance, skip, repeat and
/// review move through them; the dialog's values are the steps' values; the choices are kept per account.
/// </summary>
public class FocusModeStepsTests
{
    // ------------------------------------------------------------------ pure groups

    private sealed class Store
    {
        public readonly Dictionary<string, string?> Values = new();

        public FocusField Field(string key, string column, string row, FocusFieldKind kind = FocusFieldKind.Reading) =>
            new(key, column, row, string.Empty, kind, kind == FocusFieldKind.Choice ? new[] { "A", "B" } : null,
                () => Values.GetValueOrDefault(key), v => Values[key] = v, () => true);
    }

    /// <summary>Table "kv": 3 rows × (Set fixed-as-calculated, Measured, Error calculated); table "calc": only calculated; card "c": 2 inputs × 2 readings.</summary>
    private static List<FocusGroup> Groups(Store s)
    {
        var columns = new[] { new FocusColumn("Set", "kVp"), new FocusColumn("Measured", "kVp"), new FocusColumn("Note", "") };
        var rows = Enumerable.Range(1, 3).Select(r => new FocusRow($"Shot {r}", new FocusField?[]
        {
            s.Field($"kv.set#{r}", "Set", $"Shot {r}", FocusFieldKind.Calculated),
            s.Field($"kv.meas#{r}", "Measured", $"Shot {r}"),
            s.Field($"kv.note#{r}", "Note", $"Shot {r}", FocusFieldKind.Text),
        })).ToList();
        var calc = new FocusGroup("calc", "Beam", "Calculated only", new[] { new FocusColumn("Err", "") },
            new[] { new FocusRow("1", new FocusField?[] { s.Field("calc#1", "Err", "1", FocusFieldKind.Calculated) }) }, true, Array.Empty<string>());
        var card = new FocusGroup("test:c", "Generator", "Card", new[] { new FocusColumn("Reading 1", ""), new FocusColumn("Reading 2", "") },
            new[]
            {
                new FocusRow("In 1", new FocusField?[] { s.Field("c|a#1", "Reading 1", "In 1"), s.Field("c|a#2", "Reading 2", "In 1") }),
                new FocusRow("In 2", new FocusField?[] { s.Field("c|b#1", "Reading 1", "In 2"), null }),
            }, false, new[] { "c" }, isCard: true);
        return new List<FocusGroup> { new("kv", "Beam", "kVp sweep", columns, rows, true, new[] { "acc" }), calc, card };
    }

    [Fact]
    public void Options_keep_their_text_and_unknown_parts_keep_the_defaults()
    {
        var options = new FocusModeOptions { Layout = FocusModeLayout.RowByRow, SkipQueue = true, ReviewPage = false, PhoneDrives = true };
        Assert.Equal(options, FocusModeOptions.Parse(options.ToText()));
        Assert.Equal(new FocusModeOptions(), FocusModeOptions.Parse("layout=sideways;map=yes;unknown=1"));
        Assert.Equal(FocusModeLayout.OneReading, FocusModeOptions.Parse("layout=oneReading").Layout);
        Assert.True(new FocusModeOptions().IsStepped);   // Table pages by default: Focus mode goes one table at a time (item 25)
    }

    [Fact]
    public void Each_layout_makes_its_steps_and_groups_with_nothing_to_fill_get_none()
    {
        var s = new Store();
        var groups = Groups(s);

        var tables = FocusModePlan.Steps(groups, new FocusModeOptions { Layout = FocusModeLayout.TablePages });
        Assert.Equal(new[] { FocusStepKind.Table, FocusStepKind.Table, FocusStepKind.Review }, tables.Select(t => t.Kind));
        Assert.Equal(new[] { "kv", "test:c" }, tables.Take(2).Select(t => t.Group!.Id));
        // A table goes down each column (Measured 1-3, then Note 1-3); a card goes across its rows.
        Assert.Equal(new[] { "kv.meas#1", "kv.meas#2", "kv.meas#3", "kv.note#1", "kv.note#2", "kv.note#3" }, tables[0].Fields.Select(f => f.Key));
        Assert.Equal(new[] { "c|a#1", "c|a#2", "c|b#1" }, tables[1].Fields.Select(f => f.Key));

        var rows = FocusModePlan.Steps(groups, new FocusModeOptions { Layout = FocusModeLayout.RowByRow, SkipQueue = true, ReviewPage = false });
        Assert.Equal(3 + 2 + 2, rows.Count);
        Assert.Equal(new[] { "kv.meas#2", "kv.note#2" }, rows[1].Fields.Select(f => f.Key));
        Assert.Equal(FocusStepKind.Skipped, rows[^2].Kind);
        Assert.Equal(FocusStepKind.Done, rows[^1].Kind);

        var readings = FocusModePlan.Steps(groups, new FocusModeOptions { Layout = FocusModeLayout.OneReading });
        Assert.Equal(6 + 3 + 1, readings.Count);
        Assert.All(readings.Take(9), r => Assert.Single(r.Fields));
        Assert.Equal("kv.note#1", readings[3].Field!.Key);
    }

    private static FocusModeViewModel Steps(Store s, FocusModeOptions options, List<FocusGroup>? groups = null,
        Func<string, FocusTestResult?>? result = null)
    {
        groups ??= Groups(s);
        return new FocusModeViewModel(options, new FocusModeHost { Groups = () => groups, Result = result ?? (_ => null) });
    }

    [AvaloniaFact]
    public void Enter_goes_down_the_column_then_to_the_next_step_and_auto_advance_skips_filled_boxes()
    {
        var s = new Store();
        var steps = Steps(s, new FocusModeOptions { Layout = FocusModeLayout.TablePages, AutoAdvance = false });
        Assert.Equal("kv.meas#1", steps.CurrentField!.Key);
        Assert.True(steps.CurrentField.IsCurrent);
        steps.CurrentField.Text = "80.4";
        Assert.Equal("80.4", s.Values["kv.meas#1"]);
        steps.Enter();
        Assert.Equal("kv.meas#2", steps.CurrentField!.Key);
        for (var i = 0; i < 4; i++) steps.Enter();
        Assert.Equal("kv.note#3", steps.CurrentField!.Key);
        steps.Enter();
        Assert.Equal(1, steps.StepIndex);
        Assert.Equal("c|a#1", steps.CurrentField!.Key);
        steps.Back();
        Assert.Equal("kv.note#3", steps.CurrentField!.Key);

        s.Values.Clear();
        s.Values["kv.meas#2"] = "1";
        var auto = Steps(s, new FocusModeOptions { Layout = FocusModeLayout.TablePages });
        Assert.Equal("kv.meas#1", auto.CurrentField!.Key);
        auto.Enter();
        Assert.Equal("kv.meas#3", auto.CurrentField!.Key);   // the filled box is passed over
    }

    [AvaloniaFact]
    public void The_steps_open_on_the_first_step_with_an_empty_box()
    {
        var s = new Store();
        foreach (var key in new[] { "kv.meas#1", "kv.meas#2", "kv.meas#3", "kv.note#1", "kv.note#2", "kv.note#3" }) s.Values[key] = "1";
        var steps = Steps(s, new FocusModeOptions { Layout = FocusModeLayout.TablePages });
        Assert.Equal("test:c", steps.CurrentStep.Group!.Id);
        Assert.Equal("6 / 9 readings", steps.ReadingsText);
        Assert.Equal(FocusModeViewModel.Done, steps.Map.Single(m => m.Group?.Id == "kv").State);
        Assert.Equal(new[] { "Beam", "kVp sweep", "Generator", "Card" }, steps.Map.Select(m => m.Title));
    }

    [AvaloniaFact]
    public void Skip_lists_the_reading_for_its_own_step_and_filling_it_takes_it_off()
    {
        var s = new Store();
        var steps = Steps(s, new FocusModeOptions { Layout = FocusModeLayout.OneReading, SkipQueue = true });
        var first = steps.CurrentField!;
        steps.Skip();
        Assert.True(first.IsSkipped);
        Assert.Equal("kv.meas#2", steps.CurrentField!.Key);
        Assert.Single(steps.Skipped);
        steps.GoToStep(steps.Steps.Count - 2);
        Assert.True(steps.IsSkippedStep);
        Assert.Same(first, steps.CurrentField);
        first.Text = "79";
        Assert.False(first.IsSkipped);
        Assert.Empty(steps.StepFields);
    }

    [AvaloniaFact]
    public void Equals_repeats_the_reading_above_and_the_card_reading_before()
    {
        var s = new Store();
        var steps = Steps(s, new FocusModeOptions { Layout = FocusModeLayout.TablePages, KeyboardRhythm = true });
        steps.CurrentField!.Text = "80.4";
        steps.Enter();
        steps.RepeatAbove();
        Assert.Equal("80.4", s.Values["kv.meas#2"]);
        Assert.Equal("kv.meas#3", steps.CurrentField!.Key);
        Assert.Contains("Shot 3", steps.NowText);
        Assert.StartsWith("Next: ", steps.UpNextText);

        steps.GoToStep(1);
        steps.CurrentField!.Text = "5";
        steps.Enter();
        steps.RepeatAbove();
        Assert.Equal("5", s.Values["c|a#2"]);
    }

    [AvaloniaFact]
    public void The_review_lists_empty_readings_and_failing_tests_and_fix_goes_to_the_first_empty_box()
    {
        var s = new Store();
        var steps = Steps(s, new FocusModeOptions { Layout = FocusModeLayout.TablePages },
            result: id => id == "acc" ? new FocusTestResult("acc", "Accuracy", TestStatus.Fail, "+7 %", "±5 %", string.Empty) : null);
        steps.CurrentField!.Text = "90";
        steps.GoToStep(steps.Steps.Count - 1);
        Assert.True(steps.IsReviewStep);
        Assert.Null(steps.CurrentField);
        var kv = steps.Review.Single(r => r.Group.Id == "kv");
        Assert.Equal(FocusModeViewModel.Failed, kv.State);
        Assert.Contains("5 readings are empty", kv.Problems);
        Assert.Contains(kv.Problems, p => p.StartsWith("Accuracy: Fail", StringComparison.Ordinal));
        steps.FixCommand.Execute(kv);
        Assert.Equal(0, steps.StepIndex);
        Assert.Equal("kv.meas#2", steps.CurrentField!.Key);
    }

    [AvaloniaFact]
    public void With_phone_drives_a_value_from_elsewhere_moves_the_steps_after_it()
    {
        var s = new Store();
        var source = new ObservableValue();
        var phone = new FocusField("c|b#1", "Value", "In 2", string.Empty, FocusFieldKind.Reading, null,
            () => source.Value, v => source.Value = v, () => true, null, source, nameof(ObservableValue.Value));
        var groups = Groups(s);
        groups[2] = new FocusGroup("test:c", "Generator", "Card", new[] { new FocusColumn("Value", "") },
            new[] { new FocusRow("In 1", new FocusField?[] { s.Field("c|a#1", "Value", "In 1") }), new FocusRow("In 2", new FocusField?[] { phone }) },
            false, new[] { "c" }, isCard: true);
        groups.Add(new FocusGroup("test:d", "Generator", "D", new[] { new FocusColumn("Value", "") },
            new[] { new FocusRow("X", new FocusField?[] { s.Field("d|x#1", "Value", "X") }) }, false, new[] { "d" }, isCard: true));
        var steps = Steps(s, new FocusModeOptions { Layout = FocusModeLayout.OneReading, PhoneDrives = true }, groups);
        Assert.Equal("kv.meas#1", steps.CurrentField!.Key);
        source.Value = "12";   // typed on the phone
        Assert.Equal("d|x#1", steps.CurrentField!.Key);

        var still = Steps(new Store(), new FocusModeOptions { Layout = FocusModeLayout.OneReading }, groups);
        source.Value = "13";
        Assert.Equal("kv.meas#1", still.CurrentField!.Key);   // without Phone drives nothing moves
    }

    private sealed class ObservableValue : CommunityToolkit.Mvvm.ComponentModel.ObservableObject
    {
        private string? _value;
        public string? Value { get => _value; set => SetProperty(ref _value, value); }
    }

    // ------------------------------------------------------------------ in the testing dialog

    /// <summary>The same shared page as the tabs tests: a kVp table, an output table, one cell; and a test card "Direct".</summary>
    private static ResolvedSuite Suite()
    {
        var page = new SuitePage
        {
            Id = "beam", Name = "Beam",
            Tables =
            {
                new() { Id = "kv", Label = "kVp sweep", RowLabel = "Shot", Rows = new() { Mode = PageRows.Open, Start = 3, MaxRows = 10 },
                    Columns = { new() { Id = "set", Label = "Set", Unit = "kVp" }, new() { Id = "meas", Label = "Measured", Unit = "kVp" },
                        new() { Id = "err", Label = "Error", Unit = "%", Kind = PageColumn.Calculated, Formula = "({meas} - {set}) / {set} * 100", Decimals = 1 } } },
                new() { Id = "mas", Label = "Output", Rows = new() { Mode = PageRows.Open, Start = 3, MaxRows = 10 },
                    Columns = { new() { Id = "mr", Label = "mR" } } },
            },
            Cells = { new() { Id = "hvl", Label = "HVL", Unit = "mm Al" } }
        };
        SuiteTest Test(string id, string name, string section, string? formula) => new() { Id = id, Name = name, Section = section, Formula = formula };
        var direct = Test("direct", "Direct", "Beam quality", "{x}");
        direct.Inputs.Add(new SuiteInput { Id = "x", Label = "X" });
        return new ResolvedSuite
        {
            Pages = new[] { page },
            Tests = new[]
            {
                new ResolvedTest(Test("accuracy", "Accuracy", "Generator", "max({data.beam.kv.err})"), ResolvedOrigin.Base),
                new ResolvedTest(Test("output", "Output", "Generator", "mean({data.beam.mas.mr})"), ResolvedOrigin.Base),
                new ResolvedTest(Test("hvl", "HVL", "Beam quality", "{data.beam.hvl}"), ResolvedOrigin.Base),
                new ResolvedTest(direct, ResolvedOrigin.Base),
            }
        };
    }

    private static TestSessionEditorViewModel Open(Sites site, Units unit) =>
        new(new DialogManager(), site, unit, Suite(), new TestSession
        {
            UnitType = "CT", TestDate = new DateTime(2026, 10, 1), TemplateVersionID = 1,
            Results = new() { new() { TestId = "accuracy" }, new() { TestId = "output" }, new() { TestId = "hvl" }, new() { TestId = "direct" } }
        }, mode: SessionMode.Trial);

    [AvaloniaFact]
    public void In_the_dialog_tables_page_cells_and_cards_become_steps_and_esc_keeps_the_values()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var editor = Open(site, unit);

        editor.FocusModePanel.IsWholePage = true;
        editor.IsFocusMode = true;
        Assert.Null(editor.FocusSteps);   // Whole page: the dialog as before
        editor.FocusModePanel.IsTablePages = true;
        var steps = Assert.IsType<FocusModeViewModel>(editor.FocusSteps);
        Assert.False(editor.ShowDialogCard);
        Assert.Equal(new[] { "beam.kv", "beam.mas", "beam.cells", "test:direct" }, steps.Groups.Select(g => g.Id));
        Assert.Equal(new[] { "accuracy" }, steps.Groups[0].Tests);
        Assert.Equal(new[] { "Set", "Measured", "Error" }, steps.Groups[0].Columns.Select(c => c.Title));
        Assert.Equal("Page cells", steps.Groups[2].Title);
        Assert.Equal("Set (kVp)", steps.CurrentField!.Prompt);

        steps.CurrentField.Text = "80";
        steps.Enter();
        steps.CurrentField!.Text = "100";
        steps.GoToStep(1);
        for (var i = 0; i < 3; i++) { steps.CurrentField!.Text = "10" + i; steps.Enter(); }
        // The open table grew a fourth row: the steps were built again and the keyboard is in it.
        Assert.Equal(4, steps.Groups[1].Rows.Count);
        Assert.Equal("Output", steps.CurrentStep.Group!.Title);
        Assert.Equal("@beam.mas.mr#4", steps.CurrentField!.Key);

        editor.IsFocusMode = false;   // Esc
        Assert.Null(editor.FocusSteps);
        Assert.True(editor.ShowDialogCard);
        var page = editor.InputPages.Single();
        Assert.Equal("80", page.ToKeys()["@beam.kv.set#1"]);
        Assert.Equal("102", page.ToKeys()["@beam.mas.mr#3"]);
    }

    [AvaloniaFact]
    public void Voice_first_fills_the_box_and_moves_on_and_phone_drives_follows_a_cell_filled_elsewhere()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        var (site, unit) = db.AddSiteAndUnit();
        GlobalConfig.currentUser = null;
        var editor = Open(site, unit);
        editor.IsFocusMode = true;
        editor.FocusModePanel.IsTablePages = true;
        editor.FocusModePanel.VoiceFirst = true;
        editor.FocusModePanel.PhoneDrives = true;
        var steps = Assert.IsType<FocusModeViewModel>(editor.FocusSteps);
        Assert.True(steps.Options.VoiceFirst);

        // Voice: what is heard goes in the box the keyboard is in (a Data Entry cell), then the steps move on.
        var first = steps.CurrentField!;
        Assert.Equal("@beam.kv.set#1", first.Key);
        var voice = Assert.IsType<VoiceField>(TestSessionEditorViewModel.VoiceFieldOf(first));
        voice.Fill("eighty");
        Assert.Equal("80", first.Text);
        Assert.NotSame(first, steps.CurrentField);

        // A card reading is a voice field too.
        var card = steps.Groups.Single(g => g.Id == "test:direct").EntryFields.First();
        Assert.NotNull(TestSessionEditorViewModel.VoiceFieldOf(card));

        // Phone: a cell filled elsewhere (the phone writes the page cell) takes the steps to the box after it.
        var cell = (PageCellViewModel)steps.Groups.Single(g => g.Id == "beam.mas").EntryFields.First().Source!;
        cell.Text = "101";
        Assert.Equal("Output", steps.CurrentStep.Group!.Title);
        Assert.NotEqual("@beam.mas.mr#1", steps.CurrentField!.Key);
        editor.IsFocusMode = false;
    }

    [AvaloniaFact]
    public void The_layout_and_features_are_kept_per_account()
    {
        using var db = TestDatabase.Create(includeSuites: true);
        GlobalConfig.currentUser = new User { UserId = 9301, Username = "phys", FirstName = "Test", AccessLevel = AccessLevels.Physicist };
        try
        {
            Assert.Equal(new FocusModeOptions(), FocusModeStore.Load());
            var chosen = new FocusModeOptions { Layout = FocusModeLayout.OneReading, ToleranceGauge = true, ProgressMap = false };
            FocusModeStore.Save(chosen);
            Assert.Equal(chosen, FocusModeStore.Load());
            GlobalConfig.currentUser = new User { UserId = 9302, Username = "other", FirstName = "Other", AccessLevel = AccessLevels.Physicist };
            Assert.Equal(new FocusModeOptions(), FocusModeStore.Load());
        }
        finally
        {
            GlobalConfig.currentUser = null;
        }
    }

    [AvaloniaFact]
    public void Voice_first_is_offered_only_where_voice_entry_works()
    {
        var problem = "Voice entry works on Windows only, for now";
        var panel = new FocusModeOptionsViewModel(new FocusModeOptions(), _ => { }, () => problem, () => null);
        Assert.False(panel.CanUseVoice);   // Whole page: no features
        panel.IsRowByRow = true;
        Assert.False(panel.CanUseVoice);
        Assert.Equal(problem, panel.VoiceTip);
        Assert.True(panel.CanUsePhone);
        problem = null!;
        panel.RefreshAvailability();
        Assert.True(panel.CanUseVoice);
    }
}
