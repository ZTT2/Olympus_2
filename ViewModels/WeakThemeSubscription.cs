using System;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>
///     Calls <c>onChanged</c> on the target whenever the colour theme changes, without keeping the target alive.
///     <see cref="ThemeService.Changed"/> is static, so a strong subscription would keep every editor that was ever
///     opened. When the target has been collected the subscription removes itself at the next change.
///     Brush getters on view models read the theme when a binding evaluates them, so a view model that exposes them
///     re-raises their change on a theme change through this.
/// </summary>
public sealed class WeakThemeSubscription<T> : IDisposable where T : class
{
    private readonly WeakReference<T> _target;
    private readonly Action<T> _onChanged;

    public WeakThemeSubscription(T target, Action<T> onChanged)
    {
        _target = new WeakReference<T>(target);
        _onChanged = onChanged;
        ThemeService.Changed += Handle;
    }

    /// <summary>Stops listening (a view model with a close hook calls this).</summary>
    public void Dispose() => ThemeService.Changed -= Handle;

    private void Handle()
    {
        if (_target.TryGetTarget(out var target)) _onChanged(target);
        else Dispose();
    }
}
