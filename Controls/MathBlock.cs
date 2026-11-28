using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Olympus_2.Models.Testing.Suites.Formulas;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
/// Shows a formula typeset as maths (formula guide §3). <see cref="Formula"/> is the formula source;
/// a formula that does not parse is shown as its raw text in the error colour. Colours come from the
/// Formula*Color theme brushes (Styles/Theme.axaml), or <see cref="MathPalette.Print"/> when
/// <see cref="UseColors"/> is false. Measuring and rendering never throw.
/// </summary>
public sealed class MathBlock : Control
{
    /// <summary>The formula source (Typst-like formula language).</summary>
    public static readonly StyledProperty<string?> FormulaProperty =
        AvaloniaProperty.Register<MathBlock, string?>(nameof(Formula));

    /// <summary>Supplies references' Symbol fields and, for shown work, their values.</summary>
    public static readonly StyledProperty<IFormulaSymbols?> SymbolsProperty =
        AvaloniaProperty.Register<MathBlock, IFormulaSymbols?>(nameof(Symbols));

    /// <summary>True to show references' values in place of their symbols (shown work).</summary>
    public static readonly StyledProperty<bool> SubstituteValuesProperty =
        AvaloniaProperty.Register<MathBlock, bool>(nameof(SubstituteValues));

    public static readonly StyledProperty<double> FontSizeProperty =
        AvaloniaProperty.Register<MathBlock, double>(nameof(FontSize), 14);

    /// <summary>False draws everything in the print palette (black, errors in red).</summary>
    public static readonly StyledProperty<bool> UseColorsProperty =
        AvaloniaProperty.Register<MathBlock, bool>(nameof(UseColors), true);

    private MathNode? _layout;

    static MathBlock()
    {
        AffectsMeasure<MathBlock>(FormulaProperty, SymbolsProperty, SubstituteValuesProperty, FontSizeProperty);
        AffectsRender<MathBlock>(FormulaProperty, SymbolsProperty, SubstituteValuesProperty, FontSizeProperty,
            UseColorsProperty);
    }

    public MathBlock()
    {
        // Redraw in the other palette when the app switches between dark and light.
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
        _themeChanged = InvalidateVisual;   // also when a theme keeps the variant (Dark to Nord Dark), see ThemeService.Changed
    }

    private readonly Action _themeChanged;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.Changed += _themeChanged;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeService.Changed -= _themeChanged;
    }

    public string? Formula
    {
        get => GetValue(FormulaProperty);
        set => SetValue(FormulaProperty, value);
    }

    public IFormulaSymbols? Symbols
    {
        get => GetValue(SymbolsProperty);
        set => SetValue(SymbolsProperty, value);
    }

    public bool SubstituteValues
    {
        get => GetValue(SubstituteValuesProperty);
        set => SetValue(SubstituteValuesProperty, value);
    }

    public double FontSize
    {
        get => GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    public bool UseColors
    {
        get => GetValue(UseColorsProperty);
        set => SetValue(UseColorsProperty, value);
    }

    /// <summary>The typeset tree being shown (rebuilt after Formula, Symbols or SubstituteValues change).</summary>
    internal MathNode RenderedNode =>
        _layout ??= FormulaTypesetter.TypesetOrRaw(Formula ?? string.Empty, Symbols, SubstituteValues);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == FormulaProperty || change.Property == SymbolsProperty
            || change.Property == SubstituteValuesProperty)
            _layout = null;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        try
        {
            return MathRenderer.Measure(RenderedNode, FontSize);
        }
        catch (Exception)
        {
            return new Size(0, 0);
        }
    }

    public override void Render(DrawingContext context)
    {
        var palette = Palette();
        try
        {
            MathRenderer.Draw(context, RenderedNode, new Point(0, 0), FontSize, palette);
        }
        catch (Exception)
        {
            DrawRaw(context, palette);
        }
    }

    // The raw formula in the error colour: the fallback when drawing the typeset tree fails.
    private void DrawRaw(DrawingContext context, MathPalette palette)
    {
        try
        {
            var size = double.IsNaN(FontSize) || FontSize <= 0 ? 14 : FontSize;
            var text = new FormattedText(Formula ?? string.Empty, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(FontFamily.Default), size, palette.Error);
            context.DrawText(text, new Point(1, 1));
        }
        catch (Exception)
        {
            // Nothing more can be shown; never let a formula take the page down.
        }
    }

    private MathPalette Palette()
    {
        var print = MathPalette.Print;
        if (!UseColors) return print;
        return new MathPalette
        {
            Foreground = FindBrush("ForegroundColor", print.Foreground),
            Input = FindBrush("FormulaInputColor", print.Input),
            Test = FindBrush("FormulaTestColor", print.Test),
            Unit = FindBrush("FormulaUnitColor", print.Unit),
            Const = FindBrush("FormulaConstantColor", print.Const),
            Error = FindBrush("FormulaErrorColor", print.Error),
        };
    }

    private IBrush FindBrush(string key, IBrush fallback) =>
        this.TryFindResource(key, ActualThemeVariant, out var value) && value is IBrush brush ? brush : fallback;
}
