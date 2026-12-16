namespace Olympus_2.Controls;

/// <summary>
/// A control with a use of its own for Ctrl+Space (completion in a formula box, voice entry in the testing dialog, ticking a board
/// card). While the keyboard is in it, the command bar leaves the key to it; Ctrl+Shift+P opens the command bar there.
/// </summary>
public interface IKeepsCtrlSpace
{
    /// <summary>True when Ctrl+Space pressed on <paramref name="source"/> (the focused element) is this control's now.</summary>
    bool KeepsCtrlSpace(object? source);
}
