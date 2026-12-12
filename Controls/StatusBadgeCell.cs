using Avalonia.Controls;
using Avalonia.Layout;
using Lucide.Avalonia;

namespace Olympus_2.Controls;

/// <summary>
///     Builds the <c>Border.StatusBadge</c> pill (Styles/Controls.axaml) for a grid cell, so every grid shows a
///     state the same way as the details panes. The five tones (FND-02, standard S5) are <see cref="Ok" />,
///     <see cref="Warn" />, <see cref="Bad" />, <see cref="Info" /> and <see cref="Neutral" />; Pass, Warning and Fail are
///     their old names and draw the same. Ok, Warn, Bad (and Pass, Warning, Fail, Pending) carry an icon; Info, Neutral
///     and Accent are text only.
/// </summary>
public static class StatusBadgeCell
{
    public const string Pass = "Pass";
    public const string Fail = "Fail";
    public const string Warning = "Warning";
    public const string Pending = "Pending";
    public const string Neutral = "Neutral";
    public const string Accent = "Accent";

    /// <summary>Tone: current, done, in date (the old name is <see cref="Pass" />).</summary>
    public const string Ok = "Ok";

    /// <summary>Tone: due soon, needs a look (the old name is <see cref="Warning" />).</summary>
    public const string Warn = "Warn";

    /// <summary>Tone: overdue, failed, expired (the old name is <see cref="Fail" />).</summary>
    public const string Bad = "Bad";

    /// <summary>Tone: an open request, waiting on someone, running.</summary>
    public const string Info = "Info";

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
                Children = { IconOf(icon), label }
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
        Pass or Fail or Warning or Pending or Accent or Ok or Warn or Bad or Info => badgeClass,
        _ => Neutral
    };

    /// <summary>A cell's status icon, hidden while Settings › Accessibility › Icons on status pills is off (SET.07).</summary>
    private static LucideIcon IconOf(LucideIconKind kind)
    {
        var icon = new LucideIcon { Kind = kind };
        icon[!Avalonia.Visual.IsVisibleProperty] = new Avalonia.Markup.Xaml.MarkupExtensions.DynamicResourceExtension("StatusPillIconsVisible");
        return icon;
    }

    internal static LucideIconKind? IconFor(string state) => state switch
    {
        Pass or Ok => LucideIconKind.CircleCheck,
        Fail or Bad => LucideIconKind.CircleX,
        Warning or Warn => LucideIconKind.TriangleExclamationPoint,
        Pending => LucideIconKind.Clock,
        _ => null
    };
}
