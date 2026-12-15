using System;
using System.IO;
using Olympus_2.Data;

namespace Olympus_2.Services;

/// <summary>The label stock one account printed on last (Q26).</summary>
public sealed class LabelStockState
{
    public string? Stock { get; set; }
}

/// <summary>
/// Keeps each account's last label stock in <c>label-stock.json</c> in the data folder (<see cref="AccountStateStore{T}"/>: for the
/// account on this computer, never synced, as another computer has another printer).
/// </summary>
public sealed class LabelStockStore(Func<string> path) : AccountStateStore<LabelStockState>(path, FileName)
{
    public const string FileName = "label-stock.json";

    public static LabelStockStore Default { get; } = new(() => Path.Combine(GlobalConfig.appFolder, FileName));
}
