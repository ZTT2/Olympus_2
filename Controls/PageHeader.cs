using Avalonia.Input;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// The desktop app's page header: the shared one (<see cref="Olympus.Look.PageHeader"/>, with its look in <c>Olympus.Look</c>), and the keys
/// of the <see cref="KeyMap"/> in its Refresh entry and its Primary button's tooltip.
/// </summary>
public class PageHeader : Olympus.Look.PageHeader
{
    public PageHeader() => RefreshGesture = KeyGesture.Parse(KeyMap.Refresh.Keys[0]);

    /// <summary>An unknown <see cref="KeyMap"/> name throws.</summary>
    protected override string TipWithKey(string text, string key) => KeyMap.Tip(text, KeyMap.Named(key));
}
