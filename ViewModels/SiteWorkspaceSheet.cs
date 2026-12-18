using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Lucide.Avalonia;

namespace Olympus_2.ViewModels;

/// <summary>
/// What the Site Workspace's side sheet shows (SWS-01, standards S4): one record's editor view model (the same one the Equipment
/// Manager's dialog uses, so there is one editor per record), with the sheet's title, lead, Save and Cancel and its ⋯ menu.
/// The sheet is unsaved (<see cref="IsDirty"/>) once one of <paramref name="fields"/> changes on the editor; its footer message
/// follows the editor's <c>ValidationMessage</c>.
/// </summary>
public sealed partial class WorkspaceSheet : ObservableObject
{
    private readonly IReadOnlySet<string> _fields;
    private readonly Func<string?> _message;

    /// <param name="editor">The editor view model (its fields are drawn by <c>Views/SiteWorkspaceSheetBody</c>).</param>
    /// <param name="fields">The editor's properties the user types in or picks: a change to one marks the sheet unsaved.</param>
    /// <param name="message">Reads the editor's validation message (shown in the sheet's footer).</param>
    public WorkspaceSheet(INotifyPropertyChanged editor, string title, string? lead, string primaryText, ICommand primary, ICommand cancel,
        IReadOnlySet<string> fields, Func<string?> message, IReadOnlyList<WorkspaceAction>? menu = null)
    {
        Editor = editor;
        Title = title;
        Lead = lead;
        PrimaryText = primaryText;
        PrimaryCommand = primary;
        CancelCommand = cancel;
        MenuActions = menu ?? Array.Empty<WorkspaceAction>();
        _fields = fields;
        _message = message;
        _messageText = message();
        editor.PropertyChanged += OnEditorChanged;
    }

    public INotifyPropertyChanged Editor { get; }
    public string Title { get; }
    public string? Lead { get; }
    public string PrimaryText { get; }
    public LucideIconKind PrimaryIcon => LucideIconKind.Save;
    public ICommand PrimaryCommand { get; }
    public ICommand CancelCommand { get; }

    /// <summary>The ⋯ menu: the record's destructive actions (Delete Contact, Delete Document).</summary>
    public IReadOnlyList<WorkspaceAction> MenuActions { get; }

    public bool HasMenu => MenuActions.Count > 0;

    /// <summary>A field changed since the sheet opened: closing asks first.</summary>
    [ObservableProperty] private bool _isDirty;

    /// <summary>The editor's validation message (the sheet's footer).</summary>
    [ObservableProperty] private string? _messageText;

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not { } name) return;
        if (name == "ValidationMessage") MessageText = _message();
        else if (_fields.Contains(name)) IsDirty = true;
    }

    /// <summary>The sheet closed: it stops listening to the editor.</summary>
    internal void Detach() => Editor.PropertyChanged -= OnEditorChanged;

    // The fields of each editor (as drawn by Views/SiteWorkspaceSheetBody.axaml).
    internal static readonly IReadOnlySet<string> SiteFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "Name", "FacilityName", "Al1", "Al2", "City", "Country", "State", "Zip", "Shortcode", "Owner", "Photo"
    };

    internal static readonly IReadOnlySet<string> UnitFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "Modality", "Make", "Model", "SerialNumber", "ModelNumber", "SoftwareVersion", "DetectorSerial", "TubeSerial", "Location", "Department", "Room", "LocalID", "RegulatedIn",
        "ServiceStatus", "SelectedInterval", "CustomIntervalMonths", "Owner", "ManufactureDate", "InstallDate", "AcceptanceTestDate",
        "ServiceContact", "ServiceContract", "Notes", "Photo"
    };

    internal static readonly IReadOnlySet<string> ContactFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "Name", "Role", "Phone", "Email", "Notes", "IsPrimary"
    };

    internal static readonly IReadOnlySet<string> DocumentFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "Title", "DocumentType", "DocumentDate", "ExpiryDate", "Notes", "FileDisplay"
    };

    internal static readonly IReadOnlySet<string> ServiceCallFields = new HashSet<string>(StringComparer.Ordinal)
    {
        "OpenedDate", "ClosedDate", "Vendor", "Description"
    };
}
