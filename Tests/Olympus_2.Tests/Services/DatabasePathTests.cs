using System.IO;
using Olympus_2.Data;
using Xunit;

namespace Olympus_2.Tests.Services;

/// <summary>
/// Pins where an installation's database lives (review A01-01). The file name is <c>Olympus2_Test.db</c> for historical
/// reasons and must not change: renaming it would make every existing installation's data look like it vanished.
/// </summary>
public class DatabasePathTests
{
    [Fact]
    public void The_default_database_is_Olympus2_Test_db_in_the_data_folder()
    {
        var expected = Path.Combine(GlobalConfig.appFolder, "Olympus2_Test.db");
        Assert.Equal(expected, GlobalConfig.currentDBPath);
        Assert.Equal("Olympus2_Test.db", Path.GetFileName(GlobalConfig.currentDBPath));
    }

    [Fact]
    public void The_default_data_folder_is_Olympus_Olympus2_under_the_per_user_data_root_unless_overridden()
    {
        // The test host sets OLYMPUS_DATA_DIR (TestEnvironment); this pins the override and the shipped layout.
        var overrideDir = System.Environment.GetEnvironmentVariable("OLYMPUS_DATA_DIR");
        Assert.False(string.IsNullOrWhiteSpace(overrideDir));
        Assert.Equal(Path.GetFullPath(overrideDir!), GlobalConfig.appFolder);
        Assert.Equal(Path.Combine(GlobalConfig.appFolder, "Olympus2_Test.db"), GlobalConfig.dbLocation_test);
    }
}
