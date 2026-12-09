using System;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Olympus_2.Controls;

/// <summary>
/// Page banner (feedback kit, FND-05 / standard S7): one line about the page as a whole, in a tone, with at most one action.
/// For page-level problems and notices ("3 saved barriers need a lead-equivalent review · Show them", a failed load ·
/// Retry, a read-only version · New draft); an error about one field or card goes next to it instead.
/// <para>Write <c>&lt;controls:Banner Tone="Warn" Text="{Binding Notice}" ActionText="Show them" ActionCommand="{Binding
/// ShowCommand}" /&gt;</c> at the top of the page body. The banner shows only while <see cref="Text"/> has words, and
/// takes no room otherwise, so bind Text to a property that is null when there is nothing to say. Tones: Info, Warn, Bad,
/// Ok (the status pill's tones, S5); each has its icon. The look is in <c>Controls/Feedback.axaml</c>.</para>
/// </summary>
public class Banner : TemplatedControl
{
    public const string Info = "Info";
    public const string Warn = "Warn";
    public const string Bad = "Bad";
    public const string Ok = "Ok";

    public static readonly StyledProperty<string?> ToneProperty =
        AvaloniaProperty.Register<Banner, string?>(nameof(Tone), Info);

    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<Banner, string?>(nameof(Text));

    public static readonly StyledProperty<string?> ActionTextProperty =
        AvaloniaProperty.Register<Banner, string?>(nameof(ActionText));

    public static readonly StyledProperty<ICommand?> ActionCommandProperty =
        AvaloniaProperty.Register<Banner, ICommand?>(nameof(ActionCommand));

    public static readonly StyledProperty<object?> ActionCommandParameterProperty =
        AvaloniaProperty.Register<Banner, object?>(nameof(ActionCommandParameter));

    public Banner()
    {
        UpdateTone();
    }

    /// <summary>Info (default), Warn, Bad or Ok; an unknown word draws as Info.</summary>
    public string? Tone { get => GetValue(ToneProperty); set => SetValue(ToneProperty, value); }

    /// <summary>The sentence; the banner is hidden while it is empty.</summary>
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <summary>The label of the one action button; no button without it (or without <see cref="ActionCommand"/>).</summary>
    public string? ActionText { get => GetValue(ActionTextProperty); set => SetValue(ActionTextProperty, value); }

    public ICommand? ActionCommand { get => GetValue(ActionCommandProperty); set => SetValue(ActionCommandProperty, value); }

    public object? ActionCommandParameter
    {
        get => GetValue(ActionCommandParameterProperty);
        set => SetValue(ActionCommandParameterProperty, value);
    }

    /// <summary>The tone that is drawn: <see cref="Tone"/> when it is one of the four, else Info.</summary>
    public static string ToneOf(string? tone) => tone switch
    {
        _ when string.Equals(tone, Warn, StringComparison.OrdinalIgnoreCase) => Warn,
        _ when string.Equals(tone, Bad, StringComparison.OrdinalIgnoreCase) => Bad,
        _ when string.Equals(tone, Ok, StringComparison.OrdinalIgnoreCase) => Ok,
        _ => Info
    };

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ToneProperty) UpdateTone();
    }

    private void UpdateTone()
    {
        var tone = ToneOf(Tone);
        PseudoClasses.Set(":info", tone == Info);
        PseudoClasses.Set(":warn", tone == Warn);
        PseudoClasses.Set(":bad", tone == Bad);
        PseudoClasses.Set(":ok", tone == Ok);
    }
}
