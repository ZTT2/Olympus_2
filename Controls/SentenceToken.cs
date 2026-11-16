using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace Olympus_2.Controls;

/// <summary>
/// One editable token of a <see cref="SentenceEditor"/> (the Simulation Notebook's set-up sentences, plan §3.0): its editor (a text box,
/// drop-down, check box or segmented choice bound to the shared Set-up view model) is the content; <see cref="Value"/> is what the
/// token reads as inside the sentence, so a screen reader hears the whole sentence with each value in place. Presentation only: it
/// holds no state of its own.
/// </summary>
public sealed class SentenceToken : ContentControl
{
    public static readonly StyledProperty<string?> KeyProperty =
        AvaloniaProperty.Register<SentenceToken, string?>(nameof(Key));

    public static readonly StyledProperty<string?> LabelProperty =
        AvaloniaProperty.Register<SentenceToken, string?>(nameof(Label));

    public static readonly StyledProperty<object?> ValueProperty =
        AvaloniaProperty.Register<SentenceToken, object?>(nameof(Value));

    public static readonly StyledProperty<string?> OnTextProperty =
        AvaloniaProperty.Register<SentenceToken, string?>(nameof(OnText));

    public static readonly StyledProperty<string?> OffTextProperty =
        AvaloniaProperty.Register<SentenceToken, string?>(nameof(OffText));

    public static readonly StyledProperty<string?> ErrorProperty =
        AvaloniaProperty.Register<SentenceToken, string?>(nameof(Error));

    /// <summary>The name its place in the sentence has: <c>{kv}</c> in <see cref="SentenceEditor.Sentence"/> is the token with Key "kv".</summary>
    public string? Key
    {
        get => GetValue(KeyProperty);
        set => SetValue(KeyProperty, value);
    }

    /// <summary>What the value is ("Tube voltage (kV)"): the start of the editor's accessible name.</summary>
    public string? Label
    {
        get => GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    /// <summary>The value as the sentence reads it (bound to the same view-model property as the editor); a bool reads as <see cref="OnText"/> or <see cref="OffText"/>.</summary>
    public object? Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>The words a true <see cref="Value"/> reads as ("on").</summary>
    public string? OnText
    {
        get => GetValue(OnTextProperty);
        set => SetValue(OnTextProperty, value);
    }

    /// <summary>The words a false <see cref="Value"/> reads as ("off").</summary>
    public string? OffText
    {
        get => GetValue(OffTextProperty);
        set => SetValue(OffTextProperty, value);
    }

    /// <summary>Why the typed value can't be used (a field's range, the kernel parser's error); the sentence shows it under itself.</summary>
    public string? Error
    {
        get => GetValue(ErrorProperty);
        set => SetValue(ErrorProperty, value);
    }

    /// <summary>The value's words inside the sentence.</summary>
    public string ValueText => Value switch
    {
        bool b => (b ? OnText : OffText) ?? b.ToString(CultureInfo.CurrentCulture),
        IFormattable f => f.ToString(null, CultureInfo.CurrentCulture),
        { } other => other.ToString() ?? string.Empty,
        null => string.Empty,
    };

    /// <summary>True when <see cref="Error"/> holds a message.</summary>
    public bool HasError => !string.IsNullOrWhiteSpace(Error);

    /// <summary>Raised when the value, its words, the label, the error or the editor change: the sentence reads itself again.</summary>
    internal event EventHandler? Changed;

    /// <summary>Raised when <see cref="Key"/> changes (markup may set it after the token joined the sentence): the sentence lays itself out again.</summary>
    internal event EventHandler? KeyChanged;

    // A ContentControl's look (the theme's template shows the content); the class adds only the token's properties.
    protected override Type StyleKeyOverride => typeof(ContentControl);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == KeyProperty) KeyChanged?.Invoke(this, EventArgs.Empty);
        else if (change.Property == ValueProperty || change.Property == OnTextProperty || change.Property == OffTextProperty
            || change.Property == LabelProperty || change.Property == ErrorProperty || change.Property == ContentProperty)
            Changed?.Invoke(this, EventArgs.Empty);
    }
}
