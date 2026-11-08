// Peak O brand generator (OLY-31). Design source, not app code: nothing in the app runs this.
//
// Draws the Peak O badge from an exact Gaussian, outlines the Inter wordmark, and writes the
// master SVGs, the 2x PNGs and the hand-tuned app icon (.ico) into Assets/.
//
//   npm i @resvg/resvg-js@2 opentype.js@2
//   INTER_DIR=/path/to/inter/extras/ttf node design/peak-o/build-brand.mjs
//
// INTER_DIR must hold Inter-SemiBold.ttf and Inter-Medium.ttf (Inter 4.1, SIL OFL; rsms/inter
// releases, "extras/ttf"). Run it from the repository root.

import fs from 'node:fs';
import path from 'node:path';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const { Resvg } = require('@resvg/resvg-js');
const opentype = require('opentype.js');

const INTER = process.env.INTER_DIR ?? '.';
const OUT = process.env.OUT_DIR ?? '.';
const loadFont = file => opentype.parse(fs.readFileSync(path.join(INTER, file)));
const semiBold = loadFont('Inter-SemiBold.ttf');
const medium = loadFont('Inter-Medium.ttf');

// ---------------------------------------------------------------- colours (brand guide §4)
const C = {
  ink: '#18181B', paper: '#EDEDED', black: '#000000', white: '#FFFFFF',
  tealDark: '#2BB3A6', tealLight: '#0B7268',
  tagDark: '#A3A3A8', tagLight: '#52525B',
  tile: '#0C0C0D',
};

// ---------------------------------------------------------------- badge geometry
// Master grid: 240 x 240 units, ring centre (120,120). Every other size is derived from this.
export const MASTER = {
  cx: 120, cy: 120,
  r: 96, ringW: 24,           // ring centreline radius and stroke: outer edge r+12 = 108
  peakW: 20,                  // peak stroke
  baseY: 160,                 // baseline (Gaussian floor), 40 below the centre
  amp: 99.5,                  // 98 + 1.5 apex overshoot: a blunted apex reads lower than it is
  sigma: 20,                  // Gaussian standard deviation
  blunt: 0.37,                // apex curvature factor (1 = pure Gaussian), see gaussianY()
  bluntW: 8,                  // width of the apex correction, in units
  halfSpan: 90,               // baseline runs cx +/- 90, its ends hidden under the ring stroke
};

// Centreline of the peak. Pure Gaussian y = base - A exp(-x^2 / 2 sigma^2) has its apex radius of
// curvature at sigma^2 / A = 4.0 units, less than half the stroke (10), so the stroke's inner edge
// would fold into a cusp and the apex would look like a sharp Λ. The apex correction replaces x^2 by
//   h(x) = x^2 - (1 - k) x^2 exp(-x^2 / 2w^2)
// which is x^2 away from the apex (|x| > 3w, the exact Gaussian), scales the apex curvature by k
// (radius 4.0 / 0.37 = 10.9 units, just over half the stroke) and stays monotonic, so the
// curve keeps one smooth hump and the same height.
function gaussianY(g, x) {
  const h = x * x - (1 - g.blunt) * x * x * Math.exp(-(x * x) / (2 * g.bluntW * g.bluntW));
  return g.baseY - g.amp * Math.exp(-h / (2 * g.sigma * g.sigma));
}

// Cubic Bezier path through the curve (Hermite segments, knots denser near the apex).
function peakPath(g) {
  const knots = [];
  const n = 24;
  for (let i = 0; i <= n; i++) {
    const t = -1 + (2 * i) / n;                       // -1..1
    knots.push(g.halfSpan * Math.sign(t) * Math.abs(t) ** 1.6);
  }
  const f = x => gaussianY(g, x);
  const d = x => (f(x + 1e-4) - f(x - 1e-4)) / 2e-4;
  const p = (x, y) => `${(g.cx + x).toFixed(3)} ${y.toFixed(3)}`;
  let s = `M${p(knots[0], f(knots[0]))}`;
  for (let i = 1; i < knots.length; i++) {
    const a = knots[i - 1], b = knots[i], dx = (b - a) / 3;
    s += ` C${p(a + dx, f(a) + d(a) * dx)} ${p(b - dx, f(b) - d(b) * dx)} ${p(b, f(b))}`;
  }
  return s;
}

// Badge = peak under the ring, so the baselines seem to come out of the ring.
function badge(g, ring, peak, tx = 0, ty = 0, k = 1) {
  return `<g transform="translate(${tx} ${ty}) scale(${k})">` +
    `<path d="${peakPath(g)}" fill="none" stroke="${peak}" stroke-width="${g.peakW}" stroke-linecap="butt" stroke-linejoin="round"/>` +
    `<circle cx="${g.cx}" cy="${g.cy}" r="${g.r}" fill="none" stroke="${ring}" stroke-width="${g.ringW}"/>` +
    `</g>`;
}

// ---------------------------------------------------------------- wordmark (outlined)
function setLine(font, text, size, tracking) {
  // Returns glyph paths placed with kerning + tracking (tracking in em, not after the last glyph).
  const glyphs = [...text].map(ch => font.charToGlyph(ch));   // no GSUB: caps need none
  const scale = size / font.unitsPerEm;
  let x = 0;
  const parts = [];
  glyphs.forEach((gl, i) => {
    parts.push({ gl, x });
    x += gl.advanceWidth * scale;
    if (i < glyphs.length - 1) x += font.getKerningValue(gl, glyphs[i + 1]) * scale + tracking * size;
  });
  // Ink extent: first glyph's left side bearing to last glyph's right edge.
  const first = parts[0].gl.getBoundingBox(), last = parts.at(-1).gl.getBoundingBox();
  const inkLeft = first.x1 * scale;
  const inkRight = parts.at(-1).x + last.x2 * scale;
  return {
    width: inkRight - inkLeft,
    path: (ox, baseline) => parts
      .map(({ gl, x: gx }) => gl.getPath(ox - inkLeft + gx, baseline, size).toPathData(2))
      .join(''),
  };
}

const D = 2 * (MASTER.r + MASTER.ringW / 2);           // ring outer diameter: 216
const capRatio = semiBold.tables.os2.sCapHeight / semiBold.unitsPerEm;   // 0.727
const L = {
  gap: 0.26 * D,                                       // badge to wordmark
  cap: 0.36 * D,                                       // wordmark cap height
  tagCap: 0.36 * D * 0.31,                             // tagline cap height = 0.31 wordmark cap
  tagGap: 0.42 * 0.36 * D,                             // wordmark baseline to tagline cap top
  wordTracking: 0.10,                                  // em
};
const word = setLine(semiBold, 'OLYMPUS', L.cap / capRatio, L.wordTracking);
// Tagline tracking is solved so the tagline ends exactly under the wordmark's last letter.
const tagSize = L.tagCap / (medium.tables.os2.sCapHeight / medium.unitsPerEm);
const tagText = 'MEDICAL PHYSICS SOLUTIONS';
let lo = 0, hi = 1;
for (let i = 0; i < 40; i++) {
  const mid = (lo + hi) / 2;
  if (setLine(medium, tagText, tagSize, mid).width > word.width) hi = mid; else lo = mid;
}
const tag = setLine(medium, tagText, tagSize, lo);

function lockup(ring, peak, wordFill, tagFill) {
  // Tight artboard: ring outer edge at x = 0, y = 0. Text block centred on the ring centre.
  const off = D / 2 - MASTER.cx;                        // move ring outer edge to 0
  const textX = D + L.gap;
  const block = L.cap + L.tagGap + L.tagCap;
  const wordBase = D / 2 - block / 2 + L.cap;
  const tagBase = wordBase + L.tagGap + L.tagCap;
  const w = Math.ceil(textX + word.width), h = D;
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" width="${w}" height="${h}" viewBox="0 0 ${w} ${h}">` +
    `<title>Olympus - Medical Physics Solutions</title>` +
    badge(MASTER, ring, peak, off, off) +
    `<path fill="${wordFill}" d="${word.path(textX, wordBase)}"/>` +
    `<path fill="${tagFill}" d="${tag.path(textX, tagBase)}"/>` +
    `</svg>`;
  return { svg, w, h };
}

function badgeOnly(ring, peak) {
  const off = D / 2 - MASTER.cx;
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${D}" height="${D}" viewBox="0 0 ${D} ${D}">` +
    `<title>Olympus</title>${badge(MASTER, ring, peak, off, off)}</svg>`;
}

// ---------------------------------------------------------------- app icon frames
// Large frames (48 px and up) are the master badge scaled onto the tile. 16-40 px frames are
// redrawn on the pixel grid: heavier strokes, a wider and blunter peak, baseline on whole pixels.
function iconFrame(s) {
  const tileR = s * 0.22;
  let g, k, t;
  if (s >= 48) {
    k = (0.78 * s) / D;                                 // ring outer edge = 78% of the tile
    g = MASTER;
    t = s / 2 - MASTER.cx * k;
  } else {
    // Hand-tuned per size, in pixels (k = 1, no transform). Peak stroke edges sit on whole
    // pixels; the apex clears the ring's inner edge by at least 1 px; the baseline ends on the
    // ring's centreline so no teal shows outside the ring.
    const T = {
      16: { r: 6, ringW: 2, peakW: 2, baseY: 11, amp: 5.8, sigmaK: 0.31 },
      20: { r: 8, ringW: 2, peakW: 2, baseY: 14, amp: 8.6, sigmaK: 0.27 },
      24: { r: 9.75, ringW: 2.5, peakW: 2, baseY: 16, amp: 10, sigmaK: 0.24 },
      32: { r: 13, ringW: 3, peakW: 3, baseY: 21.5, amp: 13.5, sigmaK: 0.22 },
      40: { r: 16.25, ringW: 4, peakW: 4, baseY: 27, amp: 17, sigmaK: 0.22 },
    }[s];
    const off = T.baseY - s / 2;
    T.sigma = T.sigmaK * T.amp;
    T.bluntW = 0.4 * T.sigma; T.blunt = 0.45;
    T.halfSpan = Math.sqrt(T.r * T.r - off * off) - T.ringW / 4;
    g = { ...T, cx: s / 2, cy: s / 2 };
    k = 1; t = 0;
  }
  return `<svg xmlns="http://www.w3.org/2000/svg" width="${s}" height="${s}" viewBox="0 0 ${s} ${s}">` +
    `<rect width="${s}" height="${s}" rx="${tileR}" fill="${C.tile}"/>` +
    badge(g, C.paper, C.tealDark, t, t, k) + `</svg>`;
}

// ---------------------------------------------------------------- output helpers
const render = (svg, width) =>
  new Resvg(svg, { fitTo: { mode: 'width', value: width }, shapeRendering: 2 }).render();
const writePng = (file, svg, width) => fs.writeFileSync(file, render(svg, width).asPng());

function ico(sizes, file) {
  // 16-64 px as 32-bit BMP frames (best compatibility), 256 px as PNG.
  const frames = sizes.map(s => {
    const img = render(iconFrame(s), s);
    if (s >= 256) return { s, data: Buffer.from(img.asPng()) };
    const px = img.pixels;                              // RGBA, top-down
    const hdr = Buffer.alloc(40);
    hdr.writeUInt32LE(40, 0); hdr.writeInt32LE(s, 4); hdr.writeInt32LE(s * 2, 8);
    hdr.writeUInt16LE(1, 12); hdr.writeUInt16LE(32, 14); hdr.writeUInt32LE(s * s * 4, 20);
    const xor = Buffer.alloc(s * s * 4);
    for (let y = 0; y < s; y++) for (let x = 0; x < s; x++) {
      const si = (y * s + x) * 4, di = ((s - 1 - y) * s + x) * 4;
      xor[di] = px[si + 2]; xor[di + 1] = px[si + 1]; xor[di + 2] = px[si]; xor[di + 3] = px[si + 3];
    }
    const andRow = Math.ceil(s / 32) * 4;
    return { s, data: Buffer.concat([hdr, xor, Buffer.alloc(andRow * s)]) };
  });
  const head = Buffer.alloc(6 + 16 * frames.length);
  head.writeUInt16LE(0, 0); head.writeUInt16LE(1, 2); head.writeUInt16LE(frames.length, 4);
  let offset = head.length;
  frames.forEach((f, i) => {
    const o = 6 + 16 * i;
    head.writeUInt8(f.s >= 256 ? 0 : f.s, o); head.writeUInt8(f.s >= 256 ? 0 : f.s, o + 1);
    head.writeUInt16LE(1, o + 4); head.writeUInt16LE(32, o + 6);
    head.writeUInt32LE(f.data.length, o + 8); head.writeUInt32LE(offset, o + 12);
    offset += f.data.length;
  });
  fs.writeFileSync(file, Buffer.concat([head, ...frames.map(f => f.data)]));
}

// ---------------------------------------------------------------- build
const logos = path.join(OUT, 'Assets/Logos');
const icons = path.join(OUT, 'Assets/Icons');
// Everything under Assets/ is embedded in the exe, so only what the app shows goes there.
// One-colour masters (print, fax, partner material) stay in design/.
const masters = path.join(OUT, 'design/peak-o/masters');
const dirFor = name => (name.startsWith('one-colour') ? masters : logos);
fs.mkdirSync(masters, { recursive: true });
fs.mkdirSync(logos, { recursive: true });
fs.mkdirSync(icons, { recursive: true });

const variants = {
  'on-dark': lockup(C.paper, C.tealDark, C.paper, C.tagDark),
  'on-light': lockup(C.ink, C.tealLight, C.ink, C.tagLight),
  'one-colour-black': lockup(C.black, C.black, C.black, C.black),
  'one-colour-white': lockup(C.white, C.white, C.white, C.white),
};
for (const [name, v] of Object.entries(variants)) {
  fs.writeFileSync(path.join(dirFor(name), `Olympus Logo-${name}.svg`), v.svg + '\n');
  writePng(path.join(dirFor(name), `Olympus Logo-${name}.png`), v.svg, 1440);   // 2x of 720 px
}
const badges = {
  'on-dark': badgeOnly(C.paper, C.tealDark),
  'on-light': badgeOnly(C.ink, C.tealLight),
  'one-colour-black': badgeOnly(C.black, C.black),
  'one-colour-white': badgeOnly(C.white, C.white),
};
for (const [name, svg] of Object.entries(badges)) {
  fs.writeFileSync(path.join(dirFor(name), `Olympus Badge-${name}.svg`), svg + '\n');
  writePng(path.join(dirFor(name), `Olympus Badge-${name}.png`), svg, 256);
}

fs.writeFileSync(path.join(icons, 'Olympus Icon.svg'), iconFrame(256) + '\n');
writePng(path.join(icons, 'Olympus Icon.png'), iconFrame(256), 256);
ico([16, 20, 24, 32, 40, 48, 64, 256], path.join(icons, 'Olympus Icon.ico'));

if (process.env.FRAMES_DIR) {
  for (const s of [16, 20, 24, 32, 40, 48, 64, 256])
    writePng(path.join(process.env.FRAMES_DIR, `icon-${s}.png`), iconFrame(s), s);
}
console.log(`word ${word.width.toFixed(1)}  tag tracking ${lo.toFixed(3)} em  tag size ${tagSize.toFixed(1)}`);
