using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models.Cbt;
using Olympus_2.Services.OfflinePack;

namespace Olympus_2.ViewModels;

/// <summary>
/// Keep on This Computer (CBT.18): a section's files download in advance, here at once and with every offline pack (shared block #24,
/// <see cref="CbtOfflinePackProvider"/>), and the section's row shows Ready once they are all here. A choice of this computer
/// (<see cref="CbtKeep"/>), open to every account that reads the CBT library.
/// </summary>
public sealed partial class CbtViewModel
{
    private HashSet<int> _kept = [];

    /// <summary>The section shown is kept on this computer (the header menu's check).</summary>
    public bool IsSectionKept
    {
        get => SectionId is { } id && _kept.Contains(id);
        set
        {
            if (SectionId is { } id) SetKept(id, value);
        }
    }

    public bool CanKeepSection => SectionId is not null;

    /// <summary>Kept and Ready on the section rows of the page, from the last read.</summary>
    private void ApplyKeep()
    {
        _kept = CbtKeep.Ids();
        foreach (var item in Items.Where(i => i.IsSection))
        {
            item.IsKept = _kept.Contains(item.Id);
            item.KeepState = item.IsKept ? CbtKeep.StateOf(_all, item.Id) : default;
        }
        OnPropertyChanged(nameof(IsSectionKept));
        OnPropertyChanged(nameof(CanKeepSection));
    }

    /// <summary>A section row's Keep on This Computer.</summary>
    [RelayCommand]
    private void ToggleKeep(CbtItemViewModel? item)
    {
        if (item is { IsSection: true }) SetKept(item.Id, !item.IsKept);
    }

    private void SetKept(int sectionId, bool keep)
    {
        if (!Try("Keep on This Computer", () => CbtKeep.Set(sectionId, keep), failure: "Could not keep the section on this computer.")) return;
        ApplyKeep();
        if (keep) _ = DownloadKeptAsync();
    }

    /// <summary>Downloads the kept sections' missing files now, then shows Ready where they all came.</summary>
    private async Task DownloadKeptAsync()
    {
        var part = await new CbtOfflinePackProvider().PrepareAsync(null, CancellationToken.None).ConfigureAwait(false);
        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_disposed) return;
            ApplyKeep();
            if (!part.IsReady) NotifyUser("Keep on This Computer", string.Join(" ", part.Problems), success: false);
        });
    }
}
