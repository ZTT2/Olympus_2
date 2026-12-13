using Avalonia.Controls;
using ShadUI;

namespace Olympus_2.Tests.TestSupport;

/// <summary>A sidebar entry's page name: its text content, or the first text of its content when it carries a count (SHL.07).</summary>
public static class SidebarLabels
{
    public static string? Of(SidebarItem item) => item.Content as string ?? (item.Content as Panel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text;
}
