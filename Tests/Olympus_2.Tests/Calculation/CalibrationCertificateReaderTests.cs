using System;
using System.Linq;
using Olympus_2.Models.Testing;
using Olympus_2.Services;

namespace Olympus_2.Tests.Calculation;

/// <summary>B3.24: reading a calibration certificate's text by rules, and the assistant's answer.</summary>
public class CalibrationCertificateReaderTests
{
    private const string Radcal = """
        Radcal Calibration Laboratory
        Certificate of Calibration
        Certificate No. 26-11873
        Model 10X6-6 ion chamber, S/N 06-3352
        Date of Calibration: 21 Nov 2026
        Recommended recalibration date: November 21, 2027
        Air kerma calibration coefficient N_K = 4.83E+07 Gy/C
        Beam quality   HVL (mm Al)   kQ
        RQR 3   1.78   1.018
        RQR 5   2.58   1.012
        RQR 8 (100 kV)   3.97   1.006
        RQR 9   5.00   1.004
        Expanded uncertainty of the coefficient: 2.1 % (k = 2)
        """;

    private static string Value(CertificateField field) =>
        CalibrationCertificateReader.Read([Radcal]).Single(f => f.Field == field).Value;

    [Fact]
    public void A_certificate_gives_its_dates_number_serial_lab_and_coefficient()
    {
        Assert.Equal("2026-11-21", Value(CertificateField.CalibrationDate));
        Assert.Equal("2027-11-21", Value(CertificateField.DueDate));
        Assert.Equal("26-11873", Value(CertificateField.CertificateNumber));
        Assert.Equal("06-3352", Value(CertificateField.SerialNumber));
        Assert.Equal("Radcal Calibration Laboratory", Value(CertificateField.Laboratory));
        Assert.Equal("4.830E+07 Gy/C", Value(CertificateField.CalibrationFactor));
        Assert.Equal("2.1 %", Value(CertificateField.Uncertainty));
        Assert.Equal("2", Value(CertificateField.Coverage));
        Assert.Equal(1, CalibrationCertificateReader.Read([Radcal]).First().Page);
    }

    [Fact]
    public void Beam_qualities_become_voltages_and_the_factor_is_not_the_hvl()
    {
        // IEC 61267: RQR 3 = 50 kV, RQR 5 = 70 kV, RQR 8 = 100 kV, RQR 9 = 120 kV
        Assert.Equal("50=1.018;70=1.012;100=1.006;120=1.004", Value(CertificateField.QualityFactors));
        Assert.Equal(70, CalibrationCertificateReader.KvOf("RQR", 5));
        Assert.Equal(28, CalibrationCertificateReader.KvOf("RQR-M", 2));
        Assert.Null(CalibrationCertificateReader.KvOf("RQT", 3));
        Assert.Equal(("", 80d, 1.005), CalibrationCertificateReader.QualityFactor("80 kVp   2.85 mm Al   1.005"));
        Assert.Null(CalibrationCertificateReader.QualityFactor("Chamber volume 6.0 cc"));
    }

    [Theory]
    [InlineData("2026-03-04", true, 2026, 3, 4)]
    [InlineData("03/04/2026", true, 2026, 3, 4)]
    [InlineData("03/04/2026", false, 2026, 4, 3)]
    [InlineData("21/11/2026", true, 2026, 11, 21)]
    [InlineData("21.11.2026", true, 2026, 11, 21)]
    [InlineData("4-Mar-26", true, 2026, 3, 4)]
    [InlineData("March 4, 2026", true, 2026, 3, 4)]
    public void Dates_in_the_usual_forms_are_read(string text, bool us, int y, int m, int d) =>
        Assert.Equal(new DateTime(y, m, d), CalibrationCertificateReader.FirstDate(text, us));

    [Fact]
    public void A_value_on_a_later_page_keeps_its_page_and_a_due_date_on_the_next_line_is_read()
    {
        var findings = CalibrationCertificateReader.Read(["Cover page", "Calibration due:\n2027-01-15"]);
        var due = findings.Single(f => f.Field == CertificateField.DueDate);
        Assert.Equal("2027-01-15", due.Value);
        Assert.Equal("p.2", due.PageText);
    }

    [Fact]
    public void The_assistant_answer_keeps_known_fields_with_valid_values()
    {
        const string answer = """
            [{"key":"calibrationDate","value":"2026-11-21","page":1,"evidence":"Date of Calibration: 21 Nov 2026"},
             {"key":"dueDate","value":"next year","page":1},
             {"key":"qualityFactors","value":"70=1.012;100=1.006","page":2},
             {"key":"favouriteColour","value":"teal"}]
            """;
        var findings = CertificateAssistant.ParseText(answer);
        Assert.Equal(2, findings.Count);
        Assert.All(findings, f => Assert.Equal("Claude", f.Source));
        Assert.Equal("70=1.012;100=1.006", findings.Single(f => f.Field == CertificateField.QualityFactors).Value);
        Assert.Contains("Read this calibration certificate", CertificateAssistant.Prompt(["page text"]));
    }

    [Fact]
    public void The_factor_is_read_from_the_column_under_the_kQ_header()
    {
        var findings = CalibrationCertificateReader.Read(["Beam quality   kV   Ratio   kQ\nRQR 5   70   0.985   1.012\nRQR 8   100   0.990   1.006"]);

        Assert.Equal("70=1.012;100=1.006", findings.Single(f => f.Field == CertificateField.QualityFactors).Value);
    }

    [Fact]
    public void Factors_of_two_beam_series_are_listed_apart_with_a_note()
    {
        var findings = CalibrationCertificateReader.Read(["RQR 5   2.58   1.012\nRQA 5   6.80   1.025"])
            .Where(f => f.Field == CertificateField.QualityFactors).ToList();

        Assert.Equal(2, findings.Count);
        Assert.Equal(["RQR", "RQA"], findings.Select(f => f.Qualifier));
        Assert.Equal("70=1.012", findings[0].Value);
        Assert.All(findings, f => Assert.Contains("RQR and RQA", f.Note, StringComparison.Ordinal));
    }

    [Fact]
    public void Several_coefficients_are_each_listed_with_their_quality()
    {
        var findings = CalibrationCertificateReader.Read(["RQR 5 calibration coefficient 4.83E+07 Gy/C\nRQA 5 calibration coefficient 4.91E+07 Gy/C"])
            .Where(f => f.Field == CertificateField.CalibrationFactor).ToList();

        Assert.Equal(["Calibration factor · RQR 5", "Calibration factor · RQA 5"], findings.Select(f => f.Label));
    }

    [Theory]
    [InlineData("Expanded uncertainty: 2.1 % (k = 2) at a confidence level of 95 %", "2.1")]
    [InlineData("The uncertainty is stated at the 95 % confidence level", null)]
    [InlineData("Uncertainty of the reading: 25 %", null)]
    public void An_uncertainty_is_not_a_confidence_level_or_above_20_percent(string line, string? expected) =>
        Assert.Equal(expected, CalibrationCertificateReader.Uncertainty(line));

    [Fact]
    public void A_calibration_and_a_due_date_on_one_line_are_both_read()
    {
        var findings = CalibrationCertificateReader.Read(["Calibration date: 2026-11-21     Due date: 2027-11-21"]);

        Assert.Equal("2026-11-21", findings.Single(f => f.Field == CertificateField.CalibrationDate).Value);
        Assert.Equal("2027-11-21", findings.Single(f => f.Field == CertificateField.DueDate).Value);
    }

    [Theory]
    [InlineData("8.1 x 10^6", 8.1e6)]
    [InlineData("8.1 × 10^-3", 8.1e-3)]
    [InlineData("1,012", 1.012)]
    public void Numbers_in_the_forms_certificates_print(string text, double expected) =>
        Assert.Equal(expected, CalibrationCertificateReader.Number(text)!.Value, precision: 12);
}
