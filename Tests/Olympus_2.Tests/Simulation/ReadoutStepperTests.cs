using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Olympus_2.Controls;
using Olympus_2.ViewModels.Simulation;
using Window = Avalonia.Controls.Window;
using Olympus_2.Tests.TestSupport;

namespace Olympus_2.Tests.Simulation;

/// <summary>The Instrument console's readout stepper (step 6.12d, plan §3.10): keys, buttons, range, read-only, flyout and what a screen reader hears.</summary>
public class ReadoutStepperTests
{
    private static (Window Window, ReadoutStepper Stepper) Show(ReadoutStepper stepper)
    {
        var window = TestWindows.Show(stepper, 400, 300);
        stepper.Focus();
        Dispatcher.UIThread.RunJobs();
        return (window, stepper);
    }

    private static ReadoutStepper Kv(double value = 120) => new()
    {
        Label = "Tube voltage", Unit = "kV", Minimum = 70, Maximum = 150, SmallChange = 10, Value = value,
    };

    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Arrows_step_by_the_small_change_Page_keys_by_ten_and_Home_End_go_to_the_ends_within_the_range()
    {
        var (window, stepper) = Show(Kv());
        try
        {
            Assert.True(stepper.IsFocused);
            Press(window, Key.Up, PhysicalKey.ArrowUp);
            Assert.Equal(130, stepper.Value);
            Press(window, Key.Left, PhysicalKey.ArrowLeft);
            Press(window, Key.Down, PhysicalKey.ArrowDown);
            Assert.Equal(110, stepper.Value);
            Press(window, Key.Right, PhysicalKey.ArrowRight);
            Assert.Equal(120, stepper.Value);
            Press(window, Key.PageUp, PhysicalKey.PageUp);   // ×10 is 100 kV: kept to the maximum
            Assert.Equal(150, stepper.Value);
            Press(window, Key.Up, PhysicalKey.ArrowUp);
            Assert.Equal(150, stepper.Value);
            Press(window, Key.PageDown, PhysicalKey.PageDown);
            Assert.Equal(70, stepper.Value);
            Press(window, Key.End, PhysicalKey.End);
            Assert.Equal(150, stepper.Value);
            Press(window, Key.Home, PhysicalKey.Home);
            Assert.Equal(70, stepper.Value);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void The_step_button_tooltips_name_the_page_step_that_is_in_force()
    {
        var stepper = new ReadoutStepper { Label = "kV", Minimum = 70, Maximum = 150, SmallChange = 10, Value = 120 };
        var decrease = stepper.FindControl<Button>("DecreaseButton")!;
        Assert.Equal("Decrease kV (Down arrow; Page Down ×10)", ToolTip.GetTip(decrease));
        stepper.LargeChange = 50;
        Assert.Equal("Decrease kV (Down arrow; Page Down ×5)", ToolTip.GetTip(decrease));
        stepper.LargeChange = double.NaN;
        Assert.Equal("Decrease kV (Down arrow; Page Down ×10)", ToolTip.GetTip(decrease));
    }

    [AvaloniaFact]
    public void A_set_large_change_is_used_and_small_decimal_steps_do_not_drift()
    {
        var stepper = new ReadoutStepper { Minimum = 0.25, Maximum = 2, SmallChange = 0.05, Value = 0.25 };
        for (var i = 0; i < 3; i++) stepper.StepBy(stepper.SmallChange);
        Assert.Equal(0.4, stepper.Value);
        Assert.Equal("0.4", stepper.DisplayText.Replace(',', '.'));
        Assert.Equal(0.5, stepper.EffectiveLargeChange, 10);
        stepper.LargeChange = 0.25;
        Assert.Equal(0.25, stepper.EffectiveLargeChange);
    }

    [AvaloniaFact]
    public void The_buttons_step_the_value_and_are_named_but_take_no_Tab_stop()
    {
        var (window, stepper) = Show(Kv());
        try
        {
            var increase = stepper.FindControl<Button>("IncreaseButton")!;
            var decrease = stepper.FindControl<Button>("DecreaseButton")!;
            Assert.False(increase.IsTabStop || decrease.IsTabStop);
            Assert.Equal("Increase Tube voltage", AutomationProperties.GetName(increase));
            Assert.Equal("Decrease Tube voltage", AutomationProperties.GetName(decrease));
            increase.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(130, stepper.Value);
            decrease.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            decrease.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(110, stepper.Value);
            Assert.Null(increase.Command);   // a presentation control: no command of the study screen
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Its_accessible_name_carries_the_label_value_unit_and_detail_and_follows_the_value()
    {
        var (window, stepper) = Show(Kv());
        try
        {
            Assert.Equal("Tube voltage: 120 kV", AutomationProperties.GetName(stepper));
            stepper.StepBy(10);
            Assert.Equal("Tube voltage: 130 kV", AutomationProperties.GetName(stepper));
            stepper.Unit = null;
            stepper.Label = "Kernel";
            stepper.ValueText = "Br40f";
            stepper.Detail = "Br40f · body, regular, index 40";
            Assert.Equal("Kernel: Br40f, Br40f · body, regular, index 40", AutomationProperties.GetName(stepper));
            Assert.True(stepper.FindControl<TextBlock>("DetailBlock")!.IsVisible);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_screen_reader_sees_a_spinner_with_its_range_and_steps()
    {
        var (window, stepper) = Show(Kv());
        try
        {
            var peer = ControlAutomationPeer.CreatePeerForElement(stepper);
            Assert.Equal(AutomationControlType.Spinner, peer.GetAutomationControlType());
            var range = Assert.IsAssignableFrom<IRangeValueProvider>(peer);
            Assert.Equal((70.0, 150.0, 120.0, 10.0, 100.0), (range.Minimum, range.Maximum, range.Value, range.SmallChange, range.LargeChange));
            Assert.False(range.IsReadOnly);
            range.SetValue(200);
            Assert.Equal(150, stepper.Value);
            stepper.IsReadOnly = true;
            Assert.True(range.IsReadOnly);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Read_only_hides_the_buttons_and_ignores_the_keys_but_keeps_the_readout()
    {
        var stepper = Kv();
        stepper.IsReadOnly = true;
        var (window, _) = Show(stepper);
        try
        {
            Assert.False(stepper.FindControl<StackPanel>("StepButtons")!.IsVisible);
            Press(window, Key.Up, PhysicalKey.ArrowUp);
            Press(window, Key.End, PhysicalKey.End);
            Assert.Equal(120, stepper.Value);
            Assert.False(stepper.StepBy(10));
            Assert.Equal("120", stepper.FindControl<TextBlock>("ReadoutValue")!.Text);
            Assert.True(stepper.IsFocused);   // still reachable by the keyboard and a screen reader
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void A_value_that_is_not_a_number_shows_a_dash_and_steps_from_the_minimum()
    {
        var stepper = Kv(double.NaN);
        Assert.Equal(ReadoutStepper.NoValueText, stepper.DisplayText);
        Assert.True(stepper.StepBy(10));
        Assert.Equal(80, stepper.Value);
    }

    [AvaloniaFact]
    public void Enter_opens_the_readout_flyout_and_the_readout_becomes_a_button()
    {
        var flyout = new Flyout { Content = new TextBlock { Text = "picker" } };
        var stepper = Kv();
        stepper.ReadoutFlyout = flyout;
        var (window, _) = Show(stepper);
        try
        {
            var button = stepper.FindControl<Button>("ReadoutButton")!;
            Assert.True(button.IsVisible);
            Assert.False(stepper.FindControl<StackPanel>("ReadoutPlain")!.IsVisible);
            Assert.Same(flyout, button.Flyout);
            Press(window, Key.Enter, PhysicalKey.Enter);
            Assert.True(flyout.IsOpen);
            flyout.Hide();
            Dispatcher.UIThread.RunJobs();
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Bound_to_a_set_up_field_it_writes_the_fields_own_text_with_no_copy()
    {
        var field = new UnitNumberField("Tube voltage", "kV", "hint", 70, 140, 120);
        var stepper = new ReadoutStepper { SmallChange = 10, Minimum = field.Min, Maximum = field.Max };
        stepper.Bind(ReadoutStepper.ValueProperty, new Binding(nameof(UnitNumberField.Text)) { Source = field, Converter = ReadoutStepper.NumberText });
        Assert.Equal(120, stepper.Value);
        stepper.StepBy(10);
        Assert.Equal("130", field.Text);
        field.Text = "80.5";
        Assert.Equal(80.5, stepper.Value);
        field.Text = "abc";
        Assert.True(double.IsNaN(stepper.Value));
        Assert.Equal(ReadoutStepper.NoValueText, stepper.DisplayText);
    }
}
