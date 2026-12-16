using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Lucide.Avalonia;
using Olympus.Browser.ViewModels;

namespace Olympus.Browser.Tests;

/// <summary><c>Olympus.Browser/Assets/Icons.txt</c>: the icon data a browser cannot unpack from Lucide.Avalonia (<see cref="BrowserIcons"/>).</summary>
public sealed partial class BrowserIconTests
{
    [AvaloniaFact]
    public void The_icon_file_has_every_icon_the_pages_and_the_shared_styles_use_as_the_package_has_it()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "Olympus_2.sln"))) root = Path.GetDirectoryName(root)!;
        var files = new[] { "Olympus.Browser", Path.Combine("Olympus.Look", "Styles"), Path.Combine("Olympus.Look", "Controls") }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.*", SearchOption.AllDirectories))
            .Where(file => Path.GetExtension(file) is ".axaml" or ".cs" && !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar));
        var package = typeof(LucideIcon).Assembly.GetType("Lucide.Avalonia.IconGeometryProvider", true)!
            .GetMethod("GetGeometryData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!;

        var used = files.SelectMany(file => Kind().Matches(File.ReadAllText(file)))
            .Select(match => match.Groups[1].Value + match.Groups[2].Value)
            .Where(name => Enum.TryParse<LucideIconKind>(name, out _))
            .Concat(Enum.GetValues<BrowserPage>().Select(page => Olympus_2.Services.PageHues.FindPage(PageViewModel.HueOf(page))!.Icon.ToString()))
            .Distinct().Order(StringComparer.Ordinal)
            .Select(name => (Enum.Parse<LucideIconKind>(name), (string)package.Invoke(null, [Enum.Parse<LucideIconKind>(name)])!));

        Assert.Equal(used, BrowserIcons.Read());   // differs: write the expected lines, name and data, to the file
    }

    [GeneratedRegex("Kind=\"([A-Z]\\w+)\"|LucideIconKind\\.([A-Z]\\w+)")]
    private static partial Regex Kind();
}
