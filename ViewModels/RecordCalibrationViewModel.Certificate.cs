using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Models.Testing;
using Olympus_2.Services;
using Olympus_2.Services.Assistant;

namespace Olympus_2.ViewModels;

/// <summary>One value found on the certificate, with its Use tick (B3.24) and, for a serial number that is not the instrument's, a warning.</summary>
public sealed partial class CertificateFindingRow(CertificateFinding finding, string? warning) : ObservableObject
{
    public CertificateFinding Finding { get; } = finding;

    /// <summary>
    /// Ticked: Use These fills its field. A row with a warning starts unticked, and so do the calibration coefficient and the beam-quality
    /// factors: they change every later dose, so the physicist ticks them after checking them against the certificate.
    /// </summary>
    [ObservableProperty] private bool _isUsed = warning is null && finding.Field is not (CertificateField.SerialNumber or CertificateField.CalibrationFactor or CertificateField.QualityFactors);

    public string Label => Finding.Label;
    public string Value => Finding.Field == CertificateField.QualityFactors ? FactorsText(Finding.Value) : Finding.Value;
    public string PageText => Finding.PageText;
    public string Snippet => Finding.Snippet;
    public string? Warning { get; } = warning ?? finding.Note;
    public bool HasWarning => Warning is not null;

    /// <summary>A serial number only checks the certificate is this instrument's: nothing to fill.</summary>
    public bool CanUse => Finding.Field != CertificateField.SerialNumber;

    /// <summary>"4 qualities, 50 to 120 kV: 1.004 to 1.018".</summary>
    internal static string FactorsText(string stored)
    {
        var factors = InstrumentCorrections.ParseQualityFactors(stored);
        if (factors.Count == 0) return stored;
        var c = CultureInfo.CurrentCulture;
        return $"{factors.Count.Plural("voltage")}, {factors.Min(f => f.Kvp).ToString("0", c)} to {factors.Max(f => f.Kvp).ToString("0", c)} kV: " +
               $"{factors.Min(f => f.Factor).ToString("0.000#", c)} to {factors.Max(f => f.Factor).ToString("0.000#", c)}";
    }
}

/// <summary>
/// Read the calibration certificate (B3.24, b2 #15) on Record Calibration: choosing (or dropping) a PDF certificate reads it by rules; each
/// value found is listed with its page for review, and Use These fills the ticked ones into the form, which is still saved by hand.
/// Read with Claude (only with a key on this computer) adds the assistant's reading to the list. The beam-quality factors, when used,
/// replace the instrument's on save.
/// </summary>
public partial class RecordCalibrationViewModel
{
    /// <summary>The most pages read from a certificate.</summary>
    public const int MaxCertificatePages = 12;

    public ObservableCollection<CertificateFindingRow> Findings { get; } = [];

    public bool HasFindings => Findings.Count > 0;

    /// <summary>"Found 6 values on the certificate. Tick the ones to use." or why nothing was read; empty before a PDF is chosen.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasCertificateMessage))]
    private string _certificateMessage = string.Empty;

    public bool HasCertificateMessage => CertificateMessage.Length > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(CanReadWithClaude))]
    private bool _isReadingCertificate;

    /// <summary>The beam-quality factors, one voltage per line ("70 kVp 1.012"); empty keeps the instrument's.</summary>
    [ObservableProperty] private string? _qualityFactorsText;

    private IReadOnlyList<string>? _certificatePages;

    /// <summary>Read with Claude shows: a certificate with text, a key on this computer, and no reading running.</summary>
    public bool CanReadWithClaude => _certificatePages is { Count: > 0 } && ClaudeClient.HasKey && !IsReadingCertificate;

    partial void OnCertificateFileChanged(string? value)
    {
        Findings.Clear();
        _certificatePages = null;
        CertificateMessage = string.Empty;
        OnPropertyChanged(nameof(HasFindings));
        OnPropertyChanged(nameof(CanReadWithClaude));
        if (value is not null && string.Equals(Path.GetExtension(value), ".pdf", StringComparison.OrdinalIgnoreCase)) _ = ReadCertificateAsync(value);
    }

    /// <summary>Reads the certificate's text off the UI thread and lists what the rules find in it.</summary>
    internal async Task ReadCertificateAsync(string path)
    {
        IsReadingCertificate = true;
        try
        {
            IReadOnlyList<string> pages = [];
            var failure = await AttemptAsync(async () =>
                pages = await Task.Run(() => PdfText.PageTexts(File.ReadAllBytes(path), MaxCertificatePages, out _)), "Could not read the certificate's text.");
            if (CertificateFile != path) return;   // another file was chosen meanwhile
            if (failure is not null)
            {
                CertificateMessage = failure;
                return;
            }

            ShowCertificate(pages, CalibrationCertificateReader.Read(pages));
        }
        finally
        {
            IsReadingCertificate = false;
        }
    }

    /// <summary>Lists <paramref name="findings"/> for review (tests call this with page texts of their own).</summary>
    internal void ShowCertificate(IReadOnlyList<string> pages, IReadOnlyList<CertificateFinding> findings)
    {
        _certificatePages = pages;
        OnPropertyChanged(nameof(CanReadWithClaude));
        if (pages.All(p => string.IsNullOrWhiteSpace(p)))
        {
            CertificateMessage = "This certificate has no text to read (a scan). Enter the values by hand.";
            return;
        }

        AddFindings(findings);
        CertificateMessage = Findings.Count == 0
            ? "Nothing on this certificate was recognised. Enter the values by hand" + (ClaudeClient.HasKey ? " or try Read with Claude." : ".")
            : $"Found {Findings.Count.Plural("value")} on the certificate. Check each against its page, tick the ones to use, then Use These.";
    }

    private void AddFindings(IEnumerable<CertificateFinding> findings)
    {
        foreach (var finding in findings)
        {
            if (Findings.Any(r => r.Finding.Field == finding.Field && r.Finding.Value == finding.Value && r.Finding.Qualifier == finding.Qualifier)) continue;
            string? warning = null;
            if (finding.Field == CertificateField.SerialNumber && !string.IsNullOrWhiteSpace(Instrument.SerialNumber) &&
                !SameSerial(finding.Value, Instrument.SerialNumber))
                warning = $"The certificate's serial number is not this instrument's ({Instrument.SerialNumber}). Is it the right certificate?";
            if (finding.Field == CertificateField.CalibrationFactor && Instrument.CalibrationCoefficient is { } old && Leading(finding.Value) is { } now && old != 0 &&
                Math.Abs((now - old) / old * 100) > InstrumentCalibrations.FactorChangeLimitPercent)
                warning = $"{((now - old) / old * 100).ToString("+0.0;−0.0", CultureInfo.CurrentCulture)} % from the instrument's coefficient: above the {InstrumentCalibrations.FactorChangeLimitPercent:0} % drift limit.";
            // the assistant's second reading of a field: shown, but the first one stays ticked
            var row = new CertificateFindingRow(finding, warning);
            if (Findings.Any(r => r.Finding.Field == finding.Field)) row.IsUsed = false;
            Findings.Add(row);
        }

        OnPropertyChanged(nameof(HasFindings));
    }

    private static bool SameSerial(string a, string b) =>
        string.Equals(new string(a.Where(char.IsLetterOrDigit).ToArray()), new string(b.Where(char.IsLetterOrDigit).ToArray()), StringComparison.OrdinalIgnoreCase);

    private static double? Leading(string text) =>
        double.TryParse(text.Split(' ')[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

    /// <summary>Asks the Claude assistant to read the certificate too; its values join the list, marked Claude.</summary>
    [RelayCommand]
    private async Task ReadWithClaude()
    {
        if (!CanReadWithClaude || _certificatePages is not { } pages) return;
        IsReadingCertificate = true;
        try
        {
            List<CertificateFinding> read = [];
            var failure = await AttemptAsync(async () => read = await CertificateAssistant.ReadAsync(pages), "Claude could not read the certificate. The rules' values are still here.");
            if (failure is not null)
            {
                CertificateMessage = failure;
                return;
            }

            var before = Findings.Count;
            AddFindings(read);
            CertificateMessage = $"Claude added {(Findings.Count - before).Plural("value")}. Check each against the certificate before you use it.";
        }
        finally
        {
            IsReadingCertificate = false;
        }
    }

    /// <summary>Fills the ticked values into the form; nothing is saved until Save.</summary>
    [RelayCommand]
    private void UseFindings()
    {
        if (Findings.Where(r => r.IsUsed && r.CanUse).GroupBy(r => r.Finding.Field).FirstOrDefault(g => g.Count() > 1) is { } twice)
        {
            CertificateMessage = $"Tick one {twice.First().Finding.Label.Split(" · ")[0].ToLowerInvariant()} only: {twice.Count()} are ticked.";
            return;
        }
        var used = 0;
        foreach (var row in Findings.Where(r => r.IsUsed && r.CanUse))
        {
            var v = row.Finding.Value;
            switch (row.Finding.Field)
            {
                case CertificateField.CalibrationDate when Day(v) is { } d: CalibrationDate = d; break;
                case CertificateField.DueDate when Day(v) is { } d: CalibrationDue = d; break;
                case CertificateField.CertificateNumber: CertificateNumber = v; break;
                case CertificateField.Laboratory: CalibratedBy = v; break;
                case CertificateField.CalibrationFactor: FactorText = Leading(v)?.ToString("R", CultureInfo.CurrentCulture) ?? v; break;
                case CertificateField.Uncertainty: UncertaintyLines = v; break;
                case CertificateField.Coverage: CoverageText = v; break;
                case CertificateField.QualityFactors: QualityFactorsText = InstrumentCorrections.QualityFactorLines(InstrumentCorrections.ParseQualityFactors(v)); break;
                default: continue;
            }
            used++;
        }

        CertificateMessage = used == 0 ? "Tick the values to use first." : $"{used.Plural("value")} filled in. Check the form, then Save.";
    }

    private static DateTime? Day(string iso) =>
        DateTime.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    /// <summary>Gives the instrument the beam-quality factors when the form has them and they differ (after the calibration is recorded).</summary>
    private string? SaveQualityFactors()
    {
        if (string.IsNullOrWhiteSpace(QualityFactorsText) || Instrument.Id is not { } id) return null;
        var (factors, problem) = InstrumentCorrections.ReadQualityFactorLines(QualityFactorsText);
        if (problem is not null) return problem;
        var stored = InstrumentCorrections.FormatQualityFactors(factors);
        return Attempt(() =>
        {
            if (InstrumentManager.GetInstrument(id) is not { } current || current.QualityFactors == stored) return;
            current.QualityFactors = stored;
            InstrumentManager.Save(current);
        }, "The calibration is recorded, but the beam-quality factors could not be saved.");
    }

    /// <summary>The factors text reads, or why not (checked before anything is saved).</summary>
    private string? QualityFactorsProblem() =>
        string.IsNullOrWhiteSpace(QualityFactorsText) ? null : InstrumentCorrections.ReadQualityFactorLines(QualityFactorsText).Problem;
}
