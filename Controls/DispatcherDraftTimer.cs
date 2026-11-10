using System;
using Avalonia.Threading;
using Olympus_2.ViewModels;

namespace Olympus_2.Controls;

/// <summary>
/// The timer a draft editor autosaves on in the running app: an <see cref="IDraftTimer"/> backed by a UI-thread
/// <see cref="DispatcherTimer"/>, so a tick may touch the view models directly.
/// </summary>
public sealed class DispatcherDraftTimer : IDraftTimer
{
    private readonly DispatcherTimer _timer = new();

    /// <summary>Creates a stopped timer.</summary>
    public DispatcherDraftTimer() => _timer.Tick += (_, _) => Tick?.Invoke();

    /// <inheritdoc />
    public event Action? Tick;

    /// <inheritdoc />
    public void Start(TimeSpan interval)
    {
        _timer.Stop();
        _timer.Interval = interval;
        _timer.Start();
    }

    /// <inheritdoc />
    public void Stop() => _timer.Stop();
}
