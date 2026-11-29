using System;
using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;

namespace Olympus_2.Controls;

/// <summary>
/// A labelled spin control of the Instrument console (plan §3.0, §3.10): a set-up value as a large readout with − and +, bound to the
/// shared Set-up view model (it holds no state of its own). Arrows step by <see cref="SmallChange"/>, Page Up/Down by
/// <see cref="LargeChange"/> (×10 unless set), Home/End go to the ends; Enter or Space opens <see cref="ReadoutFlyout"/> when there is
/// one. Its accessible name carries the value ("Tube voltage: 120 kV"); screen readers see it as a spinner with a range.
/// </summary>
public sealed partial class ReadoutStepper : UserControl
{
    public static readonly StyledProperty<string?> LabelProperty = AvaloniaProperty.Register<ReadoutStepper, string?>(nameof(Label));

    public static readonly StyledProperty<string?> UnitProperty = AvaloniaProperty.Register<ReadoutStepper, string?>(nameof(Unit));

    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<ReadoutStepper, double>(nameof(Value), double.NaN, defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<ReadoutStepper, double>(nameof(Minimum));

    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<ReadoutStepper, double>(nameof(Maximum), 1);

    public static readonly StyledProperty<double> SmallChangeProperty = AvaloniaProperty.Register<ReadoutStepper, double>(nameof(SmallChange), 1);

    public static readonly StyledProperty<double> LargeChangeProperty =
        AvaloniaProperty.Register<ReadoutStepper, double>(nameof(LargeChange), double.NaN);

    public static readonly StyledProperty<string?> ValueTextProperty = AvaloniaProperty.Register<ReadoutStepper, string?>(nameof(ValueText));

    public static readonly StyledProperty<string?> DetailProperty = AvaloniaProperty.Register<ReadoutStepper, string?>(nameof(Detail));

    public static readonly StyledProperty<bool> IsReadOnlyProperty = AvaloniaProperty.Register<ReadoutStepper, bool>(nameof(IsReadOnly));

    public static readonly StyledProperty<bool> ShowsStepButtonsProperty =
        AvaloniaProperty.Register<ReadoutStepper, bool>(nameof(ShowsStepButtons), true);

    public static readonly StyledProperty<FlyoutBase?> ReadoutFlyoutProperty =
        AvaloniaProperty.Register<ReadoutStepper, FlyoutBase?>(nameof(ReadoutFlyout));

    /// <summary>Page Up/Down step this many small steps when <see cref="LargeChange"/> is not set (plan §3.10: "step ×10").</summary>
    public const double DefaultLargeChangeFactor = 10;

    /// <summary>Decimals a stepped value is rounded to, so repeated 0.05 steps never show 0.30000000000000004.</summary>
    private const int RoundingDigits = 6;

    /// <summary>The readout of a value that is not a number (the set-up's text field holds something else).</summary>
    public const string NoValueText = "—";

    public ReadoutStepper()
    {
        InitializeComponent();
        DecreaseButton.Click += (_, _) => StepBy(-SmallChange);
        IncreaseButton.Click += (_, _) => StepBy(SmallChange);
        Refresh();
    }

    /// <summary>The value's name, shown above the readout ("Tube voltage").</summary>
    public string? Label { get => GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    /// <summary>The unit after the readout ("kV"); empty for none.</summary>
    public string? Unit { get => GetValue(UnitProperty); set => SetValue(UnitProperty, value); }

    /// <summary>The value (two-way); NaN when the bound text is not a number.</summary>
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }

    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>One arrow key or one click of − or +.</summary>
    public double SmallChange { get => GetValue(SmallChangeProperty); set => SetValue(SmallChangeProperty, value); }

    /// <summary>One Page Up or Page Down; NaN (the default) means <see cref="DefaultLargeChangeFactor"/> small steps.</summary>
    public double LargeChange { get => GetValue(LargeChangeProperty); set => SetValue(LargeChangeProperty, value); }

    /// <summary>The step Page Up and Page Down take.</summary>
    public double EffectiveLargeChange => double.IsNaN(LargeChange) ? SmallChange * DefaultLargeChangeFactor : LargeChange;

    /// <summary>The readout's text in place of the formatted value ("Br40f"); null shows the value.</summary>
    public string? ValueText { get => GetValue(ValueTextProperty); set => SetValue(ValueTextProperty, value); }

    /// <summary>A muted line under the readout ("index 40"); also read out after the value.</summary>
    public string? Detail { get => GetValue(DetailProperty); set => SetValue(DetailProperty, value); }

    /// <summary>The value can't change (a set-up that is not a Draft): the buttons hide and the keys do nothing but open the flyout.</summary>
    public bool IsReadOnly { get => GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }

    /// <summary>False when the value can't be stepped at all here (a generic kernel has no index): only the readout shows.</summary>
    public bool ShowsStepButtons { get => GetValue(ShowsStepButtonsProperty); set => SetValue(ShowsStepButtonsProperty, value); }

    /// <summary>A flyout the readout opens (a click, Enter or Space); null: the readout is plain text.</summary>
    public FlyoutBase? ReadoutFlyout { get => GetValue(ReadoutFlyoutProperty); set => SetValue(ReadoutFlyoutProperty, value); }

    /// <summary>True when the keys and buttons change the value.</summary>
    public bool CanStep => !IsReadOnly && ShowsStepButtons;

    /// <summary>The readout as shown: <see cref="ValueText"/>, else the value ("120", "0.5"), else "—".</summary>
    public string DisplayText => ValueText ?? (double.IsNaN(Value) ? NoValueText : Value.ToString("0.###", CultureInfo.CurrentCulture));

    /// <summary>What a screen reader hears: "Tube voltage: 120 kV", with the detail after a comma ("Kernel: Br40f, index 40").</summary>
    public string AccessibleText
    {
        get
        {
            var value = string.IsNullOrEmpty(Unit) ? DisplayText : $"{DisplayText} {Unit}";
            var text = string.IsNullOrEmpty(Label) ? value : $"{Label}: {value}";
            return string.IsNullOrEmpty(Detail) ? text : $"{text}, {Detail}";
        }
    }

    /// <summary>
    /// Steps the value by <paramref name="delta"/>, rounded and kept within <see cref="Minimum"/>–<see cref="Maximum"/>; a value that
    /// is not a number steps from the minimum. Does nothing when the stepper is read-only. True when the value changed.
    /// </summary>
    public bool StepBy(double delta)
    {
        if (!CanStep) return false;
        var start = double.IsNaN(Value) ? Minimum : Value;
        var next = Math.Round(start + delta, RoundingDigits);
        next = Math.Max(Minimum, Math.Min(Maximum, next));
        if (next.Equals(Value)) return false;
        Value = next;
        return true;
    }

    /// <summary>Goes to an end of the range (Home, End).</summary>
    private void GoTo(double end)
    {
        if (CanStep && !end.Equals(Value)) Value = end;
    }

    /// <summary>Opens the readout's flyout (Enter, Space); true when there is one.</summary>
    public bool OpenFlyout()
    {
        if (ReadoutFlyout is null) return false;
        ReadoutFlyout.ShowAt(ReadoutButton);
        return true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None) return;
        // A read-only stepper changes nothing, so it leaves the movement keys to its parent (the console scrolls with them), A03-14.
        if (IsReadOnly && e.Key is Key.Up or Key.Down or Key.Left or Key.Right or Key.PageUp or Key.PageDown or Key.Home or Key.End) return;
        switch (e.Key)
        {
            case Key.Up or Key.Right: StepBy(SmallChange); break;
            case Key.Down or Key.Left: StepBy(-SmallChange); break;
            case Key.PageUp: StepBy(EffectiveLargeChange); break;
            case Key.PageDown: StepBy(-EffectiveLargeChange); break;
            case Key.Home: GoTo(Minimum); break;
            case Key.End: GoTo(Maximum); break;
            case Key.Enter or Key.Space:
                if (!OpenFlyout()) return;
                break;
            default: return;
        }
        // A key the stepper owns stops here, so the console's scroll viewer (or the viewer) never sees it.
        e.Handled = true;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ReadoutFlyoutProperty) ReadoutButton.Flyout = ReadoutFlyout;
        if (change.Property == LabelProperty || change.Property == UnitProperty || change.Property == ValueProperty
            || change.Property == ValueTextProperty || change.Property == DetailProperty || change.Property == IsReadOnlyProperty
            || change.Property == ShowsStepButtonsProperty || change.Property == ReadoutFlyoutProperty
            || change.Property == SmallChangeProperty || change.Property == LargeChangeProperty)
            Refresh();
        if (change.Property == ValueProperty && ControlAutomationPeer.FromElement(this) is ReadoutStepperAutomationPeer peer)
            peer.RaiseValueChanged(change.GetOldValue<double>(), change.GetNewValue<double>());
    }

    private void Refresh()
    {
        LabelBlock.Text = Label;
        ReadoutValue.Text = ButtonValue.Text = DisplayText;
        ReadoutUnit.Text = ButtonUnit.Text = Unit;
        DetailBlock.Text = Detail;
        DetailBlock.IsVisible = !string.IsNullOrEmpty(Detail);
        var hasFlyout = ReadoutFlyout is not null;
        ReadoutPlain.IsVisible = !hasFlyout;
        ReadoutButton.IsVisible = hasFlyout;
        StepButtons.IsVisible = CanStep;
        var label = string.IsNullOrEmpty(Label) ? "the value" : Label;
        AutomationProperties.SetName(DecreaseButton, $"Decrease {label}");
        AutomationProperties.SetName(IncreaseButton, $"Increase {label}");
        var pageFactor = SmallChange > 0 && !double.IsNaN(EffectiveLargeChange)
            ? (EffectiveLargeChange / SmallChange).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
            : DefaultLargeChangeFactor.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        ToolTip.SetTip(DecreaseButton, $"Decrease {label} (Down arrow; Page Down ×{pageFactor})");
        ToolTip.SetTip(IncreaseButton, $"Increase {label} (Up arrow; Page Up ×{pageFactor})");
        AutomationProperties.SetName(ReadoutButton, AccessibleText);
        AutomationProperties.SetName(this, AccessibleText);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ReadoutStepperAutomationPeer(this);

    /// <summary>
    /// Binds <see cref="Value"/> to a set-up number field's text (<c>UnitNumberField.Text</c>, invariant culture as the field reads it):
    /// text → number (NaN when it is not one), number → text ("0.###").
    /// </summary>
    public static IValueConverter NumberText { get; } = new FuncValueConverter<string?, double>(
        text => double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : double.NaN,
        value => double.IsFinite(value) ? value.ToString("0.###", CultureInfo.InvariantCulture) : null);
}

/// <summary>The readout stepper as a screen reader sees it: a spinner with a range, read-only when the stepper is.</summary>
internal sealed class ReadoutStepperAutomationPeer(ReadoutStepper owner) : ControlAutomationPeer(owner), IRangeValueProvider
{
    private ReadoutStepper Stepper => (ReadoutStepper)Owner;

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Spinner;

    public bool IsReadOnly => !Stepper.CanStep;
    public double Minimum => Stepper.Minimum;
    public double Maximum => Stepper.Maximum;
    public double Value => Stepper.Value;
    public double LargeChange => Stepper.EffectiveLargeChange;
    public double SmallChange => Stepper.SmallChange;

    public void SetValue(double value)
    {
        if (!Stepper.CanStep) return;
        Stepper.Value = Math.Max(Stepper.Minimum, Math.Min(Stepper.Maximum, value));
    }

    internal void RaiseValueChanged(double oldValue, double newValue) =>
        RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, oldValue, newValue);
}
