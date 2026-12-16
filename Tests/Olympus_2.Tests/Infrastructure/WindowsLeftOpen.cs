using Avalonia.Controls;
using Avalonia.Threading;

namespace Olympus_2.Tests.Infrastructure;

/// <summary>
/// Closes the windows that a test leaves open. The app of a test process lives for the whole run, so an open window (and each
/// view that listens to the theme or the style in it) makes every later switch in that process slower.
/// <para>xUnit disposes the test class after the after-test hook. So a class with a Dispose keeps its windows until that has run:
/// what it leaves is closed before the next UI test. A class without one has its windows closed at once.</para>
/// <para>Each window closed here is counted for its class; <c>tools/Run-Tests.ps1</c> prints the worst classes.</para>
/// </summary>
internal static class WindowsLeftOpen
{
    /// <summary>The environment variable that names the file for this process's counts (set by tools/Run-Tests.ps1).</summary>
    public const string CountsFileVariable = "OLYMPUS_WINDOWS_LEFT_OPEN";

    private static readonly List<Window> Open = [];
    private static readonly List<Window> Pending = [];
    private static readonly Dictionary<Type, (int Closed, int Refused)> Counts = [];
    private const double EmptySize = 100;
    private static Type? _pendingClass;
    private static bool _tracking;

    /// <summary>The windows open now, oldest first.</summary>
    public static IReadOnlyList<Window> OpenNow => Open.ToList();

    /// <summary>Follows every window that opens and closes, from the start of the headless app.</summary>
    public static void Track()
    {
        if (_tracking) return;
        _tracking = true;
        Window.WindowOpenedEvent.AddClassHandler(typeof(Window), (sender, _) =>
        {
            if (sender is Window window && !Open.Contains(window)) Open.Add(window);
        });
        Window.WindowClosedEvent.AddClassHandler(typeof(Window), (sender, _) =>
        {
            if (sender is Window window) Open.Remove(window);
        });
    }

    /// <summary>
    /// Before a test: closes what the last class left after its Dispose. The windows that this test's own constructor has
    /// opened stay. A test off the UI thread has no window; its turn goes to the next UI test.
    /// </summary>
    public static void BeforeTest()
    {
        if (_pendingClass is not { } testClass || !OnUiThread) return;
        var left = Pending.ToList();
        Pending.Clear();
        _pendingClass = null;
        Close(left, testClass);
    }

    /// <summary>After a test of <paramref name="testClass"/>: closes its windows, or leaves them to its Dispose first.</summary>
    public static void AfterTest(Type testClass)
    {
        if (!OnUiThread || Open.Count == 0) return;
        if (typeof(IDisposable).IsAssignableFrom(testClass) || typeof(IAsyncDisposable).IsAssignableFrom(testClass))
        {
            Pending.Clear();
            Pending.AddRange(Open);
            _pendingClass = testClass;
            return;
        }
        Close(OpenNow, testClass);
    }

    /// <summary>How many windows of <paramref name="testClass"/> were closed here, and how many did not close.</summary>
    public static (int Closed, int Refused) CountOf(Type testClass) => Counts.GetValueOrDefault(testClass);

    /// <summary>Takes a class out of the counts (the tests of this class).</summary>
    public static void Forget(Type testClass) => Counts.Remove(testClass);

    /// <summary>One line per class: closed, refused and the class name, with tabs between. No file when nothing was left open.</summary>
    public static void WriteCounts(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || Counts.Count == 0) return;
        try
        {
            File.WriteAllLines(path, Counts.Select(c => $"{c.Value.Closed}\t{c.Value.Refused}\t{c.Key.FullName}"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Could not write the counts of the windows left open: {e.Message}");
        }
    }

    // Asked only once the app runs: before that there is no window, and the question itself would make a dispatcher.
    private static bool OnUiThread => _tracking && Dispatcher.UIThread.CheckAccess();

    private static void Close(IEnumerable<Window> windows, Type testClass)
    {
        foreach (var window in windows)
        {
            if (!Open.Contains(window)) continue;   // closed by its test, or with its owner
            try
            {
                window.Close();
            }
            catch (Exception e)
            {
                Console.Error.WriteLine($"A window left open by {testClass.Name} failed to close: {e}");
            }

            var (closed, refused) = Counts.GetValueOrDefault(testClass);
            if (!Open.Remove(window))
            {
                Counts[testClass] = (closed + 1, refused);
                continue;
            }
            // It asks before it closes, or it failed: at least its views let go of the theme and the style. It keeps a size of its own:
            // a window sized to its content would shrink to nothing, and a window without a size stops every later render of the process.
            Counts[testClass] = (closed, refused + 1);
            window.SizeToContent = SizeToContent.Manual;
            (window.MinWidth, window.MinHeight) = (EmptySize, EmptySize);
            (window.Width, window.Height) = (EmptySize, EmptySize);
            window.Content = null;
        }
    }
}
