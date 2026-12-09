using System;
using Avalonia.Markup.Xaml;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// A tooltip that names its key from the key map, so the key is written once (<see cref="KeyMap"/>):
/// <c>ToolTip.Tip="{controls:KeyTip 'Start a new verification', CreateSecondary}"</c> gives "Start a new verification (Ctrl+Shift+N)".
/// The second value is the name of a <see cref="KeyMap"/> entry; an unknown name fails when the view loads.
/// </summary>
public sealed class KeyTip : MarkupExtension
{
    public KeyTip()
    {
    }

    public KeyTip(string text, string key)
    {
        Text = text;
        Key = key;
    }

    /// <summary>What the control does, without the key.</summary>
    public string Text { get; set; } = "";

    /// <summary>The <see cref="KeyMap"/> entry's name, such as "Create".</summary>
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => KeyMap.Tip(Text, KeyMap.Named(Key));
}
