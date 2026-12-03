// Monte Carlo scatter transport: the GPU twin of MonteCarloScatter (Olympus.Simulation, Physics/Transport/MonteCarloScatter*.cs) in f32.
// A workgroup runs 64 histories of one batch, one per thread, and scores their collisions cooperatively (see main). Histories start
// at the point source (direction uniform on the aperture, weight dOmega, energy from the aperture bin's spectrum), are tracked
// through the transport grid by Woodcock tracking with per-block majorants, and at every real collision score by forced detection
// to a random subset of k bins (a partial Fisher-Yates shuffle of the identity, kept as a sparse map of the swapped positions),
// then survive with weight (coh + inc) / tot, scatter (Compton: Kahn's Klein-Nishina sampler with rejection on S(x); Rayleigh: the
// F^2 cumulative, PENELOPE's method) and continue, with Russian roulette below a weight fraction.
// Random numbers: Philox4x32-10, key from (seed, purpose) on the CPU, counter (block, history, batch, view) exactly as TransportRandom,
// two words per draw (the high word gives the f32 in (0, 1]). Tallies: 64-bit fixed point per (batch, bin) as two u32 words (low word
// atomically added, its carry added to the high word), so sums are exact integers and independent of the order the threads finish in.
// Positions are grid-local (mm from the grid's minimum corner); a block face is crossed by snapping to it and choosing the next cell
// by the direction of travel (f32 has no room for the CPU's 1e-7 mm nudge). A position within a few f32 steps of a voxel boundary
// counts as on it (cell), so a snapped face of a voxel size f32 cannot represent exactly (2.2 mm) still maps to the next block.
// Core WGSL only (no f16, no f64, no 64-bit atomics).

struct Params {
  nx : u32, ny : u32, nz : u32, nMat : u32,
  blocksX : u32, blocksY : u32, blocksZ : u32, nBins : u32,
  oCount : u32, oMat : u32, oEmpty : u32, oSpec : u32,
  oDen : u32, oBlk : u32, oResp : u32, oFlu : u32,
  oViews : u32, viewStride : u32, oTables : u32, matStride : u32,
  nSpec : u32, kForced : u32, histPerBatch : u32, jobStart : u32,
  jobCount : u32, key0 : u32, key1 : u32, gridOn : u32,
  voxelMm : f32, cutoffKeV : f32, rouletteFraction : f32, rouletteSurvival : f32,
  gridD : f32, gridH : f32, gridPeriod : f32, groupJobs : u32,
  oVoxDen : u32, oAcc : u32, accPoints : u32, accMaxTan : f32,
};

// A voxel word (U[voxel]): VACUUM, MIXED | composition index (a boundary voxel: its pairs are in the composition table), or the
// material slot of a voxel of one material, whose density (g/cm^3) is F[oVoxDen + voxel] (one load instead of three dependent ones).
const VACUUM : u32 = 0xFFFFFFFFu;
const MIXED : u32 = 0x80000000u;

@group(0) @binding(0) var<storage, read> P : Params;
@group(0) @binding(1) var<storage, read> U : array<u32>;                // voxel compositions, composition table, empty blocks, spectrum ranges
@group(0) @binding(2) var<storage, read> F : array<f32>;                // densities, block majorants, response, spectra, views, materials
@group(0) @binding(3) var<storage, read_write> T : array<atomic<u32>>;  // [(job * nBins + bin) * 2 + lo/hi], then collisions per job, then diagnostics
@group(0) @binding(4) var<storage, read> J : array<u32>;                // per job: view, batch

const MAXM : u32 = 64u;             // materials per grid (TransportGpu checks; anatomy grids carry ~40)
const CACHE : u32 = 16u;            // up to this many materials, attenuation is cached per energy; above, looked up per voxel
const SLOTS : u32 = 4u;             // (material, density) pairs per voxel (TransportGrid.SlotsPerVoxel)
const MAXK : u32 = 16u;             // forced-detection bins per collision with a partial shuffle (TransportGpu checks)
const BLOCK : u32 = 8u;             // TransportGrid.BlockVoxels
const E_COUNT : u32 = 601u;         // TransportMaterial.EnergyCount
const E_PER_KEV : f32 = 4.0;        // 1 / TransportMaterial.EnergyStepKeV
const X_COUNT : u32 = 7501u;        // TransportMaterial.XCount
const X_STEP : f32 = 0.002;         // TransportMaterial.XStep, 1/Angstrom
const HC : f32 = 12.39841984;       // ScatteringFactorTables.HcKeVAngstrom
const MEC2 : f32 = 510.99895;       // TransportMaterial.ElectronRestEnergyKeV
const CM_PER_MM : f32 = 0.1;
const TWO_PI : f32 = 6.283185307179586;
// material table layout (TransportGpu.MaterialTable): total, coherent, incoherent, coherent and incoherent norms on the energy grid,
// F^2, S and the F^2 cumulative on the x grid, then S_max
const T_TOTAL : u32 = 0u;
const T_COH : u32 = 601u;
const T_INC : u32 = 1202u;
const T_COHNORM : u32 = 1803u;
const T_INCNORM : u32 = 2404u;
const T_F2 : u32 = 3005u;
const T_S : u32 = 10506u;
const T_F2CUM : u32 = 18007u;
const T_SMAX : u32 = 25508u;
const VIEW_HEADER : u32 = 24u;      // per view: source, axes, aperture, area, fixed-point scale, focused grid's U and N, spare; then 8 floats per bin
const GRID_ARC : u32 = 1u;          // Params.gridOn: the CT arc grid's geometric limit
const GRID_FOCUSED : u32 = 2u;      // Params.gridOn: a radiograph's focused grid, tabulated over tan Delta (FocusedGridAcceptance, D181)
const ON_FACE_ULPS : f32 = 8.0;          // f32 steps within which a coordinate counts as on a voxel boundary (cell)
const F32_EPSILON : f32 = 1.1920929e-7;  // 2^-23
const TRACK_GUARD : u32 = 65536u;   // block steps per flight before a photon is dropped (diagnostic 0)
const COLLISION_GUARD : u32 = 4096u; // collisions per history (diagnostic 1)
const SAMPLE_GUARD : u32 = 1024u;   // rejection-sampling tries (diagnostic 2)
const FAR : f32 = 1.0e30;

// ---------------- Philox4x32-10 (Random123; the same as Philox4x32.Block) ----------------
fn mulhilo(a : u32, b : u32) -> vec2<u32> {
  let al = a & 0xFFFFu; let ah = a >> 16u;
  let bl = b & 0xFFFFu; let bh = b >> 16u;
  let ll = al * bl; let lh = al * bh; let hl = ah * bl; let hh = ah * bh;
  let mid = (ll >> 16u) + (lh & 0xFFFFu) + (hl & 0xFFFFu);
  return vec2<u32>(hh + (lh >> 16u) + (hl >> 16u) + (mid >> 16u), a * b);
}

fn philox(counter : vec4<u32>, key : vec2<u32>) -> vec4<u32> {
  var c = counter;
  var k = key;
  for (var r = 0u; r < 10u; r++) {
    let p0 = mulhilo(0xD2511F53u, c.x);
    let p1 = mulhilo(0xCD9E8D57u, c.z);
    c = vec4<u32>(p1.x ^ c.y ^ k.x, p1.y, p0.x ^ c.w ^ k.y, p0.y);
    k = k + vec2<u32>(0x9E3779B9u, 0xBB67AE85u);
  }
  return c;
}

struct Rng { block : u32, history : u32, batch : u32, view : u32, w : vec4<u32>, next : u32 };

// Next number in (0, 1]: the high word of each pair of words (the CPU uses both words for 53 bits), so the stream positions match.
fn rnd(r : ptr<function, Rng>) -> f32 {
  if ((*r).next >= 4u) {
    (*r).w = philox(vec4<u32>((*r).block, (*r).history, (*r).batch, (*r).view), vec2<u32>(P.key0, P.key1));
    (*r).block = (*r).block + 1u;
    (*r).next = 0u;
  }
  var hi = (*r).w.z;
  if ((*r).next == 0u) { hi = (*r).w.x; }
  (*r).next = (*r).next + 2u;
  return f32((hi >> 8u) + 1u) * 5.9604644775390625e-8;
}

// ---------------- tables ----------------
fn elerp(base : u32, keV : f32) -> f32 {
  let t = keV * E_PER_KEV;
  if (t <= 0.0) { return F[base]; }
  if (t >= f32(E_COUNT - 1u)) { return F[base + E_COUNT - 1u]; }
  let i = u32(t);
  let a = F[base + i];
  return a + (t - f32(i)) * (F[base + i + 1u] - a);
}

fn xlerp(base : u32, x : f32) -> f32 {
  let t = x / X_STEP;
  if (t >= f32(X_COUNT - 1u)) { return F[base + X_COUNT - 1u]; }
  let i = u32(t);
  let a = F[base + i];
  return a + (t - f32(i)) * (F[base + i + 1u] - a);
}

fn response(keV : f32) -> f32 {
  let t = keV * E_PER_KEV;
  if (t >= f32(E_COUNT - 1u)) { return F[P.oResp + E_COUNT - 1u]; }
  let i = u32(t);
  let a = F[P.oResp + i];
  return a + (t - f32(i)) * (F[P.oResp + i + 1u] - a);
}

fn mat_base(m : u32) -> u32 { return P.oTables + m * P.matStride; }

// Small grids (the CT phantoms) cache every material's total attenuation at the photon's energy; a grid with more materials than
// the cache (anatomy, ~40) looks up only the materials of the voxels it meets, which keeps the per-thread arrays small.
fn set_energy(att : ptr<function, array<f32, 16>>, keV : f32) {
  if (P.nMat > CACHE) { return; }
  for (var m = 0u; m < P.nMat; m++) { (*att)[m] = elerp(mat_base(m) + T_TOTAL, keV); }
}

fn att_at(att : ptr<function, array<f32, 16>>, m : u32, keV : f32) -> f32 {
  if (P.nMat <= CACHE) { return (*att)[m]; }
  return elerp(mat_base(m) + T_TOTAL, keV);
}

fn diag(i : u32) {
  atomicAdd(&T[P.groupJobs * P.nBins * 2u + P.groupJobs + i], 1u);
}

// ---------------- grid ----------------
// The cell of coordinate x (in voxels) for a photon moving with direction component u; a boundary belongs to the cell the photon
// moves into. x within ON_FACE_ULPS f32 steps of an integer is on that boundary: a face snapped in mm (k · 8 · h) and divided by h
// lands a step or two off the integer when h is not exactly representable, and would otherwise put the photon back in the block it
// left (until TRACK_GUARD dropped it). The tolerance is far below a micrometre at any grid size, so no real position is affected.
fn cell(x : f32, u : f32) -> i32 {
  let k = round(x);
  var xs = x;
  if (abs(x - k) <= ON_FACE_ULPS * F32_EPSILON * max(abs(k), 1.0)) { xs = k; }
  var i = floor(xs);
  if (xs == i && u < 0.0) { i = i - 1.0; }
  return i32(i);
}

fn face(p : f32, u : f32, lo : f32, hi : f32) -> f32 {
  if (u > 0.0) { return (hi - p) / u; }
  if (u < 0.0) { return (lo - p) / u; }
  return FAR;
}

fn voxel_mu(v : u32, att : ptr<function, array<f32, 16>>, keV : f32) -> f32 {
  let w = U[v];
  if (w == VACUUM) { return 0.0; }
  if (w < MIXED) { return F[P.oVoxDen + v] * att_at(att, w, keV) * CM_PER_MM; }
  let o = (w & ~MIXED) * SLOTS;
  let n = U[P.oCount + (w & ~MIXED)];
  var mu = 0.0;
  for (var s = 0u; s < n; s++) { mu = mu + F[P.oDen + o + s] * att_at(att, U[P.oMat + o + s], keV) * CM_PER_MM; }
  return mu;
}

// Woodcock tracking from p (in the grid or on its surface) along u: the voxel of the next real collision, or -1 when the photon leaves.
fn track(p : ptr<function, vec3<f32>>, u : vec3<f32>, att : ptr<function, array<f32, 16>>, keV : f32, rng : ptr<function, Rng>) -> i32 {
  let h = P.voxelMm;
  let n = vec3<i32>(i32(P.nx), i32(P.ny), i32(P.nz));
  let b = i32(BLOCK);
  for (var guard = 0u; guard < TRACK_GUARD; guard++) {
    let q = *p;
    let ix = cell(q.x / h, u.x);
    let iy = cell(q.y / h, u.y);
    let iz = cell(q.z / h, u.z);
    if (ix < 0 || iy < 0 || iz < 0 || ix >= n.x || iy >= n.y || iz >= n.z) { return -1; }
    let bx = ix / b; let by = iy / b; let bz = iz / b;
    let lo = vec3<f32>(f32(bx * b), f32(by * b), f32(bz * b)) * h;
    let hi = vec3<f32>(f32(min((bx + 1) * b, n.x)), f32(min((by + 1) * b, n.y)), f32(min((bz + 1) * b, n.z))) * h;
    var tExit = face(q.x, u.x, lo.x, hi.x);
    var axis = 0u;
    let ty = face(q.y, u.y, lo.y, hi.y);
    if (ty < tExit) { tExit = ty; axis = 1u; }
    let tz = face(q.z, u.z, lo.z, hi.z);
    if (tz < tExit) { tExit = tz; axis = 2u; }
    let blk = u32(bx) + P.blocksX * (u32(by) + P.blocksY * u32(bz));
    var maj = 0.0;
    if (U[P.oEmpty + blk] == 0u) {
      for (var m = 0u; m < P.nMat; m++) {
        let dmax = F[P.oBlk + blk * P.nMat + m];
        if (dmax > 0.0) { maj = maj + dmax * att_at(att, m, keV) * CM_PER_MM; }
      }
    }
    var cross = !(maj > 0.0);
    var step = 0.0;
    if (!cross) {
      step = -log(rnd(rng)) / maj;
      cross = step >= tExit;
    }
    if (cross) {
      var r = q + u * max(tExit, 0.0);
      if (axis == 0u) { r.x = select(lo.x, hi.x, u.x > 0.0); }
      else if (axis == 1u) { r.y = select(lo.y, hi.y, u.y > 0.0); }
      else { r.z = select(lo.z, hi.z, u.z > 0.0); }
      *p = r;
      continue;
    }
    let r = q + u * step;
    *p = r;
    let vx = clamp(i32(floor(r.x / h)), bx * b, min((bx + 1) * b, n.x) - 1);
    let vy = clamp(i32(floor(r.y / h)), by * b, min((by + 1) * b, n.y) - 1);
    let vz = clamp(i32(floor(r.z / h)), bz * b, min((bz + 1) * b, n.z) - 1);
    let v = u32(vx) + P.nx * (u32(vy) + P.ny * u32(vz));
    if (rnd(rng) * maj <= voxel_mu(v, att, keV)) { return i32(v); }
  }
  diag(0u);
  return -1;
}

fn next_face(a : f32, u : f32, i : i32, h : f32) -> f32 {
  if (u > 0.0) { return (f32(i + 1) * h - a) / u; }
  if (u < 0.0) { return (f32(i) * h - a) / u; }
  return FAR;
}

fn slab(p : f32, u : f32, hi : f32, t : ptr<function, vec2<f32>>) -> bool {
  if (u == 0.0) { return p >= 0.0 && p <= hi; }
  var a = (0.0 - p) / u;
  var c = (hi - p) / u;
  if (a > c) { let s = a; a = c; c = s; }
  (*t).x = max((*t).x, a);
  (*t).y = min((*t).y, c);
  return (*t).x < (*t).y;
}

// The attenuation exponents at the two energies (att at E, att2 at E') along a -> d (Amanatides-Woo voxel march; ArealDensity).
fn exponents(a : vec3<f32>, d : vec3<f32>, att : ptr<function, array<f32, 16>>, att2 : ptr<function, array<f32, 16>>, keV : f32, keV2 : f32) -> vec2<f32> {
  let dv = d - a;
  let len = length(dv);
  if (!(len > 0.0)) { return vec2<f32>(0.0); }
  let u = dv / len;
  let h = P.voxelMm;
  let ext = vec3<f32>(f32(P.nx), f32(P.ny), f32(P.nz)) * h;
  var tt = vec2<f32>(0.0, len);
  if (!slab(a.x, u.x, ext.x, &tt) || !slab(a.y, u.y, ext.y, &tt) || !slab(a.z, u.z, ext.z, &tt)) { return vec2<f32>(0.0); }
  let t0 = tt.x;
  let t1 = tt.y;
  let pm = a + u * (t0 + min(0.5 * (t1 - t0), 1.0e-4));
  var ix = clamp(i32(floor(pm.x / h)), 0, i32(P.nx) - 1);
  var iy = clamp(i32(floor(pm.y / h)), 0, i32(P.ny) - 1);
  var iz = clamp(i32(floor(pm.z / h)), 0, i32(P.nz) - 1);
  let sx = select(-1, 1, u.x > 0.0);
  let sy = select(-1, 1, u.y > 0.0);
  let sz = select(-1, 1, u.z > 0.0);
  var tmx = next_face(a.x, u.x, ix, h);
  var tmy = next_face(a.y, u.y, iy, h);
  var tmz = next_face(a.z, u.z, iz, h);
  let tdx = select(FAR, h / abs(u.x), u.x != 0.0);
  let tdy = select(FAR, h / abs(u.y), u.y != 0.0);
  let tdz = select(FAR, h / abs(u.z), u.z != 0.0);
  var t = t0;
  var mu = vec2<f32>(0.0);
  let guard = P.nx + P.ny + P.nz + 3u;
  for (var g = 0u; g < guard; g++) {
    let tn = min(tmx, min(tmy, tmz));
    let end = min(tn, t1);
    let v = u32(ix) + P.nx * (u32(iy) + P.ny * u32(iz));
    let w = U[v];
    let lcm = (end - t) * CM_PER_MM;
    if (w < MIXED) {
      mu = mu + F[P.oVoxDen + v] * lcm * vec2<f32>(att_at(att, w, keV), att_at(att2, w, keV2));
    } else if (w != VACUUM) {
      let c = w & ~MIXED;
      let o = c * SLOTS;
      let n = U[P.oCount + c];
      for (var s = 0u; s < n; s++) {
        let m = U[P.oMat + o + s];
        let rl = F[P.oDen + o + s] * lcm;
        mu = mu + rl * vec2<f32>(att_at(att, m, keV), att_at(att2, m, keV2));
      }
    }
    if (tn >= t1) { break; }
    t = tn;
    if (tn == tmx) { ix = ix + sx; if (ix < 0 || ix >= i32(P.nx)) { break; } tmx = tmx + tdx; }
    else if (tn == tmy) { iy = iy + sy; if (iy < 0 || iy >= i32(P.ny)) { break; } tmy = tmy + tdy; }
    else { iz = iz + sz; if (iz < 0 || iz >= i32(P.nz)) { break; } tmz = tmz + tdz; }
  }
  return mu;
}

// ---------------- tallies ----------------
fn tally_add(index : u32, value : f32) {
  if (!(value > 0.0)) { return; }
  var x = value;
  if (x > 1.8e19) { x = 1.8e19; diag(3u); }
  let hi = floor(x * 2.3283064365386963e-10);
  let lo = u32(clamp(x - hi * 4294967296.0 + 0.5, 0.0, 4294967040.0));
  let add = u32(hi);
  let old = atomicAdd(&T[index], lo);
  var carry = 0u;
  if (old + lo < old) { carry = 1u; }
  if (add + carry != 0u) { atomicAdd(&T[index + 1u], add + carry); }
}

// ---------------- physics ----------------
fn sample_kn(k : f32, rng : ptr<function, Rng>, q : ptr<function, f32>) -> f32 {
  let threshold = (1.0 + 2.0 * k) / (9.0 + 2.0 * k);
  for (var g = 0u; g < SAMPLE_GUARD; g++) {
    let r1 = rnd(rng);
    let r2 = rnd(rng);
    let r3 = rnd(rng);
    if (r1 <= threshold) {
      let eta = 1.0 + 2.0 * k * r2;
      if (r3 <= 4.0 * (1.0 / eta - 1.0 / (eta * eta))) { *q = 1.0 / eta; return 1.0 - (eta - 1.0) / k; }
    } else {
      let eta = (1.0 + 2.0 * k) / (1.0 + 2.0 * k * r2);
      let c = 1.0 - (eta - 1.0) / k;
      if (r3 <= 0.5 * (c * c + 1.0 / eta)) { *q = 1.0 / eta; return c; }
    }
  }
  diag(2u);
  *q = 1.0;
  return 1.0;
}

fn sample_compton(m : u32, keV : f32, rng : ptr<function, Rng>, q : ptr<function, f32>) -> f32 {
  let base = mat_base(m);
  let k = keV / MEC2;
  let sMax = F[base + T_SMAX];
  for (var g = 0u; g < SAMPLE_GUARD; g++) {
    let c = sample_kn(k, rng, q);
    let x = keV / HC * sqrt(max(0.0, 0.5 * (1.0 - c)));
    if (rnd(rng) * sMax <= xlerp(base + T_S, x)) { return c; }
  }
  diag(2u);
  return 1.0;
}

fn cumulative_at(base : u32, x : f32) -> f32 {
  let t = x / X_STEP;
  if (t >= f32(X_COUNT - 1u)) { return F[base + T_F2CUM + X_COUNT - 1u]; }
  let i = u32(t);
  let xa = f32(i) * X_STEP;
  return F[base + T_F2CUM + i] + 0.5 * (F[base + T_F2 + i] + xlerp(base + T_F2, x)) * (x * x - xa * xa);
}

fn sample_rayleigh(m : u32, keV : f32, rng : ptr<function, Rng>) -> f32 {
  let base = mat_base(m);
  let xMax = keV / HC;
  let u2Max = xMax * xMax;
  let cumMax = cumulative_at(base, xMax);
  for (var g = 0u; g < SAMPLE_GUARD; g++) {
    let goal = rnd(rng) * cumMax;
    var lo = 0u;
    var hi = X_COUNT;
    while (lo < hi) {
      let mid = (lo + hi) >> 1u;
      if (F[base + T_F2CUM + mid] < goal) { lo = mid + 1u; } else { hi = mid; }
    }
    let i1 = clamp(lo, 1u, X_COUNT - 1u);
    let i0 = i1 - 1u;
    let c0 = F[base + T_F2CUM + i0];
    let c1 = F[base + T_F2CUM + i1];
    let xa = f32(i0) * X_STEP;
    let xb = f32(i1) * X_STEP;
    let ua = xa * xa;
    let ub = xb * xb;
    var u = ua;
    if (c1 > c0) { u = ua + (ub - ua) * (goal - c0) / (c1 - c0); }
    let c = 1.0 - 2.0 * min(u, u2Max) / u2Max;
    if (2.0 * rnd(rng) <= 1.0 + c * c) { return c; }
  }
  diag(2u);
  return 1.0;
}

fn rotate(u : vec3<f32>, c : f32, phi : f32) -> vec3<f32> {
  let s = sqrt(max(0.0, 1.0 - c * c));
  let cp = cos(phi);
  let sp = sin(phi);
  if (abs(u.z) > 0.99999) {
    return normalize(vec3<f32>(s * cp, s * sp, select(-c, c, u.z > 0.0)));
  }
  let t = sqrt(1.0 - u.z * u.z);
  return normalize(vec3<f32>(u.x * c + s * (u.x * u.z * cp - u.y * sp) / t, u.y * c + s * (u.y * u.z * cp + u.x * sp) / t, u.z * c - s * cp * t));
}

// ---------------- workgroup-cooperative transport ----------------
// Each workgroup takes HISTORIES_PER_WG histories of one batch; a thread runs its histories (lid, lid + 64, ...) one after another.
// A round: every thread with a live history finishes its pending interaction, tracks to the next real collision and posts it (position,
// direction, energy, weight / total, the voxel's (material, rho*sigma) pairs and the k forced-detection bins it drew) to workgroup
// memory; then the 64 threads keep the open (collision, bin) pairs of the posted 64 x k (those in front of the detector face and passed
// by the grid) and march them together, one pair per lane. Each history draws its numbers in the CPU's order: track, the bins'
// shuffle, then the interaction (process, material, angle, azimuth, roulette).

const WG : u32 = 64u;
const HISTORIES_PER_WG : u32 = 64u; // one per thread (D181: 4 per thread ran a workgroup's rounds back to back, ~3x its latency)

var<workgroup> recA : array<vec4<f32>, 64>;   // position (grid-local mm), energy (keV)
var<workgroup> recB : array<vec4<f32>, 64>;   // direction, weight / total attenuation
var<workgroup> recM : array<vec4<u32>, 64>;   // pair materials
var<workgroup> recC : array<vec4<f32>, 64>;   // pair rho * sigma_coherent (1/cm)
var<workgroup> recI : array<vec4<f32>, 64>;   // pair rho * sigma_incoherent (1/cm)
var<workgroup> recN : array<u32, 64>;         // pairs of the posted collision (0: none this round)
var<workgroup> recBins : array<u32, 1024>;    // the k bins of each posted collision (MAXK per collision)
var<workgroup> openBins : array<u32, 1024>;   // the round's open (collision, bin) pairs as bin * WG + collision, compacted
var<workgroup> openCount : atomic<u32>;
var<workgroup> posted : atomic<u32>;
var<workgroup> going : u32;

fn perm_get(keys : ptr<function, array<u32, 32>>, vals : ptr<function, array<u32, 32>>, count : u32, pos : u32) -> u32 {
  for (var i = 0u; i < count; i++) { if ((*keys)[i] == pos) { return (*vals)[i]; } }
  return pos;
}

fn perm_set(keys : ptr<function, array<u32, 32>>, vals : ptr<function, array<u32, 32>>, count : ptr<function, u32>, pos : u32, val : u32) {
  for (var i = 0u; i < *count; i++) { if ((*keys)[i] == pos) { (*vals)[i] = val; return; } }
  (*keys)[*count] = pos;
  (*vals)[*count] = val;
  *count = *count + 1u;
}

// The k forced-detection bins of a collision (Score: a partial Fisher-Yates shuffle of the identity, its swaps kept as a sparse map).
fn draw_bins(lid : u32, k : u32, rng : ptr<function, Rng>) {
  let nb = P.nBins;
  var keys : array<u32, 32>;
  var vals : array<u32, 32>;
  var count = 0u;
  for (var n = 0u; n < k; n++) {
    var bin = n;
    if (k < nb) {
      var r = n + u32(rnd(rng) * f32(nb - n));
      if (r >= nb) { r = nb - 1u; }
      let vr = perm_get(&keys, &vals, count, r);
      let vn = perm_get(&keys, &vals, count, n);
      perm_set(&keys, &vals, &count, n, vr);
      perm_set(&keys, &vals, &count, r, vn);
      bin = vr;
    }
    recBins[lid * MAXK + n] = bin;
  }
}

// A focused grid's transmission at tan Delta = t: the table over [-accMaxTan, accMaxTan] (FocusedLinearGrid.Interpolate: linear,
// the end value beyond the range).
fn grid_table(t : f32) -> f32 {
  let m = P.accMaxTan;
  let n = P.accPoints;
  let step = 2.0 * m / f32(n - 1u);
  let x = (clamp(t, -m, m) + m) / step;
  let i = min(u32(x), n - 2u);
  let a = F[P.oAcc + i];
  return a + (x - f32(i)) * (F[P.oAcc + i + 1u] - a);
}

// The geometry of a score from p towards the bin whose floats start at o (view vb): direction, squared distance, the cosine at the
// detector face and the anti-scatter grid's acceptance (0 when the bin faces away or the grid blocks it: the bin is closed and scores
// nothing). The arc grid (CT) is its geometric limit across the septa (GridAcceptance); the focused grid (DX) reads its table at
// tan Delta = (om . U) / (om . N) - offset / focus (FocusedGridAcceptance.At).
struct BinGeometry { om : vec3<f32>, r2 : f32, cosDet : f32, acc : f32 };

fn bin_geometry(p : vec3<f32>, vb : u32, o : u32) -> BinGeometry {
  var b : BinGeometry;
  let d = vec3<f32>(F[o], F[o + 1u], F[o + 2u]);
  let v = d - p;
  b.r2 = dot(v, v);
  b.om = v / sqrt(b.r2);
  b.cosDet = -dot(b.om, vec3<f32>(F[o + 3u], F[o + 4u], F[o + 5u]));
  b.acc = 0.0;
  if (!(b.cosDet > 0.0)) { return b; }
  b.acc = 1.0;
  if (P.gridOn == GRID_ARC) {
    let gx = F[o + 6u];
    let gy = F[o + 7u];
    let along = b.om.x * gx + b.om.y * gy;
    b.acc = 0.0;
    if (along > 0.0) { b.acc = max(0.0, P.gridD - P.gridH * abs((-b.om.x * gy + b.om.y * gx) / along)) / P.gridPeriod; }
  } else if (P.gridOn == GRID_FOCUSED) {
    let u = vec3<f32>(F[vb + 17u], F[vb + 18u], F[vb + 19u]);
    let n = vec3<f32>(F[vb + 20u], F[vb + 21u], F[vb + 22u]);
    let along = dot(b.om, n);
    b.acc = 0.0;
    if (along > 0.0) { b.acc = grid_table(dot(b.om, u) / along - F[o + 6u]); }
  }
  return b;
}

fn bin_open(vb : u32, c : u32, bin : u32) -> bool {
  return bin_geometry(recA[c].xyz, vb, vb + VIEW_HEADER + bin * 8u).acc > 0.0;
}

// The forced-detection score of posted collision c towards an open bin (ScoreBins' loop body).
fn score_one(tallyBase : u32, vb : u32, c : u32, bin : u32, k : u32) {
  let pe = recA[c];
  let uw = recB[c];
  let p = pe.xyz;
  let e = pe.w;
  let o = vb + VIEW_HEADER + bin * 8u;
  let geo = bin_geometry(p, vb, o);
  if (!(geo.acc > 0.0)) { return; }
  let om = geo.om;
  let r2 = geo.r2;
  let cosDet = geo.cosDet;
  let acc = geo.acc;
  let d = vec3<f32>(F[o], F[o + 1u], F[o + 2u]);
  let cs = dot(uw.xyz, om);
  let kk = e / MEC2;
  let q = 1.0 / (1.0 + kk * (1.0 - cs));
  let kn = 0.5 * q * q * (q + 1.0 / q - (1.0 - cs * cs));
  let x = e / HC * sqrt(max(0.0, 0.5 * (1.0 - cs)));
  let mats = recM[c];
  let cohs = recC[c];
  let incs = recI[c];
  var sumC = 0.0;
  var sumR = 0.0;
  for (var j = 0u; j < recN[c]; j++) {
    let base = mat_base(mats[j]);
    sumC = sumC + incs[j] * kn * xlerp(base + T_S, x) / elerp(base + T_INCNORM, e);
    sumR = sumR + cohs[j] * (1.0 + cs * cs) * xlerp(base + T_F2, x) / elerp(base + T_COHNORM, e);
  }
  let e2 = e * q;
  var att : array<f32, 16>;
  var att2 : array<f32, 16>;
  if (P.nMat <= CACHE) {
    for (var m = 0u; m < P.nMat; m++) {
      att[m] = elerp(mat_base(m) + T_TOTAL, e);
      att2[m] = elerp(mat_base(m) + T_TOTAL, e2);
    }
  }
  let mu = exponents(p, d, &att, &att2, e, e2);
  let g = uw.w * cosDet / r2 * (f32(P.nBins) / f32(k)) * acc;
  let value = g * (sumC * exp(-mu.y) * response(e2) + sumR * exp(-mu.x) * response(e));
  tally_add(tallyBase + bin * 2u, value * F[vb + 16u]);
}

struct History {
  rng : Rng,
  p : vec3<f32>,
  u : vec3<f32>,
  e : f32,
  w : f32,
  w0 : f32,
  live : bool,
  pending : bool,   // the posted collision's interaction is still to be done
  n : u32,
  mat : array<u32, 4>,
  coh : array<f32, 4>,
  inc : array<f32, 4>,
  cohSum : f32,
  incSum : f32,
};

// Starts history h of the job's batch at the source (ScatterSource sampling); false when it misses the grid.
fn start_history(hs : ptr<function, History>, vb : u32, view : u32, batch : u32, h : u32, att : ptr<function, array<f32, 16>>) -> bool {
  (*hs).rng.block = 0u;
  (*hs).rng.history = h;
  (*hs).rng.batch = batch;
  (*hs).rng.view = view;
  (*hs).rng.next = 4u;
  let src = vec3<f32>(F[vb], F[vb + 1u], F[vb + 2u]);
  let axis = vec3<f32>(F[vb + 3u], F[vb + 4u], F[vb + 5u]);
  let axis1 = vec3<f32>(F[vb + 6u], F[vb + 7u], F[vb + 8u]);
  let axis2 = vec3<f32>(F[vb + 9u], F[vb + 10u], F[vb + 11u]);
  let dist = F[vb + 12u];
  let hw1 = F[vb + 13u];
  let hw2 = F[vb + 14u];
  let a = (2.0 * rnd(&(*hs).rng) - 1.0) * hw1;
  let b = (2.0 * rnd(&(*hs).rng) - 1.0) * hw2;
  var sb = 0u;
  if (P.nSpec > 1u) { sb = u32(clamp(i32((a + hw1) / (2.0 * hw1) * f32(P.nSpec)), 0, i32(P.nSpec) - 1)); }
  let first = U[P.oSpec + 2u * sb];
  let count = U[P.oSpec + 2u * sb + 1u];
  let ue = rnd(&(*hs).rng);
  var lo = 0u;
  var hi = count - 1u;
  while (lo < hi) {
    let mid = (lo + hi) >> 1u;
    if (F[first + count + mid] < ue) { lo = mid + 1u; } else { hi = mid; }
  }
  let dir = axis * dist + axis1 * a + axis2 * b;
  let r = length(dir);
  let u = dir / r;
  let cosT = dist / r;
  (*hs).e = F[first + lo];
  (*hs).w0 = F[vb + 15u] * cosT * cosT * cosT / (dist * dist) * F[P.oFlu + sb];
  (*hs).w = (*hs).w0;
  (*hs).u = u;
  (*hs).pending = false;
  let ext = vec3<f32>(f32(P.nx), f32(P.ny), f32(P.nz)) * P.voxelMm;
  var tt = vec2<f32>(0.0, FAR);
  if (!slab(src.x, u.x, ext.x, &tt) || !slab(src.y, u.y, ext.y, &tt) || !slab(src.z, u.z, ext.z, &tt)) { return false; }
  (*hs).p = clamp(src + u * tt.x, vec3<f32>(0.0), ext);
  set_energy(att, (*hs).e);
  return true;
}

// The interaction of the posted collision: survival weight already applied; process and material, angle, azimuth, cut-off, roulette.
fn interact(hs : ptr<function, History>, att : ptr<function, array<f32, 16>>) {
  let pick = rnd(&(*hs).rng) * ((*hs).cohSum + (*hs).incSum);
  let compton = pick < (*hs).incSum;
  var accum = 0.0;
  var jm = (*hs).n - 1u;
  for (var j = 0u; j < (*hs).n; j++) {
    accum = accum + select((*hs).coh[j], (*hs).inc[j], compton);
    if (select(pick - (*hs).incSum, pick, compton) < accum) { jm = j; break; }
  }
  var cosT = 1.0;
  if (compton) {
    var q = 1.0;
    cosT = sample_compton((*hs).mat[jm], (*hs).e, &(*hs).rng, &q);
    (*hs).e = (*hs).e * q;
  } else {
    cosT = sample_rayleigh((*hs).mat[jm], (*hs).e, &(*hs).rng);
  }
  (*hs).u = rotate((*hs).u, cosT, TWO_PI * rnd(&(*hs).rng));
  if ((*hs).e < P.cutoffKeV) { (*hs).live = false; return; }
  if (compton) { set_energy(att, (*hs).e); }
  if ((*hs).w < P.rouletteFraction * (*hs).w0) {
    if (rnd(&(*hs).rng) < P.rouletteSurvival) { (*hs).w = (*hs).w / P.rouletteSurvival; } else { (*hs).live = false; }
  }
}

@compute @workgroup_size(64, 1, 1)
fn main(@builtin(workgroup_id) wg : vec3<u32>, @builtin(num_workgroups) nwg : vec3<u32>, @builtin(local_invocation_index) lid : u32) {
  let perJob = (P.histPerBatch + HISTORIES_PER_WG - 1u) / HISTORIES_PER_WG;
  let linear = wg.y * nwg.x + wg.x;
  let inRange = linear < P.jobCount * perJob;
  let job = P.jobStart + min(linear, P.jobCount * perJob - 1u) / perJob;
  let part = min(linear, P.jobCount * perJob - 1u) % perJob;
  let view = J[2u * job];
  let batch = J[2u * job + 1u];
  let vb = P.oViews + view * P.viewStride;
  let tallyBase = job * P.nBins * 2u;
  var k = P.kForced;
  if (k == 0u || k >= P.nBins) { k = P.nBins; }
  var hNext = part * HISTORIES_PER_WG + lid;
  let hEnd = select(0u, min((part + 1u) * HISTORIES_PER_WG, P.histPerBatch), inRange);
  var hs : History;
  hs.live = false;
  var att : array<f32, 16>;
  for (var round = 0u; round < COLLISION_GUARD * 8u; round++) {
    // phase A: this thread's next collision, posted
    recN[lid] = 0u;
    for (var guard = 0u; guard < COLLISION_GUARD; guard++) {
      if (!hs.live) {
        if (hNext >= hEnd) { break; }
        hs.live = start_history(&hs, vb, view, batch, hNext, &att);
        hNext = hNext + WG;
        if (!hs.live) { continue; }
      }
      if (hs.pending) {
        hs.pending = false;
        interact(&hs, &att);
        if (!hs.live) { continue; }
      }
      var p = hs.p;
      let voxel = track(&p, hs.u, &att, hs.e, &hs.rng);
      hs.p = p;
      if (voxel < 0) { hs.live = false; continue; }
      atomicAdd(&T[P.groupJobs * P.nBins * 2u + job], 1u);
      let vw = U[u32(voxel)];
      if (vw == VACUUM) { hs.live = false; continue; }
      let o = (vw & ~MIXED) * SLOTS;
      hs.n = 1u;
      if (vw >= MIXED) { hs.n = U[P.oCount + (vw & ~MIXED)]; }
      var tot = 0.0;
      hs.cohSum = 0.0;
      hs.incSum = 0.0;
      for (var j = 0u; j < hs.n; j++) {
        var m = vw;
        var den = 0.0;
        if (vw < MIXED) { den = F[P.oVoxDen + u32(voxel)]; } else { m = U[P.oMat + o + j]; den = F[P.oDen + o + j]; }
        hs.mat[j] = m;
        hs.coh[j] = den * elerp(mat_base(m) + T_COH, hs.e);
        hs.inc[j] = den * elerp(mat_base(m) + T_INC, hs.e);
        hs.cohSum = hs.cohSum + hs.coh[j];
        hs.incSum = hs.incSum + hs.inc[j];
        tot = tot + den * att_at(&att, m, hs.e);
      }
      if (!(tot > 0.0)) { hs.live = false; continue; }
      recA[lid] = vec4<f32>(hs.p, hs.e);
      recB[lid] = vec4<f32>(hs.u, hs.w / tot);
      recM[lid] = vec4<u32>(hs.mat[0], hs.mat[1], hs.mat[2], hs.mat[3]);
      recC[lid] = vec4<f32>(hs.coh[0], hs.coh[1], hs.coh[2], hs.coh[3]);
      recI[lid] = vec4<f32>(hs.inc[0], hs.inc[1], hs.inc[2], hs.inc[3]);
      recN[lid] = hs.n;
      draw_bins(lid, k, &hs.rng);
      hs.w = hs.w * (hs.cohSum + hs.incSum) / tot;
      hs.pending = true;
      atomicAdd(&posted, 1u);
      break;
    }
    workgroupBarrier();
    // phase B: the posted collisions' forced detection. Most drawn bins are closed (behind the detector face or blocked by the grid:
    // on the anatomy chest ~1.8 of 16 are open), so the open (collision, bin) pairs are first compacted into openBins, then scored on
    // every lane: a long march no longer holds a warp of idle lanes (CHG-015). Each pair is scored once, as before, so the exact
    // fixed-point tallies are unchanged.
    for (var t = lid; t < WG * k; t = t + WG) {
      let c = t / k;
      if (recN[c] != 0u) {
        let bin = recBins[c * MAXK + t % k];
        if (bin_open(vb, c, bin)) { openBins[atomicAdd(&openCount, 1u)] = bin * WG + c; }
      }
    }
    workgroupBarrier();
    let nOpen = atomicLoad(&openCount);
    for (var i = lid; i < nOpen; i = i + WG) {
      let pair = openBins[i];
      score_one(tallyBase, vb, pair % WG, pair / WG, k);
    }
    workgroupBarrier();
    if (lid == 0u) {
      atomicStore(&openCount, 0u);
      going = atomicLoad(&posted);
      atomicStore(&posted, 0u);
    }
    if (workgroupUniformLoad(&going) == 0u) { break; }
  }
}

// Zeroes the tally buffer.
@compute @workgroup_size(256, 1, 1)
fn clear(@builtin(global_invocation_id) gid : vec3<u32>, @builtin(num_workgroups) nwg : vec3<u32>) {
  let i = gid.y * nwg.x * 256u + gid.x;
  if (i < arrayLength(&T)) { atomicStore(&T[i], 0u); }
}

// Philox known-answer check: per test, J holds (c0, c1, c2, c3, k0, k1); the block goes to T[4 i .. 4 i + 3].
@compute @workgroup_size(64, 1, 1)
fn kat(@builtin(global_invocation_id) gid : vec3<u32>) {
  let i = gid.x;
  if (i >= arrayLength(&J) / 6u) { return; }
  let o = 6u * i;
  let r = philox(vec4<u32>(J[o], J[o + 1u], J[o + 2u], J[o + 3u]), vec2<u32>(J[o + 4u], J[o + 5u]));
  atomicStore(&T[4u * i], r.x);
  atomicStore(&T[4u * i + 1u], r.y);
  atomicStore(&T[4u * i + 2u], r.z);
  atomicStore(&T[4u * i + 3u], r.w);
}
