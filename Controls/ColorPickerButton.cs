using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// Compact colour selector: a swatch button that opens a small popup with basic colours, a
/// "Default" reset, and a text box accepting hex (#3E63DD), rgb(62, 99, 221) or hsl(226, 70%, 55%).
/// <see cref="Color"/> is the stored text (normalised to hex) or null for the default colour.
/// </summary>
public class ColorPickerButton : UserControl
{
    public static readonly StyledProperty<string?> ColorProperty =
        AvaloniaProperty.Register<ColorPickerButton, string?>(nameof(Color), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<string> DefaultLabelProperty =
        AvaloniaProperty.Register<ColorPickerButton, string>(nameof(DefaultLabel), "Default");

    /// <summary>Basic colours, chosen to read on both the dark editor canvas and white printouts.</summary>
    public static readonly (string Name, string Hex)[] BasicColors =
    {
        ("Red", "#E5484D"), ("Orange", "#F76B15"), ("Amber", "#FFB224"), ("Yellow", "#F5D90A"),
        ("Lime", "#99D52A"), ("Green", "#30A46C"), ("Teal", "#12A594"), ("Cyan", "#05A2C2"),
        ("Blue", "#0090FF"), ("Indigo", "#3E63DD"), ("Violet", "#6E56CF"), ("Purple", "#AB4ABA"),
        ("Pink", "#D6409F"), ("Brown", "#A07653"), ("Slate", "#6F6E77"), ("Silver", "#B9BBC6"),
        ("White", "#FFFFFF"), ("Black", "#111113")
    };

    private readonly Border _swatch;
    private readonly TextBlock _label;
    private readonly Border _previewSwatch;
    private readonly TextBox _entry;
    private readonly TextBlock _hex;
    private readonly TextBlock _rgb;
    private readonly TextBlock _hsl;
    private readonly TextBlock _error;
    private readonly Flyout _flyout;

    public ColorPickerButton()
    {
        _swatch = new Border
        {
            Width = 16, Height = 16, CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Avalonia.Media.Color.Parse("#55FFFFFF"))
        };
        _label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };

        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 4),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8,
                Children = { _swatch, _label }
            }
        };
        button.Classes.Add("Outline");
        ToolTip.SetTip(button, "Choose a colour");

        // ---- popup content
        var grid = new UniformGrid { Columns = 6, Margin = new Thickness(0, 0, 0, 4) };
        foreach (var (name, hex) in BasicColors)
        {
            // Plain Borders rather than Buttons: button themes add internal padding that collapses a
            // small swatch to a sliver.
            var idle = new SolidColorBrush(Avalonia.Media.Color.Parse("#40808080"));
            var hover = new SolidColorBrush(Avalonia.Media.Color.Parse("#FFF2F2F2"));
            var b = new Border
            {
                Width = 26, Height = 26, Margin = new Thickness(3),
                Focusable = true, IsTabStop = true,
                CornerRadius = new CornerRadius(5),
                Background = new SolidColorBrush(Avalonia.Media.Color.Parse(hex)),
                BorderThickness = new Thickness(2),
                BorderBrush = idle,
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            ToolTip.SetTip(b, $"{name}  {hex}");
            AutomationProperties.SetName(b, $"{name} {hex}");
            b.PointerEntered += (_, _) => b.BorderBrush = hover;
            b.PointerExited += (_, _) => b.BorderBrush = b.IsFocused ? hover : idle;
            b.GotFocus += (_, _) => b.BorderBrush = hover;       // the focus ring is the hover edge
            b.LostFocus += (_, _) => b.BorderBrush = idle;
            b.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Space)) return;
                Choose(hex);
                e.Handled = true;
            };
            b.PointerReleased += (_, e) =>
            {
                if (e.InitialPressMouseButton == MouseButton.Left)
                    Choose(hex);
            };
            grid.Children.Add(b);
        }

        var reset = new Button { Content = "Default", HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(8, 4) };
        reset.Classes.Add("Outline");
        reset.Click += (_, _) =>
        {
            Color = null;
            _flyout?.Hide();
        };

        _previewSwatch = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Avalonia.Media.Color.Parse("#55FFFFFF"))
        };
        _entry = new TextBox
        {
            PlaceholderText = "#3E63DD · rgb(62,99,221) · hsl(226,70%,55%)",
            FontSize = 12, MinWidth = 200
        };
        _entry.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Apply();
                e.Handled = true;
            }
        };
        _entry.TextChanged += (_, _) => Preview();

        var apply = new Button { Content = "Apply", Padding = new Thickness(10, 4) };
        apply.Click += (_, _) => Apply();

        var entryRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 6 };
        entryRow.Children.Add(_previewSwatch);
        Grid.SetColumn(_entry, 1);
        entryRow.Children.Add(_entry);
        Grid.SetColumn(apply, 2);
        entryRow.Children.Add(apply);

        _error = new TextBlock { FontSize = 11, Foreground = Brushes.IndianRed, IsVisible = false, TextWrapping = TextWrapping.Wrap };
        _error.Bind(TextBlock.ForegroundProperty, _error.GetResourceObservable("ErrorForegroundColor"));   // follows the theme; IndianRed until it resolves
        _hex = Readout();
        _rgb = Readout();
        _hsl = Readout();

        var panel = new StackPanel
        {
            Spacing = 8, Width = 268, Margin = new Thickness(4),
            Children =
            {
                new TextBlock { Text = "Basic colours", FontSize = 11, Opacity = 0.7 },
                grid,
                reset,
                new TextBlock { Text = "Custom (hex, rgb or hsl)", FontSize = 11, Opacity = 0.7 },
                entryRow,
                _error,
                new StackPanel { Spacing = 2, Children = { _hex, _rgb, _hsl } }
            }
        };

        _flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedLeft };
        _flyout.Opened += (_, _) =>
        {
            _entry.Text = Color ?? string.Empty;
            Preview();
        };
        button.Flyout = _flyout;

        Content = button;
        UpdateSwatch();
    }

    public string? Color
    {
        get => GetValue(ColorProperty);
        set => SetValue(ColorProperty, value);
    }

    public string DefaultLabel
    {
        get => GetValue(DefaultLabelProperty);
        set => SetValue(DefaultLabelProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ColorProperty || change.Property == DefaultLabelProperty)
            UpdateSwatch();
    }

    private static TextBlock Readout() => new() { FontSize = 11, Opacity = 0.75, FontFamily = new FontFamily(AppFonts.MonoFamilyNames) };

    private void Choose(string hex)
    {
        Color = hex;
        _flyout.Hide();
    }

    private void Apply()
    {
        if (string.IsNullOrWhiteSpace(_entry.Text))
        {
            Color = null;
            _flyout.Hide();
            return;
        }

        if (ColorParser.TryParse(_entry.Text, out var c))
        {
            Choose(ColorParser.ToHex(c));
            return;
        }

        _error.Text = "Not a colour. Try #3E63DD, rgb(62, 99, 221) or hsl(226, 70%, 55%).";
        _error.IsVisible = true;
    }

    private void Preview()
    {
        _error.IsVisible = false;
        var text = string.IsNullOrWhiteSpace(_entry.Text) ? Color : _entry.Text;
        if (ColorParser.TryParse(text, out var c))
        {
            _previewSwatch.Background = new SolidColorBrush(c);
            _hex.Text = "HEX  " + ColorParser.ToHex(c);
            _rgb.Text = "RGB  " + ColorParser.ToRgb(c);
            _hsl.Text = "HSL  " + ColorParser.ToHsl(c);
        }
        else
        {
            _previewSwatch.Background = Brushes.Transparent;
            _hex.Text = "HEX  —";
            _rgb.Text = "RGB  —";
            _hsl.Text = "HSL  —";
        }
    }

    private void UpdateSwatch()
    {
        if (ColorParser.TryParse(Color, out var c))
        {
            _swatch.Background = new SolidColorBrush(c);
            _label.Text = ColorParser.ToHex(c);
        }
        else
        {
            // Diagonal "no colour" look for the default.
            _swatch.Background = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Colors.Transparent, 0.44),
                    new GradientStop(Avalonia.Media.Color.Parse("#AAFFFFFF"), 0.46),
                    new GradientStop(Avalonia.Media.Color.Parse("#AAFFFFFF"), 0.54),
                    new GradientStop(Colors.Transparent, 0.56)
                }
            };
            _label.Text = DefaultLabel;
        }
    }
}
