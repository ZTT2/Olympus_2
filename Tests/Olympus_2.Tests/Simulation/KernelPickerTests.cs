using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Olympus.Simulation.Phantoms;
using Olympus.Simulation.Physics.Ct.ReconKernels;
using Olympus.Simulation.Pipeline;
using Olympus_2.ViewModels.Simulation;
using Olympus_2.Views.Simulation.Panels;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Simulation;

/// <summary>
/// Step 6.7a: the KernelPicker (Siemens-kernels addendum §3). The view model fills the pickers from a typed name, shows the parser's error
/// with its position, disables the sub-types that are not modelled with their reason, hatches the index range the unit can't reach and
/// reads "≈" until a calibration is known; the view renders each state headless in dark and light with accessible names, and the
/// index slider steps with the arrows, Page Up/Down and Home/End.
/// </summary>
public class KernelPickerTests
{
    private static readonly SimulatedUnitDefinition Unit = BuiltInDefinitions.Units.Get("generic-ct-64@1");

    private static KernelPickerViewModel Picker(string kernel = "Br40f", IReadOnlyDictionary<string, MeasuredKernel>? measured = null) =>
        new(Unit, SimulationRecipe.Realistic, kernel, measured);

    [Fact]
    public void A_unit_that_does_not_offer_Br_still_opens_on_a_kernel_it_does_offer()
    {
        var unit = Unit with { Ct = Unit.Ct! with { Kernels = new CtKernelFamilies(["Standard", "Bone"], ["Hr"]) } };

        var picker = new KernelPickerViewModel(unit, SimulationRecipe.Realistic, "Br40f");

        Assert.NotNull(picker.Kernel);
        Assert.True(KernelCatalogue.For(unit).Offers(picker.Kernel!));
    }

    [Fact]
    public void A_typed_name_fills_the_pickers_and_the_two_line_decode_line()
    {
        var picker = Picker("Standard");
        var changes = 0;
        picker.KernelChanged += (_, _) => changes++;

        picker.NameText = "Hr56f";

        Assert.True(picker.IsSiemensStyle);
        Assert.Equal(SiemensKernelType.Head, picker.SelectedType?.Type);
        Assert.Equal('r', picker.SelectedSubType?.Letter);
        Assert.Equal(56, picker.Index);
        Assert.Equal("Hr56f", picker.KernelName);
        Assert.Equal("Hr56f · head, regular, index 56", picker.DecodeLine1);
        Assert.StartsWith("50 % MTF ", picker.DecodeLine2);
        Assert.Matches(@"^50 % MTF \d+\.\d lp/cm \(table \d+\.\d\)$", picker.DecodeLine2);   // short: two lines at the inspector's width
        Assert.Contains("table", picker.DecodeInfo);                            // what "table" and the scan-mode letter mean: in the tooltip
        Assert.Contains(Olympus.Simulation.Physics.Ct.ReconKernels.KernelName.ScanModeNote, picker.DecodeInfo);
        Assert.Equal(1, changes);
        Assert.False(picker.HasNameError);
    }

    [Theory]
    [InlineData("Br4", 4)]
    [InlineData("Bx40", 2)]
    [InlineData("Br40fz", 6)]
    public void A_bad_name_shows_the_parser_error_with_the_failing_position_and_keeps_the_last_kernel(string typed, int position)
    {
        var picker = Picker("Br40f");
        var changes = 0;
        picker.KernelChanged += (_, _) => changes++;

        picker.NameText = typed;

        Assert.True(picker.HasNameError);
        Assert.StartsWith($"Position {position}: ", picker.NameError);
        Assert.Equal("Br40f", picker.KernelName);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void A_generic_name_switches_to_the_generic_kernels_and_shows_its_reached_50_percent_MTF()
    {
        var picker = Picker("Br40f");
        picker.NameText = "Hann";

        Assert.True(picker.IsGeneric);
        Assert.Equal("Hann", picker.SelectedGeneric);
        Assert.Matches(@"^Hann ≈ \d+\.\d lp/cm \(50 % MTF\)", picker.ReadoutText);
        Assert.False(picker.HasTarget);

        picker.IsSiemensStyle = true;   // back to the last Siemens-style kernel
        Assert.Equal("Br40f", picker.KernelName);
    }

    [Fact]
    public void Sub_types_that_are_not_modelled_are_disabled_with_their_reason_and_so_are_the_UHR_and_special_types()
    {
        var picker = Picker("Hr40f");

        var crisp = picker.SubTypeChoices.Single(s => s.Letter == 'c');
        Assert.False(crisp.IsEnabled);
        Assert.Contains("not modelled", crisp.Reason);
        Assert.Equal(crisp.Reason, crisp.Line);
        Assert.Contains("not available", crisp.AccessibleName);
        Assert.True(picker.SubTypeChoices.Single(s => s.Letter == 'f').IsEnabled);
        Assert.Equal("Same sharpness, finer grain", picker.SubTypeChoices.Single(s => s.Letter == 'f').Hint);
        Assert.All(picker.TypeChoices.Where(t => t.Type is SiemensKernelType.UltraHighResolution or SiemensKernelType.Special),
            t => Assert.False(t.IsEnabled));
        Assert.All(picker.TypeChoices.Where(t => !t.IsEnabled), t => Assert.False(string.IsNullOrWhiteSpace(t.Reason)));
    }

    [Fact]
    public void The_index_range_the_unit_cannot_reach_is_marked_limited_with_its_tick_and_sentence()
    {
        var picker = Picker("Br69f");

        Assert.Equal(32, picker.MinIndex);
        Assert.Equal(69, picker.MaxIndex);
        Assert.Equal(64, picker.LimitIndex);          // addendum §2.4: on generic-ct-64@1 Br above 64 is limited
        Assert.Equal("limit 64", picker.LimitText);
        Assert.True(picker.IsLimited);
        Assert.EndsWith("· limited", picker.IndexText);
        Assert.Matches(@"^Br69: this unit reaches 50 % MTF at \d+\.\d lp/cm \(Br69 aims at 8\.7\)$", picker.LimitedSentence);
        Assert.True(picker.LimitedWidth.Value > 0);

        picker.Index = 40;
        Assert.False(picker.IsLimited);
        Assert.Equal("40", picker.IndexText);
        Assert.Null(picker.LimitedSentence);
        Assert.Equal("Br40f", picker.KernelName);
    }

    [Fact]
    public void Readouts_are_approximate_until_the_kernel_is_calibrated_on_this_unit()
    {
        var picker = Picker("Br40f");
        Assert.True(picker.IsApproximate);
        Assert.StartsWith("≈ 50 % MTF ", picker.ReadoutText);
        Assert.Equal("Reached (≈)", picker.ReachedLegend);
        Assert.Matches(@"^50 % at \d+\.\d, 10 % at \d+\.\d lp/cm$", picker.CurveAccessibleName);

        var key = KernelPickerViewModel.CalibrationKeyOf(SiemensStyleKernel.Parse("Br40f"), KernelPickerViewModel.SystemOf(Unit, SimulationRecipe.Realistic));
        picker.UseMeasured(new Dictionary<string, MeasuredKernel> { [key] = new(3.61, 6.08) });

        Assert.False(picker.IsApproximate);
        Assert.Equal("50 % MTF 3.6 lp/cm · 10 % MTF 6.1 lp/cm", picker.ReadoutText.Replace(',', '.'));
        Assert.Equal("50 % at 3.6, 10 % at 6.1 lp/cm", picker.CurveAccessibleName.Replace("3,6", "3.6").Replace("6,1", "6.1"));
    }

    [Fact]
    public void Measured_kernels_are_read_from_a_fingerprint_with_a_wire_check()
    {
        const string json = """{"reconKernel":{"name":"Br40f-style","calibrationKey":"abc","wireRho50LpPerCm":3.6,"wireRho10LpPerCm":6.1}}""";
        var measured = KernelPickerViewModel.MeasuredFrom([json, "{\"reconKernel\":{\"name\":\"Standard\"}}", "not json", null]);
        Assert.Equal(new MeasuredKernel(3.6, 6.1), Assert.Single(measured).Value);
    }

    [Fact]
    public void A_read_only_picker_shows_the_kernel_and_takes_no_change()
    {
        var picker = Picker("Br40f");
        picker.IsEditable = false;
        var changes = 0;
        picker.KernelChanged += (_, _) => changes++;

        picker.Index = 56;
        picker.NameText = "Hr60f";

        Assert.Equal("Br40f", picker.KernelName);
        Assert.Equal(40, picker.Index);
        Assert.Equal(0, changes);
    }

    // ------------------------------------------------------------------ the view

    public static TheoryData<string, string> States()
    {
        var data = new TheoryData<string, string>();
        foreach (var state in new[] { "Typed", "BadName", "DisabledSubType", "Limited", "Generic" })
        foreach (var variant in new[] { "Dark", "Light" })
            data.Add(state, variant);
        return data;
    }

    private static KernelPickerViewModel PickerIn(string state) => state switch
    {
        "Typed" => Typed(Picker("Standard"), "Br40f"),
        "BadName" => Typed(Picker("Br40f"), "Br4"),
        "DisabledSubType" => Picker("Hr40f"),
        "Limited" => Picker("Br69f"),
        "Generic" => Picker("Hann"),
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    private static KernelPickerViewModel Typed(KernelPickerViewModel picker, string name)
    {
        picker.NameText = name;
        return picker;
    }

    private static (Window Window, KernelPicker View) Show(KernelPickerViewModel model, string variant)
    {
        var view = new KernelPicker { DataContext = model, Width = 320 };
        var window = new Window
        {
            Width = 420, Height = 1400, Content = new ScrollViewer { Content = view },
            RequestedThemeVariant = variant == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light,
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaTheory]
    [MemberData(nameof(States))]
    public void Each_state_renders_with_accessible_names_and_no_trimmed_text(string state, string variant)
    {
        var model = PickerIn(state);
        var (window, view) = Show(model, variant);
        try
        {
            Assert.NotNull(window.CaptureRenderedFrame());
            Assert.Equal("Kernel name", AutomationProperties.GetName(Named<TextBox>(view, "KernelNameBox")));
            Assert.Equal("Generic kernels", AutomationProperties.GetName(Named<RadioButton>(view, "GenericSegment")));
            Assert.Equal("Siemens-style kernels", AutomationProperties.GetName(Named<RadioButton>(view, "SiemensSegment")));
            Assert.Equal(model.CurveAccessibleName, AutomationProperties.GetName(Named<StackPanel>(view, "MtfCurve")));
            var curve = Named<StackPanel>(view, "MtfCurve");
            Assert.True(curve.Bounds.Width >= KernelPickerViewModel.CurveWidth, $"curve {curve.Bounds.Width} wide");
            var texts = view.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
            Assert.All(texts, t => Assert.Equal(Avalonia.Media.TextTrimming.None, t.TextTrimming));
            Assert.Contains(texts, t => t.Text == "50 %");
            Assert.Contains(texts, t => t.Text == "10 %");

            switch (state)
            {
                case "Typed":
                    Assert.Equal(model.DecodeLine1, Named<TextBlock>(view, "DecodeLine1").Text);
                    Assert.True(Named<TextBlock>(view, "DecodeLine2").IsEffectivelyVisible);
                    Assert.StartsWith("≈ ", Named<TextBlock>(view, "Readout").Text);
                    Assert.Equal("Resolution index", AutomationProperties.GetName(Named<Slider>(view, "IndexSlider")));
                    break;
                case "BadName":
                    Assert.True(Named<TextBlock>(view, "NameErrorText").IsEffectivelyVisible);
                    Assert.StartsWith("Position 4: ", Named<TextBlock>(view, "NameErrorText").Text);
                    break;
                case "DisabledSubType":
                    var items = Named<ListBox>(view, "SubTypeList").GetVisualDescendants().OfType<ListBoxItem>().ToList();
                    var crisp = items.Single(i => i.DataContext is KernelSubTypeChoice { Letter: 'c' });
                    Assert.False(crisp.IsEnabled);
                    Assert.Contains("not available", AutomationProperties.GetName(crisp));
                    Assert.False(string.IsNullOrWhiteSpace(AutomationProperties.GetHelpText(crisp)));
                    Assert.Contains(crisp.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == ((KernelSubTypeChoice)crisp.DataContext!).Reason);
                    break;
                case "Limited":
                    Assert.True(Named<Border>(view, "LimitedHatch").IsEffectivelyVisible);
                    Assert.Equal("limit 64", Named<TextBlock>(view, "LimitTick").Text);
                    Assert.EndsWith("limited", Named<TextBlock>(view, "IndexValue").Text);
                    Assert.True(Named<TextBlock>(view, "LimitedSentence").IsEffectivelyVisible);
                    Assert.Contains("limited", AutomationProperties.GetHelpText(Named<Slider>(view, "IndexSlider")));
                    break;
                case "Generic":
                    Assert.True(Named<ComboBox>(view, "GenericBox").IsEffectivelyVisible);
                    Assert.False(Named<StackPanel>(view, "SiemensPickers").IsEffectivelyVisible);
                    Assert.False(Named<Avalonia.Controls.Shapes.Path>(view, "TargetLine").IsEffectivelyVisible);
                    Assert.Equal("Generic kernel", AutomationProperties.GetName(Named<ComboBox>(view, "GenericBox")));
                    break;
            }
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_index_slider_steps_with_the_arrows_Page_Up_and_Down_and_jumps_with_Home_and_End()
    {
        var model = Picker("Br40f");
        var (window, view) = Show(model, "Dark");
        try
        {
            var slider = Named<Slider>(view, "IndexSlider");
            slider.Focus();
            void Press(Key key)
            {
                var physical = key switch
                {
                    Key.Right => PhysicalKey.ArrowRight, Key.Left => PhysicalKey.ArrowLeft, Key.PageUp => PhysicalKey.PageUp,
                    Key.PageDown => PhysicalKey.PageDown, Key.Home => PhysicalKey.Home, _ => PhysicalKey.End,
                };
                window.KeyPress(key, RawInputModifiers.None, physical, null);
                Dispatcher.UIThread.RunJobs();
            }
            Press(Key.Right);
            Assert.Equal(41, model.Index);
            Press(Key.Left);
            Assert.Equal(40, model.Index);
            Press(Key.PageUp);
            Assert.Equal(40 + KernelPickerViewModel.IndexLargeChange, model.Index);
            Press(Key.PageDown);
            Assert.Equal(40, model.Index);
            Press(Key.Home);
            Assert.Equal(32, model.Index);
            Assert.Equal("Br32f", model.KernelName);
            Press(Key.End);
            Assert.Equal(69, model.Index);
            Assert.True(model.IsLimited);
        }
        finally { window.Close(); }
    }
}
