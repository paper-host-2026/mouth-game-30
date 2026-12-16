// 歯の形をプログラムで作る（Unity 側の ToothGen.cs と同じ計算）
// three.js は Unity と奥行きの向き（z）が逆なので、z をひっくり返して作る
export const W = [0.86, 0.68, 0.78, 0.72, 1.00, 0.90];
export const D = [0.62, 0.58, 0.78, 0.84, 1.00, 0.92];
export const H = [1.10, 1.00, 1.14, 0.92, 0.84, 0.78];
const NA = 36, NV = 14, NC = 8, ROOT = -0.5;
const clamp01 = (v) => Math.max(0, Math.min(1, v));
const bulge = (v) => 0.86 + 0.14 * Math.sin(Math.PI * clamp01(v));
export function A(k, v) { let a = W[k] * 0.5 * bulge(v); if (k <= 1) a *= 1 - 0.06 * v; if (k === 2) a *= 1 - 0.28 * v * v; return a; }
export function B(k, v) { let b = D[k] * 0.5 * bulge(v); if (k <= 1) b *= 1 - 0.70 * Math.pow(clamp01(v), 1.4); else if (k === 2) b *= 1 - 0.38 * v * v; return b; }
function sec(k, v, ang) { const c = Math.cos(ang), s = Math.sin(ang), e = 2 / (k >= 3 ? 3.0 : 2.4); return [A(k, v) * Math.sign(c) * Math.pow(Math.abs(c), e), B(k, v) * Math.sign(s) * Math.pow(Math.abs(s), e)]; }
const G = (x, z, cx, cz, sg) => Math.exp(-((x - cx) ** 2 + (z - cz) ** 2) / (2 * sg * sg));
function top(k, x, z, r) {
  const w = W[k], d = D[k];
  if (k <= 1) return 0.025 * Math.sin(x / w * 3 * Math.PI) * (1 - r);
  if (k === 2) return 0.11 * Math.pow(1 - r * r, 1.5); // 犬歯：先を丸く
  if (k === 3) { const sg = 0.16 * w; return 0.17 * (G(x, z, 0, 0.2 * d, sg) + 0.8 * G(x, z, 0, -0.2 * d, sg)) - 0.05 * G(x, z, 0, 0, 0.1 * w); }
  const sg = 0.14 * w; return 0.15 * (G(x, z, 0.22 * w, 0.2 * d, sg) + G(x, z, -0.22 * w, 0.2 * d, sg) + G(x, z, 0.22 * w, -0.2 * d, sg) + 0.85 * G(x, z, -0.22 * w, -0.2 * d, sg)) - 0.07 * G(x, z, 0, 0, 0.12 * w);
}
// 表面の点（u: 横 -1〜1、v: 高さ 0〜1）。three.js 用に z を反転
export function face(k, u, v, lift = 0.03) {
  return [u * A(k, v) * 0.8, v * H[k], -(B(k, v) * Math.sqrt(Math.max(0, 1 - 0.5 * u * u)) + lift)];
}
function finish(THREE, pos, idx, testI, outward) {
  const g = new THREE.BufferGeometry();
  g.setAttribute("position", new THREE.Float32BufferAttribute(pos, 3)); g.setIndex(idx); g.computeVertexNormals();
  const n = g.attributes.normal; const o = outward(testI);
  if (n.getX(testI) * o[0] + n.getY(testI) * o[1] + n.getZ(testI) * o[2] < 0) {
    for (let t = 0; t < idx.length; t += 3) { const a = idx[t + 1]; idx[t + 1] = idx[t + 2]; idx[t + 2] = a; }
    g.setIndex(idx); g.computeVertexNormals();
  }
  return g;
}
export function toothGeometry(THREE, k) {
  const pos = [], idx = [], h = H[k], rings = [];
  rings.push((a) => { const p = sec(k, 0, a); return [p[0] * 0.55, ROOT, p[1] * 0.55]; });
  for (let i = 0; i <= NV; i++) { const v = i / NV; rings.push((a) => { const p = sec(k, v, a); return [p[0], v * h, p[1]]; }); }
  for (let i = 1; i < NC; i++) { const r = 1 - i / NC; rings.push((a) => { const p = sec(k, 1, a); const x = p[0] * r, z = p[1] * r; return [x, h + top(k, x, z, r) * (1 - Math.pow(r, 6)), z]; }); }
  for (const f of rings) for (let j = 0; j < NA; j++) { const p = f(j * Math.PI * 2 / NA); pos.push(p[0], p[1], -p[2]); }
  const center = pos.length / 3; pos.push(0, h + top(k, 0, 0, 0), 0);
  const bottom = pos.length / 3; pos.push(0, ROOT - 0.05, 0);
  const R = rings.length;
  for (let i = 0; i < R - 1; i++) for (let j = 0; j < NA; j++) {
    const a = i * NA + j, b = i * NA + (j + 1) % NA, c = (i + 1) * NA + j, d = (i + 1) * NA + (j + 1) % NA;
    idx.push(a, c, b, b, c, d);
  }
  const last = (R - 1) * NA;
  for (let j = 0; j < NA; j++) idx.push(last + j, center, last + (j + 1) % NA);
  for (let j = 0; j < NA; j++) idx.push(j, (j + 1) % NA, bottom);
  const test = (2 + NV / 2) * NA;
  return finish(THREE, pos, idx, test, (i) => [pos[i * 3], 0, pos[i * 3 + 2]]);
}
export function lumpGeometry(THREE, seed, rough) {
  let s = seed; const rnd = () => { s = (s * 16807) % 2147483647; return s / 2147483647; };
  const NU = 18, NW = 12, pos = [], idx = [], bumps = [];
  for (let i = 0; i < 7; i++) { const v = [rnd() * 2 - 1, rnd() * 2 - 1, rnd() * 2 - 1]; const l = Math.hypot(...v) || 1; bumps.push([v[0] / l, v[1] / l, v[2] / l, rnd()]); }
  for (let i = 0; i <= NW; i++) { const th = Math.PI * i / NW; for (let j = 0; j < NU; j++) {
    const ph = Math.PI * 2 * j / NU; const d = [Math.sin(th) * Math.cos(ph), Math.cos(th), Math.sin(th) * Math.sin(ph)];
    let r = 0.5; for (const b of bumps) r += rough * b[3] * Math.max(0, d[0] * b[0] + d[1] * b[1] + d[2] * b[2] - 0.4);
    pos.push(d[0] * r, d[1] * r, d[2] * r);
  } }
  for (let i = 0; i < NW; i++) for (let j = 0; j < NU; j++) { const a = i * NU + j, b = i * NU + (j + 1) % NU, c = (i + 1) * NU + j, d = (i + 1) * NU + (j + 1) % NU; idx.push(a, b, c, b, d, c); }
  const t0 = (NW / 2) * NU;
  return finish(THREE, pos, idx, t0, (i) => [pos[i * 3], pos[i * 3 + 1], pos[i * 3 + 2]]);
}
// 歯ぐきの帯（Unity の ToothGen.Gum と同じ形。z は反転）
export function gumGeometry(THREE, xs, ws, sign, zOf, depthBack) {
  const pos = [], idx = []; const x0 = xs[0] - ws[0] * 0.7, x1 = xs[xs.length - 1] + ws[ws.length - 1] * 0.7; const NX = 160, NY = 7;
  const edge = (x) => { let best = 9, bi = 0; xs.forEach((c, i) => { const d = Math.abs(x - c); if (d < best) { best = d; bi = i; } }); const t = clamp01(best / (ws[bi] * 0.5)); return 0.06 + 0.22 * t * t; };
  for (let i = 0; i <= NX; i++) { const x = x0 + (x1 - x0) * i / NX; const e = edge(x), z = zOf(x);
    for (let j = 0; j <= NY; j++) { const t = j / NY; const y = e + (-1.6 - e) * t; const bl = Math.sin(Math.PI * Math.min(1, t * 1.6)) * 0.22; const zz = z - 0.22 - bl + t * t * depthBack; pos.push(x, sign * y, -zz); } }
  for (let i = 0; i < NX; i++) for (let j = 0; j < NY; j++) { const a = i * (NY + 1) + j, b = (i + 1) * (NY + 1) + j, c = i * (NY + 1) + j + 1, d = (i + 1) * (NY + 1) + j + 1; idx.push(a, b, c, b, d, c); }
  const mid = (NX / 2) * (NY + 1) + 2;
  return finish(THREE, pos, idx, mid, () => [0, 0, 1]);
}
