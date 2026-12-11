using System;
using System.IO;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>Which panels of the Input Pages studio an account shows (item 31, option 14). The defaults keep the screen plain.</summary>
public sealed class StudioPanelsState
{
    public bool PageList { get; set; } = true;
    public bool PageTabs { get; set; } = true;
    public bool LayerBar { get; set; } = true;
    public bool ModelChips { get; set; } = true;
    public bool LayerLens { get; set; } = true;
    public bool FormulaBar { get; set; } = true;
    public bool TesterPreview { get; set; }
    public bool ModelTable { get; set; }
}

/// <summary>
/// Keeps each account's <see cref="StudioPanelsState"/> in <c>studio-panels.json</c> in the data folder (<see cref="AccountStateStore{T}"/>:
/// for the account on this computer, never synced).
/// </summary>
public sealed class StudioPanelsStore(Func<string> path) : AccountStateStore<StudioPanelsState>(path, FileName)
{
    public const string FileName = "studio-panels.json";

    /// <summary>The store in the data folder in use (<see cref="GlobalConfig.appFolder"/>).</summary>
    public static StudioPanelsStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}
