using System;
using System.Collections.Generic;
using Olympus_2.Views;
using ShadUI;

namespace Olympus_2.ViewModels;

/// <summary>
/// The dialogs a unit's tabs open (Testing, Service Log, Components, Protocols, the report viewer), registered on whichever
/// page hosts the tabs: the Equipment Manager and the Site Workspace both call <see cref="Register"/>, so a tab never opens a
/// dialog its host forgot (ShadUI throws "Custom dialog with … is not registered"). Registering twice is harmless.
/// </summary>
public static class UnitTabDialogs
{
    /// <summary>The dialog view models the unit tabs open; tests check every host has a view for each.</summary>
    public static IReadOnlyList<Type> ViewModels { get; } = new[]
    {
        typeof(UnitComponentEditorViewModel), typeof(ServiceCallEditorViewModel), typeof(ClinicalProtocolEditorViewModel),
        typeof(CopyProtocolsViewModel), typeof(AnnualProtocolReviewViewModel), typeof(TestSessionEditorViewModel),
        typeof(SignTestViewModel), typeof(SignCheckViewModel), typeof(ReportEmailViewModel), typeof(DocumentViewerViewModel)
    };

    public static void Register(DialogManager dialog)
    {
        Ensure<UnitComponentEditorView, UnitComponentEditorViewModel>(dialog);
        Ensure<ServiceCallEditorView, ServiceCallEditorViewModel>(dialog);
        Ensure<ClinicalProtocolEditorView, ClinicalProtocolEditorViewModel>(dialog);
        Ensure<CopyProtocolsView, CopyProtocolsViewModel>(dialog);
        Ensure<AnnualProtocolReviewView, AnnualProtocolReviewViewModel>(dialog);
        Ensure<TestSessionEditorView, TestSessionEditorViewModel>(dialog);
        Ensure<SignTestView, SignTestViewModel>(dialog);
        Ensure<SignCheckView, SignCheckViewModel>(dialog);
        Ensure<ReportEmailView, ReportEmailViewModel>(dialog);
        Ensure<DocumentViewerView, DocumentViewerViewModel>(dialog);
    }

    /// <summary>Registers one dialog; one the page already registered is left as it is.</summary>
    public static void Ensure<TView, TViewModel>(DialogManager dialog)
        where TView : Avalonia.Controls.Control, new()
    {
        try { dialog.Register<TView, TViewModel>(); }
        catch (ArgumentException) { /* Already registered. */ }
    }
}
