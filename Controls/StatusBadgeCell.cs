using Avalonia.Controls;
using Avalonia.Layout;
using Lucide.Avalonia;

namespace Olympus_2.Controls;

/// <summary>
///     Builds the <c>Border.StatusBadge</c> pill (Styles/Controls.axaml) for a grid cell, so every grid shows a
///     state the same way as the details panes: Pass, Fail, Warning and Pending carry their icon; Neutral and
///     Accent are text only.
/// </summary>
public static class StatusBadgeCell
{
    public const string Pass = "Pass";
    public const string Fail = "Fail";
    public const string Warning = "Warning";
    public const string Pending = "Pending";
    public const string Neutral = "Neutral";
    public const string Accent = "Accent";

    /// <summary>A badge showing <paramref name="text" />; an empty cell when there is no text.</summary>
    /// <param name="badgeClass">One of the constants above; anything else is shown as <see cref="Neutral" />.</param>
    public static Control Create(string? text, string? badgeClass, string? toolTip = null)
    {
        if (string.IsNullOrWhiteSpace(text)) return new TextBlock();

        var state = Normalize(badgeClass);
        var label = new TextBlock { Text = text };
        Control content = label;
        if (IconFor(state) is { } icon)
            content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 4,
                Children = { new LucideIcon { Kind = icon }, label }
            };

        var badge = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = content
        };
        badge.Classes.Add("StatusBadge");
        badge.Classes.Add(state);
        if (!string.IsNullOrWhiteSpace(toolTip)) ToolTip.SetTip(badge, toolTip);
        return badge;
    }

    internal static string Normalize(string? badgeClass) => badgeClass switch
    {
        Pass or Fail or Warning or Pending or Accent => badgeClass,
        _ => Neutral
    };

    internal static LucideIconKind? IconFor(string state) => state switch
    {
        Pass => LucideIconKind.CircleCheck,
        Fail => LucideIconKind.CircleX,
        Warning => LucideIconKind.TriangleAlert,
        Pending => LucideIconKind.Clock,
        _ => null
    };
}
