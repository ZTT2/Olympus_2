using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Platform.Storage;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>A count shown in the Admin page's system panel.</summary>
public sealed record SystemCount(string Label, string Value);

/// <summary>A site in the account editor's checklist (which sites a client account can view).</summary>
public partial class SiteChoice : ObservableObject
{
    public SiteChoice(Sites site, bool selected)
    {
        SiteId = site.SiteID ?? 0;
        Name = site.Name ?? "Unnamed site";
        Detail = string.Join(" · ", new[] { site.FacilityName, site.City, site.State }.Where(x => !string.IsNullOrWhiteSpace(x)));
        _isSelected = selected;
    }

    public int SiteId { get; }
    public string Name { get; }
    public string Detail { get; }

    [ObservableProperty] private bool _isSelected;
}

/// <summary>A modality and its standard test interval on the Admin page (saved as soon as it changes).</summary>
public partial class ModalityIntervalRow : ObservableObject
{
    private readonly Action<ModalityIntervalRow, int> _changed;
    private readonly bool _loading;

    public ModalityIntervalRow(string modality, int months, Action<ModalityIntervalRow, int> changed)
    {
        _changed = changed;
        Modality = modality;
        Options = TestSchedule.ModalityChoices(months);
        _loading = true;
        Choice = Options.FirstOrDefault(o => o.Months == months);
        _loading = false;
    }

    public string Modality { get; }
    public IReadOnlyList<IntervalChoice> Options { get; }

    [ObservableProperty] private IntervalChoice? _choice;

    partial void OnChoiceChanged(IntervalChoice? value)
    {
        if (_loading || value?.Months is not { } months) return;
        _changed(this, months);
    }
}
