// Analytic fan-beam ray caster: the GPU twin of AnalyticProjector (Olympus.Simulation, Physics/Ct/AnalyticProjector*.cs) in f32.
// One invocation per (channel, view, detector row). For each sub-ray (focal-spot point x detector-aperture point, weights from the
// host's SubRayPattern) every phantom region active at the row's z whose xy bounds meet the segment is intersected primitive by
// primitive (ellipsoid, finite elliptic cylinder, box: convex, so one interval each, clipped to the source-detector segment); the
// events are sorted and each piece between two events goes to the first region in winning order whose CSG program holds at its
// midpoint, exactly as the CPU's interval priority resolution does. Then p = -ln( sum_s w_s sum_E w_E exp(-LI_s(E)) ), with
// LI(E) = sum_m mu_m(E) L_m - mu_world(E) L_covered (air-calibrated). A ray with more primitives or regions than the local arrays
// hold writes OVERFLOW, and the host recomputes it on the CPU. Core WGSL only (f32, no f16, no atomics, no subgroups).

struct Params {
  nChan : u32,
  nViews : u32,
  viewStart : u32,
  rowStart : u32,
  nRows : u32,
  nFocal : u32,
  nDet : u32,
  nE : u32,
  nMat : u32,
  viewOffset : u32,     // in rayTab (vec4 units): (cos beta, sin beta) per view
  rowHeadOffset : u32,  // in ints: (first index, count) of each row's active regions
  groupOffset : u32,    // in ints: energy group of each channel
  muOffset : u32,       // in phys: mu[(group * nMat + m) * nE + e], 1/mm
  worldMuOffset : u32,  // in phys: mu_world[group * nE + e], 1/mm
  rowZOffset : u32,     // in phys: isocentre z of each detector row, mm (the rays lie in that plane)
  pad : u32,
};

struct Prim {
  a0 : vec4<f32>,  // world-to-local rotation, row 0; w = size x (semi-axis or half-size, mm)
  a1 : vec4<f32>,  // row 1; w = size y
  a2 : vec4<f32>,  // row 2; w = size z (cylinder: half-length)
  c : vec4<f32>,   // centre (local origin) in the scanner frame, mm; w = kind (0 ellipsoid, 1 cylinder, 2 box, 3 empty)
};

struct Region {
  lo : vec4<f32>,   // min x, min y (mm), density scale, unused
  hi : vec4<f32>,   // max x, max y (mm)
  info : vec4<u32>, // material, program start, program length, first primitive
  more : vec4<u32>, // primitive count
};

@group(0) @binding(0) var<storage, read> P : Params;
@group(0) @binding(1) var<storage, read> rayTab : array<vec4<f32>>;  // per sub-ray: (Fu, Fv, du, dv), (sMin, sMax, weight, 0); then views
@group(0) @binding(2) var<storage, read> prims : array<Prim>;
@group(0) @binding(3) var<storage, read> regions : array<Region>;
@group(0) @binding(4) var<storage, read> ints : array<u32>;          // programs, row region lists, row heads, channel groups
@group(0) @binding(5) var<storage, read> phys : array<f32>;          // channel weights [c * nE + e], mu, mu_world
@group(0) @binding(6) var<storage, read_write> outp : array<f32>;    // [row in slab][view][channel]

const MAX_PRIMS : u32 = 64u;
const MAX_EVENTS : u32 = 128u;
const MAX_REGIONS : u32 = 32u;
const MAX_MATERIALS : u32 = 16u;
const BIG : f32 = 3.0e38;
const TINY : f32 = 1.0e-30;
const OP_SHIFT : u32 = 28u;
const ARG_MASK : u32 = 0x0fffffffu;
const OVERFLOW : f32 = -3.0e38; // "recompute on the CPU" (no projection value is anywhere near it)

var<private> lo : array<f32, 64>;
var<private> hi : array<f32, 64>;
var<private> ev : array<f32, 128>;
var<private> hitRegion : array<u32, 32>;
var<private> hitBase : array<u32, 32>;
var<private> W : array<f32, 16>;

// Interval [lo, hi] of the line F + s d (s in [sMin, sMax]) inside the primitive; empty as (BIG, -BIG).
fn interval(p : Prim, F : vec3<f32>, d : vec3<f32>, sMin : f32, sMax : f32) -> vec2<f32> {
  let kind = u32(p.c.w);
  let q = F - p.c.xyz;
  let o = vec3<f32>(dot(p.a0.xyz, q), dot(p.a1.xyz, q), dot(p.a2.xyz, q));
  let dl = vec3<f32>(dot(p.a0.xyz, d), dot(p.a1.xyz, d), dot(p.a2.xyz, d));
  let size = vec3<f32>(p.a0.w, p.a1.w, p.a2.w);
  var a = BIG;
  var b = -BIG;
  if (kind == 0u) {
    let os = o / size;
    let ds = dl / size;
    let qa = dot(ds, ds);
    let tc = -dot(os, ds) / qa;
    let m = os + tc * ds;
    let h2 = (1.0 - dot(m, m)) / qa;
    if (h2 > 0.0) {
      let h = sqrt(h2);
      a = tc - h;
      b = tc + h;
    }
  } else if (kind == 1u) {
    var zLo = -BIG;
    var zHi = BIG;
    if (abs(dl.z) > TINY) {
      let t0 = (-size.z - o.z) / dl.z;
      let t1 = (size.z - o.z) / dl.z;
      zLo = min(t0, t1);
      zHi = max(t0, t1);
    } else if (abs(o.z) > size.z) {
      return vec2<f32>(BIG, -BIG);
    }
    let ox = o.x / size.x;
    let oy = o.y / size.y;
    let dx = dl.x / size.x;
    let dy = dl.y / size.y;
    let qa = dx * dx + dy * dy;
    if (qa > TINY) {
      let tc = -(ox * dx + oy * dy) / qa;
      let mx = ox + tc * dx;
      let my = oy + tc * dy;
      let h2 = (1.0 - (mx * mx + my * my)) / qa;
      if (h2 > 0.0) {
        let h = sqrt(h2);
        a = max(tc - h, zLo);
        b = min(tc + h, zHi);
      }
    } else if (ox * ox + oy * oy <= 1.0 && zHi < BIG && zLo > -BIG) {
      a = zLo;
      b = zHi;
    }
  } else if (kind == 2u) {
    a = -BIG;
    b = BIG;
    for (var k = 0u; k < 3u; k = k + 1u) {
      if (abs(dl[k]) > TINY) {
        let t0 = (-size[k] - o[k]) / dl[k];
        let t1 = (size[k] - o[k]) / dl[k];
        a = max(a, min(t0, t1));
        b = min(b, max(t0, t1));
      } else if (abs(o[k]) > size[k]) {
        return vec2<f32>(BIG, -BIG);
      }
    }
    if (a <= -BIG || b >= BIG) {
      return vec2<f32>(BIG, -BIG);
    }
  }
  a = max(a, sMin);
  b = min(b, sMax);
  if (b > a) {
    return vec2<f32>(a, b);
  }
  return vec2<f32>(BIG, -BIG);
}

// True when the segment [sMin, sMax] of F + s d meets the region's xy bounds (a conservative slab test).
fn meetsBounds(r : Region, F : vec3<f32>, d : vec3<f32>, sMin : f32, sMax : f32) -> bool {
  var a = sMin;
  var b = sMax;
  for (var k = 0u; k < 2u; k = k + 1u) {
    if (abs(d[k]) > TINY) {
      let t0 = (r.lo[k] - F[k]) / d[k];
      let t1 = (r.hi[k] - F[k]) / d[k];
      a = max(a, min(t0, t1));
      b = min(b, max(t0, t1));
    } else if (F[k] < r.lo[k] || F[k] > r.hi[k]) {
      return false;
    }
  }
  return b >= a;
}

// The region's CSG program evaluated at s (a stack of booleans in one u32).
fn holds(r : Region, base : u32, s : f32) -> bool {
  var st = 0u;
  let start = r.info.y;
  for (var i = start; i < start + r.info.z; i = i + 1u) {
    let code = ints[i];
    let op = code >> OP_SHIFT;
    if (op == 0u) {
      let k = base + (code & ARG_MASK);
      st = (st << 1u) | select(0u, 1u, lo[k] <= s && s < hi[k]);
    } else {
      let y = st & 1u;
      let x = (st >> 1u) & 1u;
      st = st >> 2u;
      var v = x & (1u - y);
      if (op == 1u) {
        v = x | y;
      } else if (op == 2u) {
        v = x & y;
      }
      st = (st << 1u) | v;
    }
  }
  return (st & 1u) == 1u;
}

@compute @workgroup_size(64, 1, 1)
fn main(@builtin(global_invocation_id) gid : vec3<u32>) {
  let ch = gid.x;
  if (ch >= P.nChan || gid.z >= P.nRows) {
    return;
  }
  let view = P.viewStart + gid.y;
  let rowLocal = gid.z;
  let row = P.rowStart + rowLocal;
  let cs = rayTab[P.viewOffset + view].xy;
  let rowFirst = ints[P.rowHeadOffset + 2u * row];
  let rowCount = ints[P.rowHeadOffset + 2u * row + 1u];
  let group = ints[P.groupOffset + ch];
  let z = phys[P.rowZOffset + row];
  let nSub = P.nFocal * P.nDet;
  var intensity = 0.0;
  var overflow = false;

  for (var k = 0u; k < nSub; k = k + 1u) {
    let t0 = rayTab[2u * (ch * nSub + k)];
    let t1 = rayTab[2u * (ch * nSub + k) + 1u];
    // foot point and direction: source frame (u, v) rotated by the view angle; the rays lie in the row's plane
    let F = vec3<f32>(t0.x * cs.x - t0.y * cs.y, t0.x * cs.y + t0.y * cs.x, z);
    let d = vec3<f32>(t0.z * cs.x - t0.w * cs.y, t0.z * cs.y + t0.w * cs.x, 0.0);
    let sMin = t1.x;
    let sMax = t1.y;
    var nP = 0u;
    var nEv = 0u;
    var nR = 0u;
    for (var j = 0u; j < rowCount; j = j + 1u) {
      let ri = ints[rowFirst + j];
      let r = regions[ri];
      if (!meetsBounds(r, F, d, sMin, sMax)) {
        continue;
      }
      let count = r.more.x;
      if (nP + count > MAX_PRIMS || nR >= MAX_REGIONS) {
        overflow = true;
        break;
      }
      var hitAny = false;
      for (var i = 0u; i < count; i = i + 1u) {
        let iv = interval(prims[r.info.w + i], F, d, sMin, sMax);
        lo[nP + i] = iv.x;
        hi[nP + i] = iv.y;
        if (iv.y > iv.x) {
          hitAny = true;
          ev[nEv] = iv.x;
          ev[nEv + 1u] = iv.y;
          nEv = nEv + 2u;
        }
      }
      if (hitAny) {
        hitRegion[nR] = ri;
        hitBase[nR] = nP;
        nR = nR + 1u;
        nP = nP + count;
      }
    }
    if (overflow) {
      break;
    }
    // insertion sort of the events
    for (var i = 1u; i < nEv; i = i + 1u) {
      let x = ev[i];
      var j = i;
      loop {
        if (j == 0u || ev[j - 1u] <= x) {
          break;
        }
        ev[j] = ev[j - 1u];
        j = j - 1u;
      }
      ev[j] = x;
    }
    for (var m = 0u; m < MAX_MATERIALS; m = m + 1u) {
      W[m] = 0.0;
    }
    var covered = 0.0;
    for (var e = 0u; e + 1u < nEv; e = e + 1u) {
      let a = ev[e];
      let b = ev[e + 1u];
      if (b <= a) {
        continue;
      }
      let mid = 0.5 * (a + b);
      for (var i = 0u; i < nR; i = i + 1u) {
        let r = regions[hitRegion[i]];
        if (holds(r, hitBase[i], mid)) {
          W[r.info.x] = W[r.info.x] + (b - a) * r.lo.z;
          covered = covered + (b - a);
          break;
        }
      }
    }
    var sum = 0.0;
    for (var e = 0u; e < P.nE; e = e + 1u) {
      let w = phys[ch * P.nE + e];
      if (w == 0.0) {
        continue;
      }
      var li = -phys[P.worldMuOffset + group * P.nE + e] * covered;
      for (var m = 0u; m < P.nMat; m = m + 1u) {
        li = li + phys[P.muOffset + (group * P.nMat + m) * P.nE + e] * W[m];
      }
      sum = sum + w * exp(-li);
    }
    intensity = intensity + t1.z * sum;
  }
  let o = (rowLocal * P.nViews + view) * P.nChan + ch;
  if (overflow) {
    outp[o] = OVERFLOW;
  } else {
    outp[o] = -log(intensity);
  }
}
