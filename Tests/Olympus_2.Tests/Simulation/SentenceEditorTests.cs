using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus_2.Controls;
using Olympus_2.Models.Simulation;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation;
using Olympus_2.Views.Simulation.Workspaces;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// The Notebook's <see cref="SentenceEditor"/> (step 6.12e): words and tokens read as one sentence (each editor's accessible name is its
/// label, its value and the whole sentence), errors show under the sentence, and the Acquisition cell's kernel token takes a typed name
/// (Siemens-style or generic, "Hann", "Bone") into the same Set-up view model, a bad name showing the kernel parser's error.
/// </summary>
public class SentenceEditorTests
{
    private static SentenceToken Token(string key, string label, object? value, Control editor, string? error = null) =>
        new() { Key = key, Label = label, Value = value, Content = editor, Error = error };

    [AvaloniaFact]
    public void The_sentence_reads_with_each_value_in_place_and_every_editor_is_named_with_the_whole_sentence()
    {
        var kv = new TextBox();
        var noise = new CheckBox();
        var editor = new SentenceEditor { Sentence = "Scan at {kv} kV, noise {noise}." };
        editor.Tokens.Add(Token("kv", "Tube voltage (kV)", "120", kv));
        editor.Tokens.Add(new SentenceToken { Key = "noise", Label = "Noise", Value = true, OnText = "on", OffText = "off", Content = noise });

        Assert.Equal("Scan at 120 kV, noise on.", editor.SentenceText);
        Assert.Equal("Scan at 120 kV, noise on.", AutomationProperties.GetName(editor));
        Assert.Equal("Tube voltage (kV): 120. Scan at 120 kV, noise on.", AutomationProperties.GetName(kv));
        Assert.Equal("Noise: on. Scan at 120 kV, noise on.", AutomationProperties.GetName(noise));

        // a value changes: the sentence and every name read it again
        editor.Tokens[0].Value = "140";
        editor.Tokens[1].Value = false;
        Assert.Equal("Scan at 140 kV, noise off.", editor.SentenceText);
        Assert.Equal("Noise: off. Scan at 140 kV, noise off.", AutomationProperties.GetName(noise));
        Assert.Empty(editor.ErrorTexts);

        // an error shows under the sentence and is the editor's help text
        editor.Tokens[0].Error = "Must be 70 to 150";
        Assert.Equal(["Tube voltage (kV): Must be 70 to 150"], editor.ErrorTexts);
        Assert.Equal("Must be 70 to 150", AutomationProperties.GetHelpText(kv));
        editor.Tokens[0].Error = null;
        Assert.Empty(editor.ErrorTexts);
        Assert.Null(AutomationProperties.GetHelpText(kv));
    }

    [AvaloniaFact]
    public void Punctuation_stays_with_its_token_and_an_unknown_key_reads_as_written()
    {
        var editor = new SentenceEditor { Sentence = "Turned {rotation}° about {axis}." };
        editor.Tokens.Add(Token("rotation", "Rotation (°)", "15", new TextBox()));
        var window = new Window { Width = 800, Height = 200, Content = editor };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Turned 15° about {axis}.", editor.SentenceText);
            var line = Assert.IsType<WrapPanel>(editor.GetVisualDescendants().OfType<WrapPanel>().First());
            // "Turned", then the token with its "°" in one piece (it never wraps away from it), "about", "{axis}."
            Assert.Equal(4, line.Children.Count);
            var chunk = Assert.IsType<StackPanel>(line.Children[1]);
            Assert.IsType<SentenceToken>(chunk.Children[0]);
            Assert.Equal("°", Assert.IsType<TextBlock>(chunk.Children[1]).Text);
        }
        finally { window.Close(); }
    }

    private static (StudyScreenView View, Window Window) Notebook(StudyScreenViewModel study)
    {
        var view = new StudyScreenView { DataContext = study };
        var window = new Window { Width = 1920, Height = 1080, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (view, window);
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaTheory]
    [InlineData("Hann", false)]
    [InlineData("Bone", false)]
    [InlineData("Br40f", true)]
    [InlineData("Hr56f", true)]
    public void The_kernel_token_takes_a_typed_name_into_the_Set_up(string typed, bool siemensStyle)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook });
        var (view, window) = Notebook(study);
        try
        {
            var notebook = Assert.IsType<NotebookWorkspaceView>(view.WorkspaceView);
            var box = Named<TextBox>(notebook, "KernelTokenBox");
            Assert.False(box.IsReadOnly);
            if (typed == study.Setup.Kernel) box.Text = "Bone";   // start from another kernel so the typing is a change

            box.Text = typed;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(typed, study.Setup.Kernel);
            Assert.Equal(typed, study.Setup.Current()!.Kernel);
            Assert.Equal(siemensStyle, study.Setup.KernelPicker!.IsSiemensStyle);
            var sentence = Named<SentenceEditor>(notebook, "ReconstructionSentence");
            Assert.Equal($"Reconstruct with the {typed} kernel ({ScanPreset.FbpUntilIterativeText}).", sentence.SentenceText);
            Assert.Equal($"Default reconstruction kernel: {typed}. {sentence.SentenceText}", AutomationProperties.GetName(box));
            Assert.Empty(sentence.ErrorTexts);
        }
        finally { window.Close(); }
    }

    [AvaloniaTheory]
    [InlineData("Bx40f")]
    [InlineData("Br4")]
    [InlineData("Hannn")]
    public void A_bad_kernel_name_shows_the_parsers_error_under_the_sentence_and_keeps_the_last_usable_kernel(string typed)
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook });
        var (view, window) = Notebook(study);
        try
        {
            var notebook = Assert.IsType<NotebookWorkspaceView>(view.WorkspaceView);
            var box = Named<TextBox>(notebook, "KernelTokenBox");
            var before = study.Setup.Kernel;

            box.Text = typed;
            Dispatcher.UIThread.RunJobs();

            var picker = study.Setup.KernelPicker!;
            Assert.NotNull(picker.NameError);
            Assert.Equal(before, study.Setup.Kernel);   // the last usable kernel stays
            var sentence = Named<SentenceEditor>(notebook, "ReconstructionSentence");
            Assert.Equal([$"Default reconstruction kernel: {picker.NameError}"], sentence.ErrorTexts);
            Assert.Equal(picker.NameError, AutomationProperties.GetHelpText(box));
            var error = sentence.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Classes.Contains("ErrorText"));
            Assert.True(error.IsEffectivelyVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_bad_name_with_a_position_says_where_the_parser_stopped()
    {
        using var db = TestDatabase.Create();
        using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(SimulatedStudyState.Draft),
            settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook });
        var (view, window) = Notebook(study);
        try
        {
            var box = Named<TextBox>(view.WorkspaceView!, "KernelTokenBox");
            box.Text = "Br4x";
            Dispatcher.UIThread.RunJobs();
            Assert.StartsWith("Position ", study.Setup.KernelPicker!.NameError);
            Assert.Contains(Named<SentenceEditor>(view.WorkspaceView!, "ReconstructionSentence").ErrorTexts, t => t.Contains("Position "));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Every_token_is_reachable_by_keyboard_and_read_only_outside_Draft()
    {
        using var db = TestDatabase.Create();
        foreach (var state in new[] { SimulatedStudyState.Draft, SimulatedStudyState.Complete })
        {
            using var study = new StudyScreenViewModel(SimulationPageTests.StudyIn(state),
                settings: UserSimulationSettings.Default with { Layout = SimulationLayout.Notebook });
            var (view, window) = Notebook(study);
            try
            {
                var sentences = view.WorkspaceView!.GetVisualDescendants().OfType<SentenceEditor>().ToList();
                Assert.Equal(["PhantomSentence", "TechniqueSentence", "GeometrySentence", "ReconstructionSentence", "PhysicsSentence", "DetectorSentence"],
                    sentences.Select(s => s.Name));
                // the tokens' editors (not the parts of their templates, such as a drop-down's hidden text box)
                var editors = sentences.SelectMany(s => s.GetVisualDescendants().OfType<Control>()
                    .Where(i => i is TextBox or ComboBox or CheckBox or RadioButton && i.TemplatedParent is null)).ToList();
                Assert.True(editors.Count >= 20, $"only {editors.Count} token editors");
                Assert.All(editors, e =>
                {
                    Assert.True(e.Focusable && e.IsTabStop && e.IsEffectivelyVisible, $"{e.GetType().Name} can't be reached by Tab");
                    var name = AutomationProperties.GetName(e);
                    Assert.False(string.IsNullOrWhiteSpace(name));
                    Assert.Contains(e.FindAncestorOfType<SentenceEditor>()!.SentenceText, name);
                });
                var kv = sentences[1].GetVisualDescendants().OfType<TextBox>().First(t => t.TemplatedParent is null);
                Assert.True(kv.Focus());
                Assert.Equal(state != SimulatedStudyState.Draft, kv.IsReadOnly);
            }
            finally { window.Close(); }
        }
    }
}
