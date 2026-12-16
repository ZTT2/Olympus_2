using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;

namespace Olympus_2.ViewModels;

/// <summary>One report in the list of Administration › Maintenance.</summary>
public sealed class ProblemReportRow(ProblemReport report)
{
    public ProblemReport Report { get; } = report;
    public string Title => Report.Body.Split('\n', 2)[0].Trim();
    public string SentText => $"{Report.Sender} · {Report.CreatedAt:g}" + (Report.Page.Length > 0 ? " · " + Report.Page : "");
    public bool IsDone => !Report.IsOpen;
    public string DoneText => Report.DoneAt is { } at ? $"Done {at:d}" : "";
}

/// <summary>Administration › Maintenance › Problem Reports (Q23): what staff reported; an administrator reads it, marks it done and deletes it.</summary>
/// <param name="confirm">Asks before a delete: title, text, button, what to do on yes.</param>
public sealed partial class ProblemReportsViewModel(Action<string, string, string, Action> confirm) : ViewModelBase
{
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasRows), nameof(HasNoRows), nameof(CountText))] private IReadOnlyList<ProblemReportRow> _rows = [];

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasSelected), nameof(DoneButtonText))] private ProblemReportRow? _selected;

    [ObservableProperty] private Bitmap? _picture;

    [ObservableProperty] private string? _message;

    public bool HasRows => Rows.Count > 0;
    public bool HasNoRows => Rows.Count == 0;
    public bool HasSelected => Selected is not null;
    public string DoneButtonText => Selected?.IsDone == true ? "Open Again" : "Mark Done";

    public string CountText => Rows.Count(r => !r.IsDone) switch { 0 => "None open", var n => $"{n} open" };

    public void Load()
    {
        var id = Selected?.Report.Id;
        IReadOnlyList<ProblemReportRow> rows = [];
        Message = Attempt(() => rows = ProblemReports.All().Select(r => new ProblemReportRow(r)).ToList(), "Could not read the problem reports.");
        Rows = rows;
        Selected = rows.FirstOrDefault(r => r.Report.Id == id);
    }

    partial void OnSelectedChanged(ProblemReportRow? value)
    {
        var old = Picture;
        Picture = null;
        old?.Dispose();
        if (value?.Report.HasPicture != true) return;
        Message = Attempt(() =>
        {
            if (ProblemReports.Picture(value.Report.Id) is not { } png) return;
            using var stream = new MemoryStream(png);
            Picture = new Bitmap(stream);
        }, "Could not read the picture.");
    }

    [RelayCommand]
    private void ToggleDone()
    {
        if (Selected is not { } row) return;
        if (Attempt(() => ProblemReports.SetDone(row.Report.Id, !row.IsDone), "Could not change the report.") is { } failed) Message = failed;
        else Load();
    }

    [RelayCommand]
    private void Delete()
    {
        if (Selected is not { } row) return;
        confirm("Delete this problem report?", "The report goes with its log lines and picture, on every computer of this practice. This can't be undone.", "Delete Report", () =>
        {
            if (Attempt(() => ProblemReports.Delete(row.Report.Id), "Could not delete the report.") is { } failed) Message = failed;
            else Load();
        });
    }
}
