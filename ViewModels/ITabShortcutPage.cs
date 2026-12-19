namespace Olympus_2.ViewModels;

/// <summary>A page whose tabs can be selected with Cmd/Ctrl+1 to Cmd/Ctrl+9 (<see cref="KeyMap.Tabs"/>).</summary>
public interface ITabShortcutPage
{
    /// <summary>Selects the zero-based tab at <paramref name="index"/>; returns false if out of range or unavailable.</summary>
    bool SelectTab(int index);
}
