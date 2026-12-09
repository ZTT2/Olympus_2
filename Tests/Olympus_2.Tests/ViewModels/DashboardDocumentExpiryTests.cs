using Avalonia.Headless.XUnit;
using Olympus_2.Data;
using Olympus_2.Factories;
using Olympus_2.Models;
using Olympus_2.Tests.Infrastructure;
using Olympus_2.ViewModels;

namespace Olympus_2.Tests.ViewModels;

/// <summary>The Dashboard's Needs attention worklist lists site documents expired or expiring within 60 days; Open shows them on the site's Documents tab.</summary>
public class DashboardDocumentExpiryTests
{
    private static string SourceFile()
    {
        var folder = Path.Combine(Path.GetTempPath(), "olympus-dashboard-doc-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "Certificate.pdf");
        File.WriteAllText(path, "certificate");
        return path;
    }

}
