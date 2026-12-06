using System;

namespace Olympus_2.Models.SimMed;

/// <summary>
/// An imaging provider that can send a study to a scanner console, where a person positions the patient and runs the scan (D269). The engine
/// asks it when the patient is on the table: a study it takes goes to the console then (the patient as they are on the table), and the
/// patient stays on the table, with the sim clock running, until the console's images come back or <see cref="ConsoleTimeout"/> passes.
/// Every other study runs as before (images when the scan ends, <see cref="SimImagingContract.TimeoutFor"/>).
/// </summary>
public interface ISimImagingConsole
{
    /// <summary>True when <paramref name="study"/> goes to the scanner console now.</summary>
    bool AtConsole(ImagingStudy study);

    /// <summary>How long the engine waits for the console's images before it records "no images yet".</summary>
    TimeSpan ConsoleTimeout { get; }

    /// <summary>A line for the run log about how the console made <paramref name="result"/> (the scan score, D270), or null.</summary>
    string? NoteFor(SimImagingResult result);
}
