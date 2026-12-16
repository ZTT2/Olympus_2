using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.Help;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// What's New (Q24): one card after an update with what changed, each with Show Me, which opens its page. The account menu opens it
/// again with every version.
/// </summary>
public sealed partial class WhatsNewViewModel : ViewModelBase
{
    private readonly DialogManager _dialog;
    private readonly Action<ApplicationPageNames> _open;

    public WhatsNewViewModel(DialogManager dialog, IReadOnlyList<WhatsNewVersion> versions, Version current, bool afterUpdate, Action<ApplicationPageNames> open)
    {
        _dialog = dialog;
        _open = open;
        Title = afterUpdate ? $"Updated to {current.ToString(3)}" : "What's New";
        Items = versions.SelectMany(v => v.Items).ToList();
        Fixes = versions.SelectMany(v => v.Fixes).ToList();
    }

    public string Title { get; }

    public string Subtitle => $"{Items.Count.Plural("thing")} you can do now. Find this list again in the account menu.";

    public IReadOnlyList<WhatsNewItem> Items { get; }

    public IReadOnlyList<string> Fixes { get; }

    public bool HasFixes => Fixes.Count > 0;

    /// <summary>"2 fixes".</summary>
    public string FixesText => Fixes.Count.Plural("fix", "fixes");

    [ObservableProperty] private bool _showsFixes;

    [RelayCommand]
    private void ToggleFixes() => ShowsFixes = !ShowsFixes;

    [RelayCommand]
    private void ShowMe(WhatsNewItem item)
    {
        Close();
        _open(item.Page);
    }

    [RelayCommand]
    private void Close() => _dialog.Close(this, new CloseDialogOptions { Success = true });
}
