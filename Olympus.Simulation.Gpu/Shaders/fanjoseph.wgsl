// Fan-beam Joseph forward projection of image slices: the GPU twin of ImageForwardProjector (Olympus.Simulation,
// Physics/Ct/ImageForwardProjector.cs), same algorithm in f32. Each ray (view, channel) is reduced on the CPU, in double, to one line
// in pixel units: along columns (|dx| >= |dy|) the row coordinate at column c is a + c * b; along rows the column coordinate at row r
// is a + r * b. One sample per column (or row) inside the slice's box of non-zero pixels, linear interpolation along the other axis,
// zero outside the image; the sum times the ray's weight (pixel spacing over the direction cosine). One invocation per ray and slice.
// Core WGSL only (f32, no f16, no atomics). A dispatch covers views [viewStart, viewStart + viewCount) of every slice of the slab.

struct Params {
  matrix : u32,
  channels : u32,
  views : u32,
  slices : u32,
  viewStart : u32,
  viewCount : u32,
  pad0 : u32,
  pad1 : u32,
};

@group(0) @binding(0) var<storage, read> P : Params;
@group(0) @binding(1) var<storage, read> rays : array<vec4<f32>>;     // per (view, channel): mode (1 columns, 0 rows), a, b, weight
@group(0) @binding(2) var<storage, read> boxes : array<vec4<i32>>;    // per slice of the slab: c0, c1, r0, r1 (c1 < 0: empty)
@group(0) @binding(3) var<storage, read> img : array<f32>;            // the slab's images [slice][row][col]
@group(0) @binding(4) var<storage, read_write> out : array<f32>;      // the slab's line integrals [slice][view][channel]

fn pixel(base : u32, row : i32, col : i32) -> f32 {
  let m = i32(P.matrix);
  if (row < 0 || row >= m || col < 0 || col >= m) {
    return 0.0;
  }
  return img[base + u32(row) * P.matrix + u32(col)];
}

@compute @workgroup_size(64, 1, 1)
fn main(@builtin(global_invocation_id) gid : vec3<u32>) {
  let c = gid.x;
  let v = P.viewStart + gid.y;
  let s = gid.z;
  if (c >= P.channels || gid.y >= P.viewCount || s >= P.slices) {
    return;
  }
  let o = (s * P.views + v) * P.channels + c;
  let box = boxes[s];
  if (box.y < 0) {
    out[o] = 0.0;
    return;
  }
  let r = rays[v * P.channels + c];
  let base = s * P.matrix * P.matrix;
  var sum = 0.0;
  if (r.x > 0.5) {
    for (var col = box.x; col <= box.y; col = col + 1) {
      let t = r.y + f32(col) * r.z;
      let fl = floor(t);
      let i = i32(fl);
      if (i < box.z - 1 || i > box.w) {
        continue;
      }
      let f = t - fl;
      let a = pixel(base, i, col);
      let b = pixel(base, i + 1, col);
      sum = sum + (a + f * (b - a));
    }
  } else {
    for (var row = box.z; row <= box.w; row = row + 1) {
      let t = r.y + f32(row) * r.z;
      let fl = floor(t);
      let j = i32(fl);
      if (j < box.x - 1 || j > box.y) {
        continue;
      }
      let f = t - fl;
      let a = pixel(base, row, j);
      let b = pixel(base, row, j + 1);
      sum = sum + (a + f * (b - a));
    }
  }
  out[o] = sum * r.w;
}
