using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.Input;
using Olympus_2.Models;
using Olympus_2.Services;

namespace Olympus_2.ViewModels;

/// <summary>What filling readings from a meter file did: fields filled, names that matched nothing, and readings refused for their unit.</summary>
public sealed record MeterFill(int Filled, IReadOnlyList<string> Unmatched, IReadOnlyList<string> Refused)
{
    /// <summary>The filled count and unmatched names, for callers that don't look at refusals.</summary>
    public void Deconstruct(out int filled, out IReadOnlyList<string> unmatched) => (filled, unmatched) = (Filled, Unmatched);
}

// The testing dialog's meter file import (Data menu › Import meter file…).
public partial class TestSessionEditorViewModel
{
    /// <summary>Reads a CSV exported by the dosimeter's software and fills the matching readings.</summary>
    [RelayCommand]
    private async Task ImportMeterFile(Control? anchor)
    {
        if (!CanEdit || TopLevel.GetTopLevel(anchor) is not { } top) return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Import meter readings (CSV)",
            AllowMultiple = false,
            FileTypeFilter = new[] { ExportService.CsvFile }
        });
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync();
            using var reader = new System.IO.StreamReader(stream);
            var text = await reader.ReadToEndAsync();
            InfoMessage = MeterImportMessage(text, files[0].Name);
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            ValidationMessage = $"Could not read the file: {e.Message}";
        }
    }

    /// <summary>
    /// Fills the readings of a meter file's text and says what happened: how many were filled, the file's warnings, the
    /// names that matched nothing and each reading not filled because of its unit, with the reason.
    /// </summary>
    public string MeterImportMessage(string text, string fileName)
    {
        var parsed = MeterImport.Parse(text);
        var fill = ApplyReadings(parsed.Readings);
        var notes = parsed.Warnings
            .Concat(fill.Unmatched.Count == 0 ? Array.Empty<string>() : new[] { "Not matched: " + string.Join(", ", fill.Unmatched) })
            .Concat(fill.Refused.Select(r => r + "."));
        return $"Filled {fill.Filled.Plural("reading")} from {fileName}." +
               (notes.Any() ? " " + string.Join(" ", notes) : "");
    }

    /// <summary>
    /// Puts meter readings into the matching fields: a reading whose name matches a field's label fills that field;
    /// otherwise one that matches a test's name fills the test when it has a single reading. A reading whose unit
    /// differs from the field's is converted within its prefix family (2.01 mGy into a µGy field is 2010) or, for a
    /// different quantity, another unit system or a unit not recognised, refused and listed with the reason
    /// (<see cref="MeasurementUnits"/>). Only one side with a unit fills as before.
    /// </summary>
    public MeterFill ApplyReadings(IEnumerable<MeterReading> readings)
    {
        var filled = 0;
        var unmatched = new List<string>();
        var refused = new List<string>();
        foreach (var reading in readings)
        {
            if (reading.Value is not { } value)
            {
                unmatched.Add(reading.Name);
                continue;
            }

            var input = Tests.SelectMany(t => t.Inputs).FirstOrDefault(i => i.IsNumeric &&
                            string.Equals(i.Label, reading.Name, StringComparison.OrdinalIgnoreCase))
                        ?? Tests.Where(t => string.Equals(t.Name, reading.Name, StringComparison.OrdinalIgnoreCase))
                            .Select(t => t.Inputs.Count(i => i.IsNumeric) == 1 ? t.Inputs.First(i => i.IsNumeric) : null)
                            .FirstOrDefault(i => i is not null);
            if (input is null)
            {
                unmatched.Add(reading.Name);
                continue;
            }

            var check = MeasurementUnits.Compare(reading.Unit, input.Unit);
            var converted = 0m;
            if (check.Fit == UnitFit.Refuse || (check.Fit == UnitFit.Convert && !MeasurementUnits.TryShift(value, check.Shift, out converted)))
            {
                refused.Add(MeasurementUnits.Refusal(input.Label, check, reading.Unit!, input.Unit!));
                continue;
            }

            // The first empty reading of the input. A multi-reading input with none empty is reported as unmatched and left as it is.
            var target = input.FirstEmptyReading() ?? (input.Readings.Count == 1 ? input.Readings[0] : null);
            if (target is null)
            {
                unmatched.Add(reading.Name);
                continue;
            }

            target.Value = check.Fit == UnitFit.Convert
                ? MeasurementUnits.Format(converted, CultureInfo.CurrentCulture)
                : value.ToString(CultureInfo.CurrentCulture);
            filled++;
        }

        return new MeterFill(filled, unmatched, refused);
    }
}
