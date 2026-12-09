using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Data;
using Olympus_2.Models;
using Olympus_2.Models.SimMed;
using Olympus_2.Models.Simulation;
using Olympus_2.Services;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>
/// Add to CBT… (SRD-10): from a Complete study's ⋯, a side sheet that adds the slice on screen as a picture (stamped SIMULATED) or
/// an exercise that opens this study to a CBT section; a toast then offers Open (the CBT page on that section).
/// </summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>The Add to CBT side sheet.</summary>
    public SideSheetState<AddToCbtViewModel> CbtSheet { get; } = new();

    /// <summary>Accounts that change the CBT library (administrators and physicists).</summary>
    private static bool AccountEditsCbt => GlobalConfig.currentUser is null || ClientAccess.CanEdit(GlobalConfig.currentUser);

    private bool CanAddToCbt() => !IsMissing && State == SimulatedStudyState.Complete && _stored is not null && AccountEditsCbt;

    [RelayCommand(CanExecute = nameof(CanAddToCbt))]
    private void AddToCbt()
    {
        if (!CanAddToCbt() || _stored is not { } stored) return;
        var png = Viewer.BuildPng() is { } shown ? SimulatedStamp.Stamp(shown) : null;
        var sheet = new AddToCbtViewModel(Name, stored.Uid, png, CbtSections());
        sheet.Closer = saved => CbtSheet.Close(saved);
        CbtSheet.Open(sheet, (editor, saved) =>
        {
            if (!saved || editor.Added is not { } added) return;
            UserNotices.Info("Added to CBT", $"\"{editor.Title?.Trim()}\" is in the CBT library.", () => CbtNavigator.Open(added.Library, added.SectionId));
        });
    }

    /// <summary>Every CBT section, "Physics › CT › Image quality", in library order.</summary>
    internal static List<CbtSectionChoice> CbtSections() =>
        SimRunReadings.SectionsIfAny().Select(s => new CbtSectionChoice(s.Id, LibraryOf(s.Path), s.Path)).ToList();

    private static string LibraryOf(string path) => path.Split(" › ")[0];
}
