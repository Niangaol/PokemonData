
const fs = require('fs'), zlib = require('zlib'), path = require('path');

function decodePNG(buf) {
  if (buf.readUInt32BE(0) !== 0x89504e47) throw new Error('not png');
  let pos = 8, width, height, bitDepth, colorType, interlace, palette = null;
  const idat = [];
  while (pos < buf.length) {
    const len = buf.readUInt32BE(pos);
    const type = buf.toString('ascii', pos + 4, pos + 8);
    const data = buf.subarray(pos + 8, pos + 8 + len);
    if (type === 'IHDR') { width = data.readUInt32BE(0); height = data.readUInt32BE(4); bitDepth = data[8]; colorType = data[9]; interlace = data[12]; }
    else if (type === 'IDAT') idat.push(data);
    else if (type === 'PLTE') palette = data;
    else if (type === 'IEND') break;
    pos += 12 + len;
  }
  if (interlace !== 0) throw new Error('interlaced');
  if (bitDepth !== 8) throw new Error('bitdepth ' + bitDepth);
  const channels = { 0: 1, 2: 3, 3: 1, 4: 2, 6: 4 }[colorType];
  if (!channels) throw new Error('colortype ' + colorType);
  const raw = zlib.inflateSync(Buffer.concat(idat));
  const bpp = channels, stride = width * bpp;
  const out = Buffer.alloc(height * stride);
  let p = 0;
  for (let y = 0; y < height; y++) {
    const f = raw[p++];
    const line = raw.subarray(p, p + stride); p += stride;
    const cur = out.subarray(y * stride, (y + 1) * stride);
    const prev = y > 0 ? out.subarray((y - 1) * stride, y * stride) : null;
    for (let x = 0; x < stride; x++) {
      const a = x >= bpp ? cur[x - bpp] : 0;
      const b = prev ? prev[x] : 0;
      const c = (prev && x >= bpp) ? prev[x - bpp] : 0;
      let v = line[x];
      if (f === 1) v += a; else if (f === 2) v += b; else if (f === 3) v += (a + b) >> 1;
      else if (f === 4) { const pa = Math.abs(b - c), pb = Math.abs(a - c), pc = Math.abs(a + b - 2 * c); v += (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c); }
      cur[x] = v & 255;
    }
  }
  return { width, height, channels: bpp, data: out, palette, colorType };
}

function rgb2hsv(r, g, b) {
  r /= 255; g /= 255; b /= 255;
  const mx = Math.max(r, g, b), mn = Math.min(r, g, b), d = mx - mn;
  let h = 0;
  if (d) {
    if (mx === r) h = ((g - b) / d) % 6; else if (mx === g) h = (b - r) / d + 2; else h = (r - g) / d + 4;
    h *= 60; if (h < 0) h += 360;
  }
  return [h, mx === 0 ? 0 : d / mx, mx];
}
function hsv2rgb(h, s, v) {
  h = ((h % 360) + 360) % 360;
  const c = v * s, x = c * (1 - Math.abs(((h / 60) % 2) - 1)), m = v - c;
  let r = 0, g = 0, b = 0;
  if (h < 60) [r, g, b] = [c, x, 0]; else if (h < 120) [r, g, b] = [x, c, 0];
  else if (h < 180) [r, g, b] = [0, c, x]; else if (h < 240) [r, g, b] = [0, x, c];
  else if (h < 300) [r, g, b] = [x, 0, c]; else [r, g, b] = [c, 0, x];
  return [Math.round((r + m) * 255), Math.round((g + m) * 255), Math.round((b + m) * 255)];
}
const hex = ([r, g, b]) => '#' + [r, g, b].map(v => Math.max(0, Math.min(255, Math.round(v))).toString(16).padStart(2, '0')).join('');
const dist = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1], a[2] - b[2]);

function analyze(px) {
  const { width, height, channels, data, palette, colorType } = px;
  const samples = [];
  for (let y = 0; y < height; y += 2) {
    for (let x = 0; x < width; x += 2) {
      const i = (y * width + x) * channels;
      let r, g, b, a = 255;
      if (colorType === 3) { const idx = data[i]; r = palette[idx * 3]; g = palette[idx * 3 + 1]; b = palette[idx * 3 + 2]; }
      else if (channels === 4) { r = data[i]; g = data[i + 1]; b = data[i + 2]; a = data[i + 3]; }
      else if (channels === 3) { r = data[i]; g = data[i + 1]; b = data[i + 2]; }
      else if (channels === 2) { r = g = b = data[i]; a = data[i + 1]; }
      else { r = g = b = data[i]; }
      if (a < 140) continue;
      samples.push([r, g, b]);
    }
  }
  const kept = samples.filter(([r, g, b]) => {
    const [, s, v] = rgb2hsv(r, g, b);
    if (v > 0.95) return false;
    if (v < 0.10) return false;
    if (s < 0.12 && v > 0.70) return false;
    return true;
  });
  const pool = kept.length > 60 ? kept : samples.filter(([r, g, b]) => rgb2hsv(r, g, b)[2] < 0.97);
  if (!pool.length) return null;
  // k-means k=4
  const K = 4, seedStep = Math.max(1, Math.floor(pool.length / 4000));
  const pts = pool.filter((_, i) => i % seedStep === 0);
  let cents = [0, 1, 2, 3].map(k => pts[Math.floor((k + 0.5) / K * pts.length)].slice());
  for (let it = 0; it < 10; it++) {
    const sum = Array.from({ length: K }, () => [0, 0, 0, 0]);
    for (const pt of pts) {
      let bi = 0, bd = Infinity;
      for (let k = 0; k < K; k++) { const d = dist(pt, cents[k]); if (d < bd) { bd = d; bi = k; } }
      sum[bi][0] += pt[0]; sum[bi][1] += pt[1]; sum[bi][2] += pt[2]; sum[bi][3]++;
    }
    for (let k = 0; k < K; k++) if (sum[k][3]) cents[k] = [sum[k][0] / sum[k][3], sum[k][1] / sum[k][3], sum[k][2] / sum[k][3]];
  }
  const counts = Array(K).fill(0);
  for (const pt of pts) { let bi = 0, bd = Infinity; for (let k = 0; k < K; k++) { const d = dist(pt, cents[k]); if (d < bd) { bd = d; bi = k; } } counts[bi]++; }
  let clusters = cents.map((c, i) => ({ c, n: counts[i] })).filter(x => x.n > 0);
  clusters.sort((a, b) => b.n - a.n);
  // 主色：数量 × 饱和度加权
  const scored = clusters.map(x => ({ ...x, score: x.n * (0.35 + rgb2hsv(...x.c)[1]) }));
  scored.sort((a, b) => b.score - a.score);
  const primary = scored[0].c;
  let secondary = null;
  for (const cl of clusters) { if (dist(cl.c, primary) > 55 && cl.n > pts.length * 0.06) { secondary = cl.c; break; } }
  if (!secondary) { const [h, s, v] = rgb2hsv(...primary); secondary = hsv2rgb(h + 42, Math.min(0.85, s * 0.85 + 0.1), Math.min(0.95, v * 0.92 + 0.1)); }
  // 提亮饱和度，让色彩更「精神」
  const boost = (c) => { const [h, s, v] = rgb2hsv(...c); return hsv2rgb(h, Math.min(0.92, s * 1.22 + 0.05), Math.min(0.98, v * 1.02 + 0.06)); };
  let pc = boost(primary), sc = boost(secondary);
  if (dist(pc, sc) < 42) { const [h, s, v] = rgb2hsv(...pc); sc = hsv2rgb(h + 40, Math.min(0.9, s * 0.8 + 0.08), Math.min(0.96, v * 0.95)); }
  return { c: [hex(pc), hex(sc)] };
}

const root = path.resolve(__dirname, '../../src/PokemonDex.Web/wwwroot/img');
const outDir = path.resolve(__dirname, '../src/theme');
fs.mkdirSync(outDir, { recursive: true });
const result = { dex: {}, forms: {} };
function scan(dir, target) {
  let ok = 0, bad = [];
  for (const f of fs.readdirSync(dir)) {
    if (!f.endsWith('.png')) continue;
    const stem = f.slice(0, -4);
    try { const r = analyze(decodePNG(fs.readFileSync(path.join(dir, f)))); if (r) { target[stem] = r.c; ok++; } else bad.push(stem); }
    catch (e) { bad.push(stem + ':' + e.message); }
  }
  return { ok, bad };
}
const a = scan(path.join(root, 'dex'), result.dex);
const b = scan(path.join(root, 'forms'), result.forms);
fs.writeFileSync(path.join(outDir, 'pokemon-colors.json'), JSON.stringify(result));
console.log('dex', a.ok, 'forms', b.ok);
console.log('dex bad', a.bad.slice(0, 8));
console.log('forms bad', b.bad.slice(0, 8));
console.log('samples', JSON.stringify({ '6': result.dex['6'], '25': result.dex['25'], '94': result.dex['94'], '448': result.dex['448'], '133': result.dex['133'] }));
