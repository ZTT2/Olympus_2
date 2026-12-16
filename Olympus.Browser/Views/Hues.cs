using Avalonia;
using Avalonia.Controls;
using Olympus.Look;

namespace Olympus.Browser.Views;

/// <summary>Colour coding in markup: <c>Hues.Page</c> and <c>Hues.Section</c> give a control and all in it the hue of a page or a sidebar section.</summary>
public static class Hues
{
    public static readonly AttachedProperty<string?> PageProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Page", typeof(Hues));
    public static readonly AttachedProperty<string?> SectionProperty = AvaloniaProperty.RegisterAttached<Control, string?>("Section", typeof(Hues));

    static Hues()
    {
        PageProperty.Changed.AddClassHandler<Control>((c, e) => Set(c, LookResources.PageScope(Application.Current!, e.NewValue as string)));
        SectionProperty.Changed.AddClassHandler<Control>((c, e) => Set(c, LookResources.SectionScope(Application.Current!, e.NewValue as string)));
    }

    public static string? GetPage(Control c) => c.GetValue(PageProperty);
    public static void SetPage(Control c, string? value) => c.SetValue(PageProperty, value);
    public static string? GetSection(Control c) => c.GetValue(SectionProperty);
    public static void SetSection(Control c, string? value) => c.SetValue(SectionProperty, value);

    /// <summary>One scope per control: a control has the hue of a page or of a section, never both.</summary>
    private static void Set(Control control, ResourceDictionary? scope)
    {
        control.Resources.MergedDictionaries.Clear();
        if (scope is not null) control.Resources.MergedDictionaries.Add(scope);
    }
}
