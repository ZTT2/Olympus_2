using Avalonia;
using Avalonia.Controls;
using Olympus_2.Services;

namespace Olympus_2.Controls;

/// <summary>
///     Colour coding scopes (item 9, D307). Set on any control:
///     <list type="bullet">
///         <item><c>Page</c> (a route such as "EquipmentManager"): the control and everything in it can use the page hue's
///         <c>PageHueColor</c>, <c>PageHueTintColor</c>, <c>PageHueInkColor</c>, <c>PageHueGradientBrush</c>, <c>PageHueIcon</c> …</item>
///         <item><c>Section</c> (a sidebar section key such as "Work"): <c>SectionHueColor</c>, <c>SectionHueLabelColor</c> …</item>
///         <item><c>Modality</c> (a unit modality, group or code): <c>ModalityHueColor</c>, <c>ModalityHueTintColor</c>, <c>ModalityHueInkColor</c>.</item>
///         <item><c>Tone</c> (Ok, Warn, Bad, Info, Neutral): adds the class <c>toneOk</c> … so a surface such as an attention
///         tile can be filled by status at the Balanced and Bold levels.</item>
///     </list>
///     Every sidebar item gets its page scope from its route by itself (<see cref="Install" />).
/// </summary>
public static class ColourCoding
{
    public static readonly AttachedProperty<string?> PageProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Page", typeof(ColourCoding));

    public static readonly AttachedProperty<string?> SectionProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Section", typeof(ColourCoding));

    public static readonly AttachedProperty<string?> ModalityProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Modality", typeof(ColourCoding));

    public static readonly AttachedProperty<string?> ToneProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Tone", typeof(ColourCoding));

    private static readonly AttachedProperty<ResourceDictionary?> PageScopeProperty =
        AvaloniaProperty.RegisterAttached<Control, ResourceDictionary?>("PageScope", typeof(ColourCoding));

    private static readonly AttachedProperty<ResourceDictionary?> SectionScopeProperty =
        AvaloniaProperty.RegisterAttached<Control, ResourceDictionary?>("SectionScope", typeof(ColourCoding));

    private static readonly AttachedProperty<ResourceDictionary?> ModalityScopeProperty =
        AvaloniaProperty.RegisterAttached<Control, ResourceDictionary?>("ModalityScope", typeof(ColourCoding));

    private static readonly string[] ToneClasses = ["toneOk", "toneWarn", "toneBad", "toneInfo", "toneNeutral"];

    static ColourCoding()
    {
        PageProperty.Changed.AddClassHandler<Control>((c, e) => Scope(c, "Page", e.NewValue as string, PageScopeProperty));
        SectionProperty.Changed.AddClassHandler<Control>((c, e) => Scope(c, "Section", e.NewValue as string, SectionScopeProperty));
        ModalityProperty.Changed.AddClassHandler<Control>((c, e) => Scope(c, "Modality", e.NewValue as string, ModalityScopeProperty));
        ToneProperty.Changed.AddClassHandler<Control>((c, e) => ApplyTone(c, e.NewValue as string));
    }

    public static string? GetPage(Control c) => c.GetValue(PageProperty);
    public static void SetPage(Control c, string? value) => c.SetValue(PageProperty, value);
    public static string? GetSection(Control c) => c.GetValue(SectionProperty);
    public static void SetSection(Control c, string? value) => c.SetValue(SectionProperty, value);
    public static string? GetModality(Control c) => c.GetValue(ModalityProperty);
    public static void SetModality(Control c, string? value) => c.SetValue(ModalityProperty, value);
    public static string? GetTone(Control c) => c.GetValue(ToneProperty);
    public static void SetTone(Control c, string? value) => c.SetValue(ToneProperty, value);

    /// <summary>Gives every ShadUI sidebar item the page scope of its route. Called once from App.Initialize.</summary>
    public static void Install() =>
        ShadUI.SidebarItem.RouteProperty.Changed.AddClassHandler<ShadUI.SidebarItem>((item, e) =>
            SetPage(item, e.NewValue?.ToString()));

    private static void Scope(Control control, string kind, string? name, AttachedProperty<ResourceDictionary?> slot)
    {
        if (control.GetValue(slot) is { } old) control.Resources.MergedDictionaries.Remove(old);
        var scope = ColourCodingService.CreateScope(kind, name);
        control.SetValue(slot, scope);
        if (scope is not null) control.Resources.MergedDictionaries.Add(scope);
    }

    private static void ApplyTone(Control control, string? tone)
    {
        foreach (var c in ToneClasses) control.Classes.Remove(c);
        var normal = tone?.Trim() switch
        {
            "Ok" or "Pass" => "toneOk",
            "Warn" or "Warning" => "toneWarn",
            "Bad" or "Fail" => "toneBad",
            "Info" => "toneInfo",
            null or "" => null,
            _ => "toneNeutral"
        };
        if (normal is not null) control.Classes.Add(normal);
    }
}
