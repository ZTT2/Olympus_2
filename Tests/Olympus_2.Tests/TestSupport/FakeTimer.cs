using Olympus_2.ViewModels;

namespace Olympus_2.Tests.TestSupport;

/// <summary>A draft timer that never ticks by itself: a test calls <see cref="Fire"/>.</summary>
internal sealed class FakeTimer : IDraftTimer
{
    public event Action? Tick;
    public bool Running;
    public TimeSpan? Interval;

    public void Start(TimeSpan interval)
    {
        Running = true;
        Interval = interval;
    }

    public void Stop() => Running = false;

    public void Fire() => Tick?.Invoke();
}
