#!/usr/bin/env python3
"""Turn one axial CT DICOM series into an Olympus voxel phantom (.ovox, see Olympus.Simulation/Phantoms/Voxel/OvoxFormat.cs).

Phantom frame: +x the display right for head-first supine (= DICOM LPS +x), +y anterior (= -LPS y), +z towards the head (= LPS z).
In-plane the reconstruction centre becomes the phantom origin, so the default placement puts the source scan's isocentre on the
simulated one; z keeps the source's table coordinates (the like-for-like check simulates the source's own slice positions).
Padding and anything below -1000 HU become air (-1000); the grid is cropped to what is not air (body, head holder and table, or only the
patient with --strip-supports), plus a margin.

Needs: pydicom, numpy, brotli (pylibjpeg for compressed series; scipy for --strip-supports).
"""
import argparse, glob, hashlib, json, os, struct, sys

import brotli
import numpy as np
import pydicom

AIR = -1000


def load_series(folder):
    files = [f for f in glob.glob(os.path.join(folder, "*")) if os.path.isfile(f)]
    ds = [pydicom.dcmread(f) for f in files]
    ds = [d for d in ds if "PixelData" in d]
    if not ds:
        sys.exit(f"no images in {folder}")
    iop = np.array([float(v) for v in ds[0].ImageOrientationPatient])
    if not np.allclose(iop, [1, 0, 0, 0, 1, 0], atol=1e-3):
        sys.exit(f"only plain axial series are supported (orientation {iop})")  # tilted or oblique: would need resampling
    if float(ds[0].get("GantryDetectorTilt", 0) or 0) != 0:
        sys.exit("gantry tilt is not supported")
    ds.sort(key=lambda d: float(d.ImagePositionPatient[2]))
    z = np.array([float(d.ImagePositionPatient[2]) for d in ds])
    dz = np.diff(z)
    if len(ds) > 1 and (dz.min() <= 0 or dz.max() - dz.min() > 1e-3):
        sys.exit(f"slices are not evenly spaced (steps {np.unique(np.round(dz, 3))})")
    px = [float(v) for v in ds[0].PixelSpacing]  # row spacing (y), column spacing (x)
    vol = np.empty((len(ds), ds[0].Rows, ds[0].Columns), dtype=np.float32)
    for k, d in enumerate(ds):
        a = d.pixel_array.astype(np.float32)
        pad = d.get("PixelPaddingValue")
        hu = a * float(d.RescaleSlope) + float(d.RescaleIntercept)
        if pad is not None:
            hu[a == pad] = AIR
        vol[k] = hu
    return ds, vol, px, (float(dz[0]) if len(ds) > 1 else float(ds[0].SliceThickness))


def deblur(vol, dx, dy, sigma, lam, mtf=None):
    """Wiener deconvolution of the source's in-plane blur (a Gaussian of sigma mm, or a generalised-Gaussian MTF (f50 lp/cm, a)),
    slice by slice; G(0) = 1, so mean CT numbers are kept. Air stays air."""
    ny, nx = vol.shape[1:]
    fy, fx = np.fft.fftfreq(ny, dy), np.fft.rfftfreq(nx, dx)
    f2 = fy[:, None] ** 2 + fx[None, :] ** 2
    if mtf:
        f50, a = mtf
        h = np.exp(-np.log(2) * (np.sqrt(f2) * 10 / f50) ** a)  # cycles/mm -> lp/cm
    else:
        h = np.exp(-2 * np.pi ** 2 * sigma ** 2 * f2)
    g = (h / (h * h + lam * (1 - h * h))).astype(np.float32)
    out = np.empty_like(vol)
    for k in range(vol.shape[0]):
        out[k] = np.fft.irfft2(np.fft.rfft2(vol[k]) * g, s=(ny, nx))
    out[vol <= AIR + 0.5] = AIR  # padding and outside air: no ringing into the field edge
    return out


def strip_supports(vol, dx, dy, threshold=-400.0, erode_mm=1.5, rim_mm=2.0):
    """Keep only the patient: the largest 3-D connected part above `threshold` HU after an in-plane erosion of `erode_mm` (which cuts thin
    bridges where a head holder, pad or table touches the skin), grown back by the erosion within the original mask plus `rim_mm`, with
    its enclosed air (sinuses, airways, ear canals) filled per slice. Everything else becomes air. Returns the new volume and the number
    of voxels changed. Needs scipy."""
    from scipy import ndimage
    px = min(dx, dy)
    cross = np.zeros((1, 3, 3), bool)
    cross[0, 1, :] = cross[0, :, 1] = True  # in-plane only: z neighbours stay connected
    body = vol > threshold
    e = max(0, int(round(erode_mm / px)))
    core = ndimage.binary_erosion(body, cross, iterations=e) if e else body
    lab, n = ndimage.label(core)
    if n == 0:
        return vol, 0
    sizes = np.bincount(lab.ravel())
    sizes[0] = 0
    keep = lab == sizes.argmax()
    if e:
        keep = ndimage.binary_dilation(keep, cross, iterations=e) & body  # back to the skin, not into what was cut off
    keep = np.stack([ndimage.binary_fill_holes(s) for s in keep])
    r = max(1, int(round(rim_mm / px)))
    keep = ndimage.binary_dilation(keep, cross, iterations=r)  # the skin's partial-volume rim (below the threshold) stays
    out = np.where(keep, vol, np.asarray(AIR, vol.dtype))
    return out, int(np.count_nonzero(out != vol))


def noise_sigma(vol):
    """The source's noise SD per slice, HU: soft tissue's second difference along z (anatomy mostly cancels over 0.6 mm, unlike an
    in-plane high-pass, which reads face and sulci as noise), outliers clipped at 3 x MAD, corrected for the noise's own correlation
    between neighbouring slices (helical z-interpolation; measured in mid-brain), then smoothed along z."""
    from scipy import ndimage
    g = ndimage.gaussian_filter(vol, (0, 3, 3))
    soft = ndimage.binary_erosion((g > -100) & (g < 100), np.ones((1, 3, 3), bool), iterations=4)
    s = ndimage.gaussian_filter(vol, (1, 3, 3))
    brain = ndimage.binary_erosion((s > 20) & (s < 50), np.ones((1, 3, 3), bool), iterations=4)
    nz = vol.shape[0]
    cs = []
    for k in range(1, nz - 2):
        m = brain[k] & brain[k + 1] & brain[k + 2]
        if m.sum() > 5000:
            hp = [vol[j] - ndimage.gaussian_filter(vol[j], 4) for j in (k, k + 1, k + 2)]
            cs.append((np.corrcoef(hp[0][m], hp[1][m])[0, 1], np.corrcoef(hp[0][m], hp[2][m])[0, 1]))
    c1, c2 = np.median(cs, axis=0) if cs else (0.0, 0.0)
    f = np.sqrt(1.5 - 2 * c1 + 0.5 * c2)  # SD of n - (n- + n+)/2 over SD of n, for correlations c1 (next slice) and c2 (two away)
    sig = np.full(nz, np.nan)
    for k in range(1, nz - 1):
        m = soft[k] & soft[k - 1] & soft[k + 1]
        if m.sum() > 2000:
            d = (vol[k] - 0.5 * (vol[k - 1] + vol[k + 1]))[m]
            mad = 1.4826 * np.median(np.abs(d - np.median(d)))
            sig[k] = d[np.abs(d - np.median(d)) < 3 * mad].std() / f
    sig[np.isnan(sig)] = np.nanmedian(sig) if np.isfinite(sig).any() else 10.0
    return ndimage.median_filter(sig, 9, mode="nearest"), (c1, c2)


def denoise_nlm(vol, h_factor=0.8, patch=5, distance=6, keep_below_px=0.0):
    """Removes the source scan's own noise (it would otherwise add to the simulated noise): 2.5-D non-local means, each slice
    denoised with its two neighbours in the patch comparison (helical thin slices share noise along z), h = h_factor x the slice's
    noise sigma (`noise_sigma`). h 0.8: what it removes looks like noise; from 1.0 sulci and the falx start to show in what it
    removes (CQ500-CT-98, D180). NLM alone also averages away low-contrast sulci (1-3 lp/cm kept only 0.70 of the real total at
    5 mm), so with `keep_below_px` > 0 the band below a Gaussian of that sigma (px) is kept from the source and only the band
    above it is taken from the NLM (1.3 px: 0.91, as without any denoise; D181). Air stays air. Returns the volume and the
    per-slice sigmas. Needs scipy, scikit-image."""
    from scipy import ndimage
    from skimage.restoration import denoise_nl_means
    sig, _ = noise_sigma(vol)
    out = vol.copy()
    for k in range(vol.shape[0]):
        stack = np.stack([vol[max(k - 1, 0)], vol[k], vol[min(k + 1, vol.shape[0] - 1)]], axis=-1)
        d = denoise_nl_means(stack, patch_size=patch, patch_distance=distance, h=h_factor * sig[k], sigma=sig[k],
                             fast_mode=True, channel_axis=-1, preserve_range=True)[..., 1]
        if keep_below_px > 0:
            d = ndimage.gaussian_filter(vol[k], keep_below_px) + d - ndimage.gaussian_filter(d, keep_below_px)
        out[k] = d
    out[vol <= AIR + 0.5] = AIR
    return out, sig


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("series", help="folder holding one DICOM series")
    p.add_argument("out", help=".ovox file to write")
    p.add_argument("--key", required=True)
    p.add_argument("--version", type=int, default=1)
    p.add_argument("--source", required=True, help="where the scan came from (dataset, case, series)")
    p.add_argument("--licence", required=True)
    p.add_argument("--margin-mm", type=float, default=5.0)
    p.add_argument("--deblur-sigma-mm", type=float, default=0.0,
                   help="in-plane Gaussian blur of the source scanner to deconvolve (the simulation adds its own): 0.55 for a GE STANDARD head "
                        "kernel, measured on CQ500-CT-98 (the real 5 mm series against the simulation of its thin series)")
    p.add_argument("--deblur-mtf", default="",
                   help="the source scanner's in-plane MTF to deconvolve, as a generalised Gaussian 'f50,a' (lp/cm): "
                        "exp(-ln2 (f/f50)^a). GE STANDARD head: 3.906,2.475 (CQ500-CT-98 skin-air edges, D171). Overrides --deblur-sigma-mm")
    p.add_argument("--deblur-lambda", type=float, default=0.01, help="Wiener regularisation of the deblur")
    p.add_argument("--strip-supports", action="store_true",
                   help="keep only the patient (largest connected part): head holder, pads and table become air (before the deblur)")
    p.add_argument("--strip-threshold-hu", type=float, default=-400.0)
    p.add_argument("--strip-erode-mm", type=float, default=1.5, help="in-plane erosion that cuts thin bridges between patient and holder")
    p.add_argument("--denoise-nlm", type=float, default=0.0,
                   help="remove the source's noise (2.5-D non-local means, h = this x the noise sigma; 0.8 for CQ500-CT-98), after the strip, "
                        "before the deblur")
    p.add_argument("--denoise-keep-below-px", type=float, default=0.0,
                   help="keep the source below a Gaussian of this sigma (px) and denoise only above it, so sulci keep their contrast (1.3, D181)")
    a = p.parse_args()

    ds, vol, (dy, dx), dz = load_series(a.series)
    stripped = 0
    if a.strip_supports:
        vol, stripped = strip_supports(vol, dx, dy, a.strip_threshold_hu, a.strip_erode_mm)
        print(f"supports stripped: {stripped} voxels set to air")
    if a.denoise_nlm > 0:
        vol, sig = denoise_nlm(vol, a.denoise_nlm, keep_below_px=a.denoise_keep_below_px)
        print(f"denoised: source noise sigma {np.median(sig):.1f} HU (median of slices, {sig.min():.1f}-{sig.max():.1f})")
    mtf = tuple(float(v) for v in a.deblur_mtf.split(",")) if a.deblur_mtf else None
    if mtf or a.deblur_sigma_mm > 0:
        vol = deblur(vol, dx, dy, a.deblur_sigma_mm, a.deblur_lambda, mtf)
    vol = np.clip(np.rint(vol), AIR, 32767).astype(np.int16)
    d0 = ds[0]
    nz, ny, nx = vol.shape
    ipp = [float(v) for v in d0.ImagePositionPatient]
    cx, cy = ipp[0] + (nx - 1) / 2 * dx, ipp[1] + (ny - 1) / 2 * dy  # reconstruction centre (LPS)

    # crop to what is not air
    body = vol > -900
    if not body.any():
        sys.exit("the series is all air")
    ks, js, is_ = (np.where(body.any(axis=ax))[0] for ax in ((1, 2), (0, 2), (0, 1)))
    mj, mi = int(np.ceil(a.margin_mm / dy)), int(np.ceil(a.margin_mm / dx))
    j0, j1 = max(js[0] - mj, 0), min(js[-1] + mj, ny - 1)
    i0, i1 = max(is_[0] - mi, 0), min(is_[-1] + mi, nx - 1)
    vol = vol[:, j0:j1 + 1, i0:i1 + 1]

    # to the phantom frame: rows run posterior in LPS (+y), the phantom's j runs anterior: flip rows
    vol = vol[:, ::-1, :]
    nz, ny, nx = vol.shape
    ox = ipp[0] + i0 * dx - cx
    y_last_lps = ipp[1] + j1 * dy  # the most posterior kept row becomes j = 0
    oy = -(y_last_lps - cy)
    oz = float(d0.ImagePositionPatient[2])

    raw = np.ascontiguousarray(vol).astype("<i2").tobytes()
    header = {
        "Key": a.key, "Version": a.version, "Nx": nx, "Ny": ny, "Nz": nz, "Dx": dx, "Dy": dy, "Dz": dz,
        "Ox": ox, "Oy": oy, "Oz": oz, "SourceKv": float(d0.KVP),
        "Source": a.source + (f"; deblurred MTF {a.deblur_mtf} λ {a.deblur_lambda}" if a.deblur_mtf
                              else f"; deblurred σ {a.deblur_sigma_mm} mm λ {a.deblur_lambda}" if a.deblur_sigma_mm > 0 else "")
                  + ("; supports stripped" if a.strip_supports else "")
                  + (f"; denoised NLM h {a.denoise_nlm}" + (f" above {a.denoise_keep_below_px} px" if a.denoise_keep_below_px > 0 else "") if a.denoise_nlm > 0 else ""), "Licence": a.licence, "Sha256": hashlib.sha256(raw).hexdigest().upper(),
    }
    hj = json.dumps(header, separators=(",", ":")).encode("utf-8")
    with open(a.out, "wb") as f:
        f.write(b"OVOX" + struct.pack("<Hi", 1, len(hj)) + hj)
        f.write(brotli.compress(raw, quality=9, lgwin=24))
    print(json.dumps({k: header[k] for k in ("Key", "Nx", "Ny", "Nz", "Dx", "Dz", "Ox", "Oy", "Oz", "SourceKv")}),
          f"{os.path.getsize(a.out) / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
