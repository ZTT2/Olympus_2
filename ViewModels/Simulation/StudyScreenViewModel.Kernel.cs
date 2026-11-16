using System;
using System.Collections.Generic;
using System.Linq;
using Olympus_2.Models.Simulation;
using Olympus_2.Services.Simulation;

namespace Olympus_2.ViewModels.Simulation;

/// <summary>The study screen's kernel pickers (steps 6.7 amended and 6.7f): the Reconstruct… dialog's, and the measured kernels both use.</summary>
public sealed partial class StudyScreenViewModel
{
    /// <summary>
    /// The wire-measured kernels of the study (its acquisition's and its reconstructions' fingerprints) by calibration key: a KernelPicker's
    /// readouts lose their "≈" for a kernel calibrated on this unit.
    /// </summary>
    internal IReadOnlyDictionary<string, MeasuredKernel> MeasuredKernels() =>
        KernelPickerViewModel.MeasuredFrom(Reconstructions.Select(r => ReconstructionSettings.FingerprintIn(r.ParametersJson)).Append(_stored?.FingerprintJson));

    /// <summary>The Reconstruct… dialog's KernelPicker, for the study's unit and recipe, starting at <paramref name="kernel"/>; null when the unit's kernels can't be read.</summary>
    private KernelPickerViewModel? ReconstructKernelPicker(SimulatedStudy study, StudySettings settings, string kernel)
    {
        try
        {
            var unit = SimulationRequestMapper.WithSetup(SimulationRequestMapper.Unit(study), settings);
            return new KernelPickerViewModel(unit, SimulationRequestMapper.RecipeFor(settings.Quality, settings.Physics), kernel, MeasuredKernels());
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
