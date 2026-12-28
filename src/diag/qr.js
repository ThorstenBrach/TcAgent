/* A QR code as SVG (ISO/IEC 18004, versions 1-10: up to 213 characters, error correction M). A short text of capitals, digits and
   : / . - + * $ % is packed closer and gets the stronger correction Q: 21 x 21 for a sticker. For the address a phone
   scans; nothing is loaded from outside. SPDX-License-Identifier: MIT */
"use strict";
const Qr = (() => {
  const TOTAL = [26, 44, 70, 100, 134, 172, 196, 242, 292, 346], ECC = [10, 16, 26, 18, 24, 16, 18, 22, 22, 26], BLOCKS = [1, 1, 1, 2, 2, 4, 4, 4, 5, 5];
  const ALIGN = [[], [6, 18], [6, 22], [6, 26], [6, 30], [6, 34], [6, 22, 38], [6, 24, 42], [6, 26, 46], [6, 28, 50]];
  const EXP = [], LOG = []; for (let i = 0, x = 1; i < 255; i++) { EXP[i] = x; LOG[x] = i; x <<= 1; if (x > 255) x ^= 0x11D; }
  const mul = (a, b) => a && b ? EXP[(LOG[a] + LOG[b]) % 255] : 0;

  /** Reed-Solomon: the n correction bytes of a block */
  function correction(data, n) {
    let g = [1]; for (let i = 0; i < n; i++) { const h = new Array(g.length + 1).fill(0); g.forEach((c, j) => { h[j] ^= c; h[j + 1] ^= mul(c, EXP[i]); }); g = h; }
    const r = new Array(n).fill(0); for (const b of data) { const f = b ^ r.shift(); r.push(0); for (let i = 0; i < n; i++) r[i] ^= mul(g[i + 1], f); }
    return r;
  }
  const ALNUM = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ $%*+-./:";
  const need = (bytes, v, packed) => 4 + (packed ? (v < 9 ? 9 : 11) + (bytes.length >> 1) * 11 + bytes.length % 2 * 6 : (v < 9 ? 8 : 16) + bytes.length * 8);
  function codewords(bytes, v, packed, strong) {
    const e = strong ? 13 : ECC[v], k = BLOCKS[v], room = TOTAL[v] - e * k, bits = [], put = (x, n) => { for (let i = n - 1; i >= 0; i--) bits.push(x >> i & 1); };
    if (packed) { const x = bytes.map(b => ALNUM.indexOf(String.fromCharCode(b))); put(2, 4); put(x.length, v < 9 ? 9 : 11); for (let i = 0; i < x.length; i += 2) i + 1 < x.length ? put(x[i] * 45 + x[i + 1], 11) : put(x[i], 6); }
    else { put(4, 4); put(bytes.length, v < 9 ? 8 : 16); bytes.forEach(b => put(b, 8)); }
    put(0, Math.min(4, room * 8 - bits.length)); while (bits.length % 8) bits.push(0);
    const all = []; for (let i = 0; i < bits.length; i += 8) all.push(parseInt(bits.slice(i, i + 8).join(""), 2)); for (let p = 0xEC; all.length < room; p ^= 0xEC ^ 0x11) all.push(p);
    const short = Math.floor(room / k), longer = room % k, data = [], ecc = [];           // the longer blocks come last
    for (let i = 0, at = 0; i < k; i++) { const n = short + (i >= k - longer ? 1 : 0); data.push(all.slice(at, at + n)); ecc.push(correction(data[i], e)); at += n; }
    const out = []; for (let i = 0; i <= short; i++) data.forEach(d => { if (i < d.length) out.push(d[i]); }); for (let i = 0; i < e; i++) ecc.forEach(d => out.push(d[i]));
    return out;
  }
  const MASKS = [(x, y) => (x + y) % 2, (x, y) => y % 2, x => x % 3, (x, y) => (x + y) % 3, (x, y) => (Math.floor(x / 3) + Math.floor(y / 2)) % 2, (x, y) => x * y % 2 + x * y % 3, (x, y) => (x * y % 2 + x * y % 3) % 2, (x, y) => ((x + y) % 2 + x * y % 3) % 2];

  function penalty(m) {
    const n = m.length; let p = 0, dark = 0;
    for (let a = 0; a < n; a++) for (const at of [i => m[a][i], i => m[i][a]]) {
      let run = 1, line = at(0); for (let i = 1; i <= n; i++) { if (i < n && at(i) === at(i - 1)) run++; else { if (run >= 5) p += run - 2; run = 1; } if (i < n) line += "" + at(i); }
      for (let i = 0; i + 11 <= n; i++) { const s = String(line).slice(i, i + 11); if (s === "10111010000" || s === "00001011101") p += 40; }
    }
    for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) { dark += m[y][x]; if (x && y && m[y][x] === m[y - 1][x] && m[y][x] === m[y][x - 1] && m[y][x] === m[y - 1][x - 1]) p += 3; }
    return p + Math.floor(Math.abs(dark * 20 / (n * n) - 10)) * 10;
  }

  function matrix(text) {
    const bytes = [...new TextEncoder().encode(text)], packed = [...text].every(c => ALNUM.includes(c)), v = TOTAL.findIndex((t, i) => (t - ECC[i] * BLOCKS[i]) * 8 >= need(bytes, i, packed)), strong = v === 0 && need(bytes, 0, packed) <= 104; if (v < 0) throw new Error("QR: too long");
    const n = 21 + 4 * v, m = Array.from({ length:n }, () => new Array(n).fill(0)), fixed = Array.from({ length:n }, () => new Array(n).fill(false));
    const set = (x, y, d) => { if (x >= 0 && y >= 0 && x < n && y < n) { m[y][x] = d ? 1 : 0; fixed[y][x] = true; } };
    for (let i = 0; i < n; i++) { set(6, i, i % 2 === 0); set(i, 6, i % 2 === 0); }
    for (const [cx, cy] of [[3, 3], [n - 4, 3], [3, n - 4]]) for (let y = -4; y <= 4; y++) for (let x = -4; x <= 4; x++) { const d = Math.max(Math.abs(x), Math.abs(y)); set(cx + x, cy + y, d !== 2 && d !== 4); }
    const al = ALIGN[v], z = al.length - 1;
    al.forEach((cx, i) => al.forEach((cy, j) => { if (i === 0 && j === 0 || i === 0 && j === z || i === z && j === 0) return; for (let y = -2; y <= 2; y++) for (let x = -2; x <= 2; x++) set(cx + x, cy + y, Math.max(Math.abs(x), Math.abs(y)) !== 1); }));
    const format = mask => {                          // error correction M = 00, Q = 11
      const kind = strong ? 24 | mask : mask; let r = kind; for (let i = 0; i < 10; i++) r = r << 1 ^ (r >> 9) * 0x537; const b = (kind << 10 | r) ^ 0x5412, bit = i => b >> i & 1;
      for (let i = 0; i <= 5; i++) set(8, i, bit(i)); set(8, 7, bit(6)); set(8, 8, bit(7)); set(7, 8, bit(8)); for (let i = 9; i < 15; i++) set(14 - i, 8, bit(i));
      for (let i = 0; i < 8; i++) set(n - 1 - i, 8, bit(i)); for (let i = 8; i < 15; i++) set(8, n - 15 + i, bit(i)); set(8, n - 8, 1);
    };
    format(0);
    if (v >= 6) { const ver = v + 1; let r = ver; for (let i = 0; i < 12; i++) r = r << 1 ^ (r >> 11) * 0x1F25; const b = ver << 12 | r; for (let i = 0; i < 18; i++) { const a = n - 11 + i % 3, c = Math.floor(i / 3); set(a, c, b >> i & 1); set(c, a, b >> i & 1); } }
    const words = codewords(bytes, v, packed, strong); let at = 0;
    for (let right = n - 1; right >= 1; right -= 2) { if (right === 6) right = 5; for (let k = 0; k < n; k++) for (let j = 0; j < 2; j++) { const x = right - j, y = (right + 1 & 2) === 0 ? n - 1 - k : k; if (!fixed[y][x] && at < words.length * 8) { m[y][x] = words[at >> 3] >> 7 - (at & 7) & 1; at++; } } }
    let best = null, least = Infinity;
    MASKS.forEach((f, i) => { format(i); const t = m.map((row, y) => row.map((d, x) => fixed[y][x] ? d : d ^ (f(x, y) === 0 ? 1 : 0))), p = penalty(t); if (p < least) { least = p; best = t; } });
    return best;
  }

  /** always dark on white with a quiet edge, whatever the look of the page */
  const svg = (text, label) => { const m = matrix(text), n = m.length + 8; return `<svg class="qr" role="img" aria-label="${label.replace(/[&<>"]/g, "")}" viewBox="0 0 ${n} ${n}" shape-rendering="crispEdges"><rect width="${n}" height="${n}" fill="#fff"/><path fill="#000" d="${m.map((r, y) => r.map((d, x) => d ? `M${x + 4} ${y + 4}h1v1h-1z` : "").join("")).join("")}"/></svg>`; };

  /** The code as the edge of its black areas, with the quiet edge: {size, path} in modules. Neighbours are one area, so a laser
      runs no line twice. other: black is what a laser makes bright on a dark plate. */
  function outline(text, other) {
    const m = matrix(text), n = m.length, next = new Map(), dark = (x, y) => y >= 0 && y < n && x >= 0 && x < n && !!m[y][x], edge = (a, b, c, d) => { const k = a + " " + b; next.has(k) ? next.get(k).push([c, d]) : next.set(k, [[c, d]]); };
    for (let y = 0; y < n; y++) for (let x = 0; x < n; x++) if (m[y][x]) { if (!dark(x, y - 1)) edge(x, y, x + 1, y); if (!dark(x + 1, y)) edge(x + 1, y, x + 1, y + 1); if (!dark(x, y + 1)) edge(x + 1, y + 1, x, y + 1); if (!dark(x - 1, y)) edge(x, y + 1, x, y); }
    let path = other ? `M0 0H${n + 8}V${n + 8}H0Z` : "";
    for (const [k, ways] of next) while (ways.length) {
      const start = k.split(" ").map(Number); let at = ways.pop(), from = start; const points = [start];
      while (at[0] !== start[0] || at[1] !== start[1]) {
        const out = next.get(at[0] + " " + at[1]), dx = at[0] - from[0], dy = at[1] - from[1];
        // where two black squares touch at a corner only, turn right: they stay two areas
        const j = out.length > 1 ? Math.max(0, out.findIndex(([x, y]) => x - at[0] === -dy && y - at[1] === dx)) : 0, to = out.splice(j, 1)[0];
        if (to[0] - at[0] !== dx || to[1] - at[1] !== dy) points.push(at);
        from = at; at = to;
      }
      path += points.map(([x, y], i) => (i ? "L" : "M") + (x + 4) + " " + (y + 4)).join("") + "Z";
    }
    return { size: n + 8, path };
  }
  return { svg, outline, matrix };
})();
if (typeof module !== "undefined") module.exports = Qr;
