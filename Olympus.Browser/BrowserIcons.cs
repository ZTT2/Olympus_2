using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Runtime.CompilerServices;
using Avalonia.Media;
using Avalonia.Platform;
using Lucide.Avalonia;

namespace Olympus.Browser;

/// <summary>
/// The icons on a web page. Lucide.Avalonia unpacks its icon data with Brotli, which .NET does not have in a browser, and throws on the
/// first icon. So the icons this app and the shared styles use are in <c>Assets/Icons.txt</c> (BrowserIconTests keeps it complete) and go
/// into the package's cache before the first one is drawn. An icon that is not in the file draws nothing.
/// </summary>
internal static class BrowserIcons
{
    public static void Install()
    {
        var cache = Cache(null);
        foreach (var (kind, data) in Read()) cache[kind] = Geometry.Parse(data);
        var nothing = new StreamGeometry();
        foreach (var kind in Enum.GetValues<LucideIconKind>()) cache.TryAdd(kind, nothing);
    }

    /// <summary>The file's icons: a name and its path data on each line.</summary>
    internal static IEnumerable<(LucideIconKind Kind, string Data)> Read()
    {
        using var reader = new StreamReader(AssetLoader.Open(new Uri($"avares://{typeof(App).Assembly.GetName().Name}/Assets/Icons.txt")));
        while (reader.ReadLine() is { Length: > 0 } line)
        {
            var space = line.IndexOf(' ');
            yield return (Enum.Parse<LucideIconKind>(line.AsSpan(0, space)), line[(space + 1)..]);
        }
    }

    [DynamicDependency("_cache", "Lucide.Avalonia.IconGeometryProvider", "Lucide.Avalonia")]
    [UnsafeAccessor(UnsafeAccessorKind.StaticField, Name = "_cache")]
    private static extern ref Dictionary<LucideIconKind, Geometry> Cache(
        [UnsafeAccessorType("Lucide.Avalonia.IconGeometryProvider, Lucide.Avalonia")] object? _);
}
