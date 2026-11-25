using System.Globalization;

namespace Olympus_2.Tests.TestSupport;

/// <summary>Sets the current thread's culture and UI culture for a scope and puts both back on dispose.</summary>
public static class TestCulture
{
    /// <summary>Use the named culture on this thread until the returned scope is disposed.</summary>
    public static IDisposable Use(string cultureName)
    {
        var scope = new Scope(CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var culture = CultureInfo.GetCultureInfo(cultureName);
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        return scope;
    }

    private sealed class Scope(CultureInfo culture, CultureInfo uiCulture) : IDisposable
    {
        public void Dispose()
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }
}
