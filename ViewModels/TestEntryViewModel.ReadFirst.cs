using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Data;
using Olympus_2.Models.Cbt;
using ShadUI;
using Olympus_2.Views;

namespace Olympus_2.ViewModels;

/// <summary>
/// Read First (CBT.12): the CBT items linked to this test (by its id, or a test of the same name in another suite), as buttons beside
/// its name; one opens the item in a reader over the testing dialog. Clients see none (the CBT library is staff and trainee only).
/// </summary>
public partial class TestEntryViewModel
{
    private IReadOnlyList<CbtNode>? _readFirst;

    public IReadOnlyList<CbtNode> ReadFirst => _readFirst ??= LoadReadFirst();

    public bool HasReadFirst => ReadFirst.Count > 0;

    private IReadOnlyList<CbtNode> LoadReadFirst()
    {
        if (GlobalConfig.currentUser is { AccessLevel: AccessLevels.Client }) return [];
        try
        {
            return CbtTestLinks.ForTest(Definition.Id, Definition.Name);
        }
        catch (Microsoft.Data.Sqlite.SqliteException e)
        {
            Services.LogService.Warn("Reading the CBT items to read before a test failed", e);
            return [];
        }
    }

    [RelayCommand]
    private void OpenReadFirst(CbtNode? node)
    {
        if (node is null) return;
        var dialog = _owner.InnerDialog;
        dialog.Register<CbtReadFirstView, CbtReadFirstViewModel>();
        dialog.CreateDialog(new CbtReadFirstViewModel(dialog, node)).Dismissible().Show();
    }
}
