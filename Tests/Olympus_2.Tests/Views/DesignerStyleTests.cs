using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Window = Avalonia.Controls.Window;

namespace Olympus_2.Tests.Views;

/// <summary>
///     Keeps the Designer and Test Suites markup on the shared style tokens (plan P5, rule 3 and section 4): no
///     literal size, colour, font weight or spacing, so a restyle happens in Styles/Theme.axaml and
///     Styles/Controls.axaml only. The markup is read as text, and each violation is reported as file:line.
/// </summary>
public class DesignerStyleTests
{
    private sealed record Violation(string File, int Line, string Attribute, string Rule);

    /// <summary>
    ///     File name -> (exact attribute text, e.g. <c>Height="2"</c>, reason). An entry allows that attribute text in that
    ///     file. Every entry must still match a violation (see Every_allow_list_entry_still_matches_a_violation).
    /// </summary>
    private static readonly Dictionary<string, (string Attribute, string Reason)[]> AllowList = new();

    private static readonly string[] Tokens =
    [
        "SideColumnWidth", "SideColumnMinWidth", "LabelColumnWidth", "FormEditorMinHeight",
        "ListHeightSm", "ListHeightMd", "ListHeightLg", "FieldMinWidth",
        "PageListWidth", "CellMinWidth",
    ];

    private static readonly string[] Classes =
    [
        "Border.Panel.Raised", "Border.ScreenHeader", "ListBoxItem:selected", "StackPanel.Breadcrumb",
        "Button.Crumb", "TextBlock.CrumbSeparator", "TextBlock.CrumbCurrent", ":is(TextBlock).RowTitle",
        ":is(TextBlock).CardCount", "Border.HomeCard", "Border.OriginRow.Make", "Border.OriginRow.Model",
        "Border.OriginKey", "Border.GroupRow", "Button.Chevron", "Rectangle.DropLine", "Border.StepCard",
        "Border.StepDropZone", "GridSplitter.Side", "StackPanel.StackXs", "StackPanel.StackSm", "StackPanel.StackMd",
        "Grid.GridSm", ":is(Control).GapBottomXs", ":is(Control).GapBottomSm", ":is(Control).GapTopSm",
        ":is(Control).GapRightSm", "Border.ProblemStrip", ":is(TextBlock).Struck", "Border.PageTableHeader",
        "Grid.PageGrid",
    ];

    private static readonly Regex CommentPattern = new(@"<!--.*?-->", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex TagPattern = new(@"<([A-Za-z][\w:.]*)((?:\s+[\w:.]+\s*=\s*""[^""]*"")*)\s*/?>", RegexOptions.Compiled);
    private static readonly Regex AttributePattern = new(@"([\w:.]+)\s*=\s*""([^""]*)""", RegexOptions.Compiled);
    private static readonly Regex HexPattern = new(@"(?<![\w&])#(?:[0-9A-Fa-f]{8}|[0-9A-Fa-f]{6}|[0-9A-Fa-f]{4}|[0-9A-Fa-f]{3})(?!\w)", RegexOptions.Compiled);
    private static readonly Regex NumberPattern = new(@"^\s*\d+(\.\d+)?\s*$", RegexOptions.Compiled);
    private static readonly Regex StarOrAutoPattern = new(@"^\s*(\*|Auto|\d+(\.\d+)?\*)\s*$", RegexOptions.Compiled);
    private static readonly Regex TestEditorPaneHostPattern = new(@"<(\w+:)?TestEditorPane[\s/>]", RegexOptions.Compiled);

    private static string RepoRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "Olympus_2.sln"))) folder = folder.Parent;
        Assert.True(folder is not null, "Olympus_2.sln was not found above the test output folder");
        return folder!.FullName;
    }

    private static IEnumerable<string> ScannedFiles(string root) =>
        Directory.GetFiles(Path.Combine(root, "Views", "Designer"), "*.axaml")
            .Append(Path.Combine(root, "Views", "TestSuitesView.axaml"));

    /// <summary>The file's text with every XML comment blanked out, keeping its offsets and line breaks.</summary>
    private static string Uncommented(string text) =>
        CommentPattern.Replace(text, m => Regex.Replace(m.Value, @"[^\r\n]", " "));

    private static bool IsDynamic(string value) => value.TrimStart().StartsWith("{DynamicResource", StringComparison.Ordinal);

    private static bool IsMarkup(string value) => value.TrimStart().StartsWith('{');

    /// <summary>The rule a Name="value" attribute breaks, or null when it is allowed.</summary>
    private static string? Rule(string name, string value)
    {
        switch (name)
        {
            case "FontWeight":
                return "FontWeight is not allowed; use a style class such as RowTitle";
            case "FontSize" when NumberPattern.IsMatch(value):
                return "numeric FontSize; use a token";
            // Content sizes and ColumnDefinition / RowDefinition sizes share one rule: a literal number is not allowed,
            // Auto, * and n* are, and a {DynamicResource} or {StaticResource} token is.
            case "Width" or "Height" when !IsMarkup(value) && !StarOrAutoPattern.IsMatch(value):
                return "literal size; use a {DynamicResource} token";
            case "MinWidth" or "MinHeight" or "MaxWidth" or "MaxHeight" when !IsDynamic(value):
                return "min/max size must be a {DynamicResource} token";
            case "Spacing" or "RowSpacing" or "ColumnSpacing" or "Margin" or "Padding" when !IsDynamic(value):
                return "literal spacing; use a {DynamicResource} token";
            case "ColumnDefinitions" or "RowDefinitions" when !IsMarkup(value):
                return value.Split(',').Any(part => !StarOrAutoPattern.IsMatch(part))
                    ? "numeric column or row size; use *, Auto or n*"
                    : null;
            default:
                return null;
        }
    }

    private static IEnumerable<Violation> ViolationsIn(string path)
    {
        var file = Path.GetFileName(path);
        var text = Uncommented(File.ReadAllText(path));
        foreach (Match tag in TagPattern.Matches(text))
        {
            var element = tag.Groups[1].Value;
            var attributes = AttributePattern.Matches(tag.Groups[2].Value)
                .Select(m => (Name: m.Groups[1].Value, Value: m.Groups[2].Value, At: tag.Groups[2].Index + m.Index))
                .ToList();

            // <Setter Property="Height" Value="12"/> is checked as Height="12".
            if (element == "Setter")
            {
                var property = attributes.FirstOrDefault(a => a.Name == "Property");
                var value = attributes.FirstOrDefault(a => a.Name == "Value");
                if (property.Name is not null && value.Name is not null) attributes = [(property.Value, value.Value, value.At)];
            }

            foreach (var (name, value, at) in attributes)
            {
                var line = 1 + text.Take(at).Count(c => c == '\n');
                var attribute = $"{name}=\"{value}\"";
                var rule = Rule(name, value);
                if (rule is not null) yield return new Violation(file, line, attribute, rule);
                if (HexPattern.IsMatch(value)) yield return new Violation(file, line, attribute, "hex colour; use a *Color token");
            }
        }
    }

    private static bool IsAllowed(Violation violation) =>
        AllowList.TryGetValue(violation.File, out var entries) && entries.Any(entry => entry.Attribute == violation.Attribute);

    [Fact]
    public void No_designer_view_has_a_literal_size_colour_or_font_outside_the_allow_list()
    {
        var files = ScannedFiles(RepoRoot()).ToList();
        Assert.NotEmpty(files);
        Assert.All(files, file => Assert.True(File.Exists(file), file));

        var found = files.SelectMany(ViolationsIn).Where(v => !IsAllowed(v))
            .Select(v => $"{v.File}:{v.Line} {v.Attribute} ({v.Rule})")
            .ToList();
        Assert.True(found.Count == 0, Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    [Fact]
    public void Every_allow_list_entry_still_matches_a_violation()
    {
        var all = ScannedFiles(RepoRoot()).SelectMany(ViolationsIn).ToList();
        var stale = AllowList
            .SelectMany(pair => pair.Value.Select(entry => (File: pair.Key, entry.Attribute, entry.Reason)))
            .Where(e => string.IsNullOrWhiteSpace(e.Reason) || !all.Any(v => v.File == e.File && v.Attribute == e.Attribute))
            .Select(e => $"{e.File} {e.Attribute} ({(string.IsNullOrWhiteSpace(e.Reason) ? "no reason given" : "no longer found")})")
            .ToList();
        Assert.True(stale.Count == 0, Environment.NewLine + string.Join(Environment.NewLine, stale));
    }

    [AvaloniaFact]
    public void Section_4_tokens_resolve_and_classes_exist_in_the_shared_styles()
    {
        var border = new Border();
        var window = new Window { Width = 800, Height = 400, Content = border };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var missingTokens = Tokens
                .Where(key => !(border.TryFindResource(key, border.ActualThemeVariant, out var value) && value is double))
                .ToList();

            var styles = File.ReadAllText(Path.Combine(RepoRoot(), "Styles", "Controls.axaml"));
            var missingClasses = Classes.Where(name => !styles.Contains(name, StringComparison.Ordinal)).ToList();

            Assert.True(missingTokens.Count == 0 && missingClasses.Count == 0,
                $"tokens not resolved as double: {string.Join(", ", missingTokens)}; "
                + $"selectors not in Styles/Controls.axaml: {string.Join(", ", missingClasses)}");
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void TestEditorPane_is_hosted_only_by_EditTestScreen()
    {
        var views = Path.Combine(RepoRoot(), "Views");
        var hosts = Directory.GetFiles(views, "*.axaml", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(path) is not ("EditTestScreen.axaml" or "TestEditorPane.axaml"))
            .Where(path => TestEditorPaneHostPattern.IsMatch(Uncommented(File.ReadAllText(path))))
            .Select(path => Path.GetRelativePath(views, path))
            .ToList();
        Assert.True(hosts.Count == 0, "TestEditorPane is hosted outside EditTestScreen: " + string.Join(", ", hosts));

        var editTestScreen = Uncommented(File.ReadAllText(Path.Combine(views, "Designer", "EditTestScreen.axaml")));
        Assert.True(TestEditorPaneHostPattern.IsMatch(editTestScreen), "EditTestScreen.axaml no longer hosts TestEditorPane");
    }

    [Fact]
    public void Input_page_views_are_in_the_TestEditorPane_host_scan()
    {
        // The host scan above walks every file under Views, so these must exist there or the check could pass silently.
        var views = Path.Combine(RepoRoot(), "Views");
        string[] inputPageViews = ["InputPagePanel.axaml", "PageEditorView.axaml", "InputPagesScreen.axaml"];
        var missing = inputPageViews
            .Where(name => !File.Exists(Path.Combine(views, "Designer", name)))
            .ToList();
        Assert.True(missing.Count == 0, "Input page views not found in Views/Designer: " + string.Join(", ", missing));
    }
}
