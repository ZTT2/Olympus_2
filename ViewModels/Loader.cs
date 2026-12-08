using System;
using System.Threading.Tasks;

namespace Olympus_2.ViewModels;

/// <summary>
/// Where a view model's work runs. Page reads stay on the UI thread (<see cref="RunInline"/> is true and the app
/// leaves it so: reads take tens of milliseconds even on a large database); the pool path is kept so a later
/// decision can switch it on. <see cref="Heavy{T}"/> is for the one thing that blocks noticeably, the sign-in
/// password check, and the app runs it on the pool.
/// </summary>
public static class Loader
{
    /// <summary>True: <see cref="Read{T}"/> runs on the calling thread. The app never sets it to false today.</summary>
    public static bool RunInline { get; set; } = true;

    /// <summary>True: <see cref="Heavy{T}"/> runs on the calling thread. The app sets it false when it has a desktop lifetime.</summary>
    public static bool RunHeavyInline { get; set; } = true;

    /// <summary>Runs a read: now on this thread when <see cref="RunInline"/>, otherwise on the thread pool.</summary>
    public static Task<T> Read<T>(Func<T> read) => RunInline ? RunNow(read) : Task.Run(read);

    /// <summary>
    /// Runs slow work (the sign-in password check, the notification centre's background read): now when <see cref="RunHeavyInline"/>,
    /// otherwise on the thread pool.
    /// </summary>
    public static Task<T> Heavy<T>(Func<T> work) => RunHeavyInline ? RunNow(work) : Task.Run(work);

    private static Task<T> RunNow<T>(Func<T> work)
    {
        try
        {
            return Task.FromResult(work());
        }
        catch (Exception e)
        {
            return Task.FromException<T>(e);
        }
    }
}
