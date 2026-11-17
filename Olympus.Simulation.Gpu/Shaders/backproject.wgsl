// Pixel-driven backprojection of filtered half-turn parallel projections: the GPU twin of PixelDrivenBackprojection (Olympus.Simulation,
// Physics/Ct/FbpBackprojection.cs), same algorithm in f32. Per view j the bin coordinate of pixel (row, col) is
// u0_j + row * duRow_j + col * duCol_j (tables computed on the CPU in double); linear interpolation between bins i and i + 1, nothing
// outside [0, bins - 1). One invocation per pixel sums its views in order; the host multiplies by pi / views after reading back.
// Core WGSL only (f32, no f16, no atomics). A dispatch covers views [viewStart, viewStart + viewCount) of every slice of the slab,
// adding to the image when accumulate is 1, so each submit stays short.

struct Params {
  matrix : u32,
  views : u32,
  bins : u32,
  slices : u32,
  viewStart : u32,
  viewCount : u32,
  accumulate : u32,
  pad : u32,
};

@group(0) @binding(0) var<storage, read> P : Params;
@group(0) @binding(1) var<storage, read> viewTab : array<vec4<f32>>;   // per view: u0, duRow, duCol, unused
@group(0) @binding(2) var<storage, read> q : array<f32>;               // the slab's filtered values [slice][view][bin]
@group(0) @binding(3) var<storage, read_write> img : array<f32>;       // the slab's sums [slice][row][col]

@compute @workgroup_size(16, 16, 1)
fn main(@builtin(global_invocation_id) gid : vec3<u32>) {
  let col = gid.x;
  let row = gid.y;
  let s = gid.z;
  if (col >= P.matrix || row >= P.matrix || s >= P.slices) {
    return;
  }
  let last = i32(P.bins) - 1;
  let fr = f32(row);
  let fc = f32(col);
  var acc = 0.0;
  for (var j = P.viewStart; j < P.viewStart + P.viewCount; j = j + 1u) {
    let t = viewTab[j];
    let u = t.x + fr * t.y + fc * t.z;
    let fl = floor(u);
    let i = i32(fl);
    if (i < 0 || i >= last) {
      continue;
    }
    let f = u - fl;
    let base = (s * P.views + j) * P.bins + u32(i);
    let a = q[base];
    let b = q[base + 1u];
    acc = acc + (a + f * (b - a));
  }
  let k = (s * P.matrix + row) * P.matrix + col;
  if (P.accumulate != 0u) {
    img[k] = img[k] + acc;
  } else {
    img[k] = acc;
  }
}
