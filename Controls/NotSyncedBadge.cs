using System;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Lucide.Avalonia;
using Olympus_2.Services.Sync;

namespace Olympus_2.Controls;

/// <summary>
/// The Not synced badge: a neutral <c>Border.StatusBadge</c> pill with the cloud-off icon, the word <i>Not synced</i> and the
/// tooltip <see cref="PendingSyncChanges.ToolTip"/>, on a record changed on this computer and not on the sync service yet.
/// Views place it with <c>IsVisible</c> bound to their row's flag; grids built in code use <see cref="Cell"/>.
/// </summary>
public sealed class NotSyncedBadge : Border
{
    protected override Type StyleKeyOverride => typeof(Border);

    public NotSyncedBadge()
    {
        Classes.Add("StatusBadge");
        Classes.Add(StatusBadgeCell.Neutral);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        Child = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            Children = { new LucideIcon { Kind = LucideIconKind.CloudOff }, new TextBlock { Text = PendingSyncChanges.Label } }
        };
        ToolTip.SetTip(this, PendingSyncChanges.ToolTip);
        AutomationProperties.SetName(this, PendingSyncChanges.Label);
    }

    /// <summary>
    /// A grid cell: <paramref name="content"/> followed by the badge when <paramref name="pending"/>; the content alone otherwise.
    /// </summary>
    public static Control Cell(Control content, bool pending)
    {
        if (!pending) return content;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { content, new NotSyncedBadge() }
        };
    }
}
