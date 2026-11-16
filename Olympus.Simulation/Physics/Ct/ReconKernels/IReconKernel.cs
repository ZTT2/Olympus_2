namespace Olympus.Simulation.Physics.Ct.ReconKernels;

/// <summary>
/// A reconstruction kernel as a recipe asks for it (plan step 3.4b, decision P19): the name stored with the image and the text that
/// identifies its filter in a stage key. A generic kernel (<see cref="FbpKernel"/>: Ram-Lak, Hann, Shepp-Logan, Standard, Bone) is its
/// own filter window (<see cref="IKernelWindow"/>); a Siemens-style kernel (<see cref="SiemensStyleKernel"/>) is first calibrated to the
/// simulated unit (<see cref="KernelCalibrator"/>), whose result is the window.
/// </summary>
public interface IReconKernel
{
    /// <summary>The name stored with the image and in DICOM Convolution Kernel (ASCII), e.g. "Standard" or "Br40f-style".</summary>
    string Name { get; }

    /// <summary>Stage-key text: every parameter of the kernel that changes its filter (for a Siemens-style kernel, before calibration).</summary>
    string KeyText();
}

/// <summary>The apodisation window A(f) of a kernel ready to filter with: <see cref="RampFilter"/> multiplies the ramp by it.</summary>
public interface IKernelWindow
{
    /// <summary>Window gain at <paramref name="cyclesPerMm"/> (at the isocentre) for parallel sampling with Nyquist frequency <paramref name="nyquistCyclesPerMm"/>.</summary>
    double WindowGain(double cyclesPerMm, double nyquistCyclesPerMm);
}
