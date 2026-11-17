// Parallel-beam Joseph projector and its exact transpose: the GPU twin of ParallelJosephProjector (Olympus.Simulation,
// Physics/Ct/OsSartProjector.cs) in f32, plus the OS-SART steps built on them (OsSart.cs). Per view j (table worked out in double on
// the CPU): the line of bin b samples the image along its major axis (columns when |sin| >= |cos|, else rows) at
// v = v00 + perBin * b + slope * line, with linear interpolation between pixels floor(v) and floor(v) + 1, times weight; bins outside
// [lo, hi] miss the image. The transpose is computed by gathering (one invocation per pixel): pixel (row, col) takes
// q_b * weight * max(0, 1 - |v_b - target|) from every bin whose line passes within one pixel (target = row in column mode, col in row
// mode), the same weights the CPU scatters. Views come from a list (L), so one dispatch covers a subset. Core WGSL only.

struct Params {
  m : u32,           // image matrix
  bins : u32,
  views : u32,       // views of the data (B, R)
  listLen : u32,     // views in this dispatch's list
  slices : u32,
  listOffset : u32,  // first entry of the list in L
  outOffset : u32,   // forward: first element of the output in Q; back: in X
  colOffset : u32,   // update: first element of the subset's column sums in C
  nonNeg : u32,
  lastStep : u32,    // TV: the last step of the iteration (then the non-negative clamp)
  pad0 : u32,
  pad1 : u32,
  lambda : f32,
  rowFloor : f32,
  colFloor : f32,
  tvBeta : f32,
  tvEps2 : f32,
  pad2 : f32,
  pad3 : f32,
  pad4 : f32,
};

@group(0) @binding(0) var<storage, read> P : Params;
@group(0) @binding(1) var<storage, read> V : array<vec4<f32>>;      // per view: (columns, v00, perBin, slope), (weight, lo, hi, 0)
@group(0) @binding(2) var<storage, read_write> X : array<f32>;      // images [slice][row][col]
@group(0) @binding(3) var<storage, read_write> Q : array<f32>;      // projections [slice][list][bin]; TV: (px, py) per pixel
@group(0) @binding(4) var<storage, read> B : array<f32>;            // measured data [slice][view][bin]
@group(0) @binding(5) var<storage, read> R : array<f32>;            // row sums A 1 [view][bin]
@group(0) @binding(6) var<storage, read> C : array<f32>;            // column sums A_s^T 1 [subset][pixel]
@group(0) @binding(7) var<storage, read> L : array<u32>;            // view lists

// A x for list entry li, bin b, slice s (0 outside [lo, hi]); only the lines' pixels inside the image are visited.
fn project(s : u32, li : u32, b : u32) -> f32 {
  let j = L[P.listOffset + li];
  let t0 = V[2u * j];
  let t1 = V[2u * j + 1u];
  let lo = i32(t1.y);
  let hi = i32(t1.z);
  if (i32(b) < lo || i32(b) > hi) { return 0.0; }
  let m = i32(P.m);
  let columns = t0.x > 0.5;
  let vb = t0.y + t0.z * f32(b);
  let slope = t0.w;
  // lines with -1 < v < m contribute; the rest are skipped (their terms are zero)
  var first = 0;
  var last = m - 1;
  if (slope != 0.0) {
    // clamped before the conversion: a near-axis view (slope ~ 1e-17) puts the bounds far outside the i32 range
    let a = clamp((-1.0 - vb) / slope, -2.0 * f32(m), 2.0 * f32(m));
    let c = clamp((f32(m) - vb) / slope, -2.0 * f32(m), 2.0 * f32(m));
    first = max(0, i32(floor(min(a, c))) - 1);
    last = min(m - 1, i32(ceil(max(a, c))) + 1);
  } else if (vb <= -1.0 || vb >= f32(m)) {
    return 0.0;
  }
  let base = s * P.m * P.m;
  var sum = 0.0;
  for (var line = first; line <= last; line++) {
    let v = vb + slope * f32(line);
    let fl = floor(v);
    let i = i32(fl);
    let f = v - fl;
    if (columns) {
      if (i >= 0 && i < m) { sum = sum + (1.0 - f) * X[base + u32(i * m + line)]; }
      if (i + 1 >= 0 && i + 1 < m) { sum = sum + f * X[base + u32((i + 1) * m + line)]; }
    } else {
      if (i >= 0 && i < m) { sum = sum + (1.0 - f) * X[base + u32(line * m + i)]; }
      if (i + 1 >= 0 && i + 1 < m) { sum = sum + f * X[base + u32(line * m + i + 1)]; }
    }
  }
  return sum * t1.x;
}

// A^T q at pixel (row, col) of slice s over the list's views, q = Q[s][li][b].
fn gather(s : u32, row : u32, col : u32) -> f32 {
  var acc = 0.0;
  for (var li = 0u; li < P.listLen; li++) {
    let j = L[P.listOffset + li];
    let t0 = V[2u * j];
    let t1 = V[2u * j + 1u];
    let lo = i32(t1.y);
    let hi = i32(t1.z);
    if (hi < lo) { continue; }
    let columns = t0.x > 0.5;
    let line = select(f32(row), f32(col), columns);
    let goal = select(f32(col), f32(row), columns);
    let base = t0.y + t0.w * line;
    let span = 2.0 * f32(P.bins);
    let a = clamp((goal - 1.0 - base) / t0.z, -span, span);
    let c = clamp((goal + 1.0 - base) / t0.z, -span, span);
    let b0 = max(lo, i32(floor(min(a, c))));
    let b1 = min(hi, i32(ceil(max(a, c))));
    let q = (s * P.listLen + li) * P.bins;
    for (var b = b0; b <= b1; b++) {
      let tent = 1.0 - abs(base + t0.z * f32(b) - goal);
      if (tent > 0.0) { acc = acc + Q[q + u32(b)] * t1.x * tent; }
    }
  }
  return acc;
}

// Q[outOffset + (s * listLen + li) * bins + b] = A x.
@compute @workgroup_size(64, 1, 1)
fn forward(@builtin(global_invocation_id) gid : vec3<u32>) {
  if (gid.x >= P.bins || gid.y >= P.listLen || gid.z >= P.slices) { return; }
  Q[P.outOffset + (gid.z * P.listLen + gid.y) * P.bins + gid.x] = project(gid.z, gid.y, gid.x);
}

// The SART residual: Q[s][li][b] = (b - A x) / R where R is above the floor, else 0.
@compute @workgroup_size(64, 1, 1)
fn residual(@builtin(global_invocation_id) gid : vec3<u32>) {
  if (gid.x >= P.bins || gid.y >= P.listLen || gid.z >= P.slices) { return; }
  let j = L[P.listOffset + gid.y];
  let r = R[j * P.bins + gid.x];
  var value = 0.0;
  if (r > P.rowFloor) { value = (B[(gid.z * P.views + j) * P.bins + gid.x] - project(gid.z, gid.y, gid.x)) / r; }
  Q[(gid.z * P.listLen + gid.y) * P.bins + gid.x] = value;
}

// X[outOffset + s * m^2 + p] = A^T q.
@compute @workgroup_size(16, 16, 1)
fn back(@builtin(global_invocation_id) gid : vec3<u32>) {
  if (gid.x >= P.m || gid.y >= P.m || gid.z >= P.slices) { return; }
  X[P.outOffset + gid.z * P.m * P.m + gid.y * P.m + gid.x] = gather(gid.z, gid.y, gid.x);
}

// The SART update of a subset: x += lambda * A_s^T q / C_s where C_s is above the floor; then the optional clamp at 0.
@compute @workgroup_size(16, 16, 1)
fn update(@builtin(global_invocation_id) gid : vec3<u32>) {
  if (gid.x >= P.m || gid.y >= P.m || gid.z >= P.slices) { return; }
  let p = gid.y * P.m + gid.x;
  let k = gid.z * P.m * P.m + p;
  let c = C[P.colOffset + p];
  var x = X[k];
  if (c > P.colFloor) { x = x + P.lambda * gather(gid.z, gid.y, gid.x) / c; }
  if (P.nonNeg != 0u && x < 0.0) { x = 0.0; }
  X[k] = x;
}

// TV step, part 1 (TotalVariation.Smooth): the normalised forward-difference gradient per pixel into Q.
@compute @workgroup_size(16, 16, 1)
fn tv_gradient(@builtin(global_invocation_id) gid : vec3<u32>) {
  if (gid.x >= P.m || gid.y >= P.m || gid.z >= P.slices) { return; }
  let m = P.m;
  let k = gid.z * m * m + gid.y * m + gid.x;
  var gx = 0.0;
  var gy = 0.0;
  if (gid.x + 1u < m) { gx = X[k + 1u] - X[k]; }
  if (gid.y + 1u < m) { gy = X[k + m] - X[k]; }
  let n = sqrt(gx * gx + gy * gy + P.tvEps2);
  Q[2u * k] = gx / n;
  Q[2u * k + 1u] = gy / n;
}

// TV step, part 2: x += beta * div; on the iteration's last step, the optional clamp at 0.
@compute @workgroup_size(16, 16, 1)
fn tv_step(@builtin(global_invocation_id) gid : vec3<u32>) {
  if (gid.x >= P.m || gid.y >= P.m || gid.z >= P.slices) { return; }
  let m = P.m;
  let k = gid.z * m * m + gid.y * m + gid.x;
  var div = Q[2u * k] + Q[2u * k + 1u];
  if (gid.x > 0u) { div = div - Q[2u * (k - 1u)]; }
  if (gid.y > 0u) { div = div - Q[2u * (k - m) + 1u]; }
  var x = X[k] + P.tvBeta * div;
  if (P.lastStep != 0u && P.nonNeg != 0u && x < 0.0) { x = 0.0; }
  X[k] = x;
}
