namespace Olympus_2.ViewModels;

/// <summary>
/// One crumb of the Test Suites breadcrumb trail. A crumb with a <see cref="Target"/> opens that screen; a crumb with a
/// <see cref="PageTab"/> returns to that page tab (the Test Library crumb).
/// </summary>
/// <param name="Text">The crumb text.</param>
/// <param name="Target">The screen the crumb opens, or null.</param>
/// <param name="PageTab">The page tab the crumb returns to, or null.</param>
public sealed record BreadcrumbItem(string Text, SuiteScreen? Target, int? PageTab);
