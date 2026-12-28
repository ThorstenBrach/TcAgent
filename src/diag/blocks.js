/* The building blocks of the web Advisor's pages (#651). A page is data (src/DiagPages.cs checks it); this file turns it into
   HTML. Every text of a page or of the PLC goes through esc() or textContent, nothing of it runs. Nothing here writes: the
   only requests are live values, members of a structure, a condition, a step chain, a trace and the look of the Advisor.
   SPDX-License-Identifier: MIT */
"use strict";
const Blocks = (() => {
  const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const el = (html, cls) => { const d = document.createElement("div"); if (cls) d.className = cls; d.innerHTML = html ?? ""; return d; };
  const color = i => `var(--s${i % 8 + 1})`;
  const clock = t => new Date(t).toLocaleTimeString(document.documentElement.lang);
  const span = s => s < 60 ? Math.floor(s) + " s" : s < 3600 ? Math.floor(s / 60) + " min" + (s % 60 >= 1 ? " " + Math.floor(s % 60) + " s" : "") : Math.floor(s / 3600) + " h " + Math.floor(s % 3600 / 60) + " min";

  /** Draws html in box by changing what is there. New elements at each reading would let the page jump under a finger and lose a scrolled table. */
  function put(box, html) { const t = document.createElement("template"); t.innerHTML = html; same(box, t.content); }
  function same(old, next) {
    const a = [...old.childNodes], b = [...next.childNodes];
    b.forEach((n, i) => {
      const o = a[i];
      if (!o) old.append(n);
      else if (o.nodeType !== n.nodeType || o.nodeName !== n.nodeName) o.replaceWith(n);
      else if (n.nodeType !== 1) { if (o.data !== n.data) o.data = n.data; }
      else {
        for (const x of [...o.attributes]) if (!n.hasAttribute(x.name) && !(x.name === "open" && o.nodeName === "DETAILS")) o.removeAttribute(x.name);
        for (const x of n.attributes) if (o.getAttribute(x.name) !== x.value) o.setAttribute(x.name, x.value);
        same(o, n);
      }
    });
    a.slice(b.length).forEach(n => n.remove());
  }

  /** a small, safe markdown: paragraphs, headings, bullet lists, **bold**, `code`, a page of a reference document */
  const docLink = (id, page, name) => `<a class="doclink" href="/doc/${id}${+page ? "#page=" + +page : ""}" target="_blank" rel="noopener">${name}${+page ? ", " + ((document.documentElement.lang === "de" ? "Seite " : "p. ")) + +page : ""}</a>`;
  function md(text) {
    const out = [], rows = String(text ?? "").replace(/\r/g, "").split("\n"); let list = null, kind = "";
    const inline = raw => esc(raw).replace(/\*\*(.+?)\*\*/g, "<b>$1</b>").replace(/`([^`]+)`/g, '<span class="mono">$1</span>')
      .replace(/\[\[doc:([0-9a-f]{16}):(\d{1,5}):([^\]]*)\]\]/g, (m, id, page, name) => docLink(id, page, name));
    const close = () => { if (list) { out.push(`<${kind}>${list.join("")}</${kind}>`); list = null; } };
    const cells = r => r.trim().replace(/^\||\|$/g, "").split("|").map(c => inline(c.trim()));
    for (let i = 0; i < rows.length; i++) {
      const fence = /^\s*```\s*([\w-]*)/.exec(rows[i]);
      if (fence) {
        const body = []; while (++i < rows.length && !/^\s*```\s*$/.test(rows[i])) body.push(rows[i]);
        close(); out.push(fence[1] === "tcagent-diagram" ? diagram(body.join("\n")) : `<pre class="code">${esc(body.join("\n"))}</pre>`); continue;
      }
      if (/^\s*\|.*\|\s*$/.test(rows[i]) && /^\s*\|[\s:|-]+\|\s*$/.test(rows[i + 1] || "")) {
        const head = cells(rows[i]), body = []; i += 2;
        while (i < rows.length && /^\s*\|.*\|\s*$/.test(rows[i])) body.push(cells(rows[i++]));
        i--; close(); out.push(`<div class="mdtable"><table><thead><tr>${head.map(c => `<th>${c}</th>`).join("")}</tr></thead><tbody>${body.map(r => `<tr>${r.map(c => `<td>${c}</td>`).join("")}</tr>`).join("")}</tbody></table></div>`); continue;
      }
      const li = /^\s*(?:[-*]|(\d{1,3})[.)])\s+(.*)/.exec(rows[i]), h = /^(#{1,4})\s+(.*)/.exec(rows[i]);
      if (li) { const k = li[1] ? "ol" : "ul"; if (list && kind !== k) close(); kind = k; (list ??= []).push(`<li${li[1] ? ` value="${+li[1]}"` : ""}>${inline(li[2])}</li>`); continue; }
      if (!rows[i].trim() && list) continue;          // an empty line inside a list
      close();
      if (h) out.push(`<h${h[1].length > 2 ? 4 : 3}>${inline(h[2])}</h${h[1].length > 2 ? 4 : 3}>`); else if (rows[i].trim() && !/^\s*-{3,}\s*$/.test(rows[i])) out.push(`<p>${inline(rows[i])}</p>`);
    }
    close();
    return out.join("");
  }

  // ---------------------------------------------------------------- a drawn diagram (fence tcagent-diagram): boxes and links as data
  const NODES = 40, LINKS = 80, SHAPES = ["box", "round", "diamond", "store"], STATES = ["ok", "warn", "alarm", "off"];
  /** checked: {title, right, nodes, links}, or an Error that says what is wrong */
  function diagramOf(json) {
    const d = JSON.parse(json), text = (v, n) => String(v ?? "").replace(/\s+/g, " ").trim().slice(0, n);
    if (!Array.isArray(d.nodes) || !d.nodes.length || d.nodes.length > NODES) throw new Error(`nodes 1-${NODES}`);
    const ids = new Map();
    d.nodes.forEach(n => { const id = text(n && n.id, 60); if (!id || ids.has(id)) throw new Error("node id: " + (id || "?")); ids.set(id, { id, text:text(n.text, 90) || id, shape:SHAPES.includes(n.shape) ? n.shape : "box", state:STATES.includes(n.state) ? n.state : "" }); });
    const links = Array.isArray(d.links) ? d.links : []; if (links.length > LINKS) throw new Error(`links 0-${LINKS}`);
    return { title:text(d.title, 120), right:d.direction === "right", nodes:[...ids.values()], links:links.map(l => {
      const from = ids.get(text(l && l.from, 60)), to = ids.get(text(l && l.to, 60)); if (!from || !to) throw new Error("link: " + text(l && l.from, 60) + " - " + text(l && l.to, 60));
      return { from, to, label:text(l.label, 40) }; }) };
  }
  const wrapped = (t, n) => { const o = [""]; for (const w of t.split(" ")) { const x = o[o.length - 1]; if (x && (x + " " + w).length > n) o.push(w); else o[o.length - 1] = x ? x + " " + w : w; } return o; };

  function diagram(json) {
    let d; try { d = diagramOf(json); } catch (e) { return `<div class="note warn">${esc((typeof L === "object" && L.dgBroken || "") + e.message)}</div><pre class="code">${esc(json)}</pre>`; }
    try { return drawn(d); } catch (e) { return `<div class="note warn">${esc(e.message)}</div>`; }
  }

  /** Layers along the main direction (m), order across it (c); a link over several layers gets a place in each of them, a link
      back runs around the outside: to the right, or below when the diagram goes to the right. */
  let drawings = 0;
  function drawn(d) {
    const tip = "dgarrow" + ++drawings;            // of its own: one in a hidden drawing is not drawn
    const R = d.right, out = new Map(d.nodes.map(n => [n, []])), seen = new Map(), back = new Set();
    d.links.forEach(l => out.get(l.from).push(l));
    for (const n of d.nodes) {
      n.lines = wrapped(n.text, n.shape === "diamond" ? 16 : 24);
      n.w = Math.max(64, Math.max(...n.lines.map(x => x.length)) * 7.4 + 26); n.h = n.lines.length * 18 + 18;
      if (n.shape === "diamond") { n.w = n.w * 1.35 + 10; n.h = n.h * 1.5 + 12; } if (n.shape === "store") n.h += 12;
      n.cs = R ? n.h : n.w; n.ms = R ? n.w : n.h; n.layer = 0;
    }
    const visit = n => { seen.set(n, 1); for (const l of out.get(n)) { if (l.from === l.to || seen.get(l.to) === 1) back.add(l); else if (!seen.has(l.to)) visit(l.to); } seen.set(n, 2); };
    d.nodes.forEach(n => seen.has(n) || visit(n));
    const ahead = d.links.filter(l => !back.has(l));
    for (let i = 0, on = true; on && i <= d.nodes.length; i++) { on = false; for (const l of ahead) if (l.to.layer <= l.from.layer) { l.to.layer = l.from.layer + 1; on = true; } }
    const layers = Array.from({ length:Math.max(...d.nodes.map(n => n.layer)) + 1 }, () => []);
    d.nodes.forEach(n => { n.up = []; n.down = []; layers[n.layer].push(n); });
    for (const l of ahead) {
      l.path = [l.from];
      for (let y = l.from.layer + 1; y < l.to.layer; y++) { const p = { cs:10, ms:0, layer:y, up:[], down:[] }; layers[y].push(p); l.path.push(p); }
      l.path.push(l.to); for (let i = 1; i < l.path.length; i++) { l.path[i - 1].down.push(l.path[i]); l.path[i].up.push(l.path[i - 1]); }
    }
    const mean = (a, f) => a.length ? a.reduce((s, x) => s + f(x), 0) / a.length : null;
    const number = () => layers.forEach(y => y.forEach((n, i) => { n.i = i; })); number();
    for (let k = 0; k < 8; k++) {                    // fewer crossings: each one goes where its neighbours are
      const side = k % 2 ? "down" : "up", ys = k % 2 ? [...layers].reverse() : layers;
      ys.forEach(y => { y.forEach(n => { n.want = mean(n[side], x => x.i) ?? n.i; }); y.sort((a, b) => a.want - b.want || a.i - b.i); y.forEach((n, i) => { n.i = i; }); });
    }
    const GAP = 28; layers.forEach(y => { let c = 0; y.forEach(n => { n.c = c + n.cs / 2; c += n.cs + GAP; }); });
    const settle = (y, want) => {                    // as near as possible to the wanted place, in order and without overlap
      const a = [], b = [], sep = i => (y[i - 1].cs + y[i].cs) / 2 + GAP;
      y.forEach((n, i) => { a[i] = i ? Math.max(want[i], a[i - 1] + sep(i)) : want[i]; });
      for (let i = y.length - 1; i >= 0; i--) b[i] = i < y.length - 1 ? Math.min(want[i], b[i + 1] - sep(i + 1)) : want[i];
      y.forEach((n, i) => { n.c = (a[i] + b[i]) / 2; });
    };
    for (let k = 0; k < 12; k++) (k % 2 ? [...layers].reverse() : layers).forEach(y => settle(y, y.map(n => mean(k > 9 ? [...n.up, ...n.down] : k % 2 ? n.down : n.up, x => x.c) ?? n.c)));
    const least = Math.min(...layers.flat().map(n => n.c - n.cs / 2)); layers.flat().forEach(n => { n.c += 8 - least; });
    const far = Math.max(...layers.flat().map(n => n.c + n.cs / 2));
    const room = Math.max(44, ...d.links.map(l => l.label ? R ? l.label.length * 7 + 30 : 54 : 0)); let m = 8;
    layers.forEach((y, i) => { const h = Math.max(...y.map(n => n.ms)); y.from = m; y.to = m + h; y.forEach(n => { n.m = m + h / 2; }); m += h + (i < layers.length - 1 ? room : 0); });
    const XY = (c, q) => (R ? [q, c] : [c, q]).map(v => v.toFixed(1)).join(" "), lines = [], labels = [];
    const label = (l, c, q, start) => { if (l.label) { const [x, y] = XY(c, q).split(" "); labels.push(`<text x="${x}" y="${+y + 4}" class="dglabel" text-anchor="${start ? "start" : "middle"}">${esc(l.label)}</text>`); } };
    const arrow = p => `<path d="${p}" class="dgline" marker-end="url(#${tip})"/>`;
    for (const l of ahead) {
      let p = ""; l.path.forEach((n, i) => {
        if (!i) { p = "M" + XY(n.c, n.m + n.ms / 2); return; }
        const a = l.path[i - 1], q0 = i > 1 ? layers[a.layer].to : a.m + a.ms / 2, q1 = i < l.path.length - 1 ? layers[n.layer].from : n.m - n.ms / 2, h = (q1 - q0) / 2;
        p += `C${XY(a.c, q0 + h)} ${XY(n.c, q1 - h)} ${XY(n.c, q1)}`; if (i < l.path.length - 1) p += "L" + XY(n.c, layers[n.layer].to);
        if (i === 1) label(l, (a.c + n.c) / 2, (q0 + q1) / 2);
      });
      lines.push(arrow(p));
    }
    let k = 0, wide = far, low = m; const last = n => layers[n.layer][layers[n.layer].length - 1] === n;
    let next = far + 18;                             // the short way back inside, the long one around it
    for (const l of [...back].sort((x, y) => (x.from.layer - x.to.layer) - (y.from.layer - y.to.layer))) {
      const x = next, a = l.from, b = l.to; let p; k++;
      if (last(a)) p = "M" + XY(a.c + a.cs / 2, a.m + (a === b ? a.ms / 4 : 0)); else { const q = layers[a.layer].to + 8 + 4 * k; p = `M${XY(a.c + a.cs / 4, a.m + a.ms / (a.shape === "diamond" ? 4 : 2))}L${XY(a.c + a.cs / 4, q)}`; a.leave = q; low = Math.max(low, q); }
      const q0 = last(a) ? a.m + (a === b ? a.ms / 4 : 0) : a.leave, q1 = last(b) ? b.m - (a === b ? b.ms / 4 : 0) : layers[b.layer].from - 8 - 4 * k;
      p += `L${XY(x, q0)}L${XY(x, q1)}` + (last(b) ? "L" + XY(b.c + b.cs / 2, q1) : `L${XY(b.c + b.cs / 4, q1)}L${XY(b.c + b.cs / 4, b.m - b.ms / (b.shape === "diamond" ? 4 : 2))}`);
      lines.push(arrow(p)); next = x + 18 + (l.label ? R ? 14 : l.label.length * 7 + 4 : 0); wide = Math.max(wide, x + (l.label && !R ? l.label.length * 7 + 8 : 0)); label(l, x + (R ? 12 : 6), (q0 + q1) / 2, !R); if (R && l.label) wide = Math.max(wide, x + 20);
    }
    const top = Math.min(0, ...[...back].filter(l => !last(l.to)).map(l => layers[l.to.layer].from - 14 - 4 * k));
    const shape = n => {
      const [x, y] = XY(n.c, n.m).split(" ").map(Number), w = n.w, h = n.h, x0 = x - w / 2, y0 = y - h / 2, c = `class="dgnode ${n.state}"`;
      const s = n.shape === "diamond" ? `<path ${c} d="M${x} ${y0}L${x + w / 2} ${y}L${x} ${y + h / 2}L${x0} ${y}Z"/>`
        : n.shape === "store" ? `<path ${c} d="M${x0} ${y0 + 7}a${w / 2} 7 0 0 1 ${w} 0v${h - 14}a${w / 2} 7 0 0 1 ${-w} 0Z"/><path ${c} style="fill:none" d="M${x0} ${y0 + 7}a${w / 2} 7 0 0 0 ${w} 0"/>`
        : `<rect ${c} x="${x0}" y="${y0}" width="${w}" height="${h}" rx="${n.shape === "round" ? h / 2 : 6}"/>`;
      const ty = y + 5 - (n.lines.length - 1) * 9 + (n.shape === "store" ? 5 : 0);
      return s + n.lines.map((t, i) => `<text x="${x}" y="${ty + i * 18}" text-anchor="middle" class="dgtext">${esc(t)}</text>`).join("");
    };
    const [W, H] = R ? [low + 10, wide + 10 - top] : [wide + 10, low + 10 - top];
    return `<figure class="diagram">${d.title ? `<figcaption>${esc(d.title)}</figcaption>` : ""}<div><svg role="img" aria-label="${esc((d.title ? d.title + ". " : "") + d.links.map(l => l.from.text + " → " + l.to.text + (l.label ? " (" + l.label + ")" : "")).join("; "))}" width="${Math.ceil(W)}" height="${Math.ceil(H)}" viewBox="${R ? `${top} 0 ${W - top} ${H + top}` : `0 ${top} ${W} ${H}`}" style="min-width:${Math.ceil(Math.min(W, W * .62))}px"><defs><marker id="${tip}" viewBox="0 0 8 8" refX="7.5" refY="4" markerWidth="8" markerHeight="8" orient="auto-start-reverse"><path d="M0 0L8 4L0 8Z" class="dghead"/></marker></defs>${lines.join("")}${labels.join("")}${d.nodes.map(shape).join("")}</svg></div></figure>`;
  }

  // ---------------------------------------------------------------- numbers, limits, states
  const num = v => typeof v === "number" ? v : v === true ? 1 : v === false ? 0 : null;
  const scaled = (v, d) => typeof v === "number" ? v * (d.factor ?? 1) : num(v);
  function show(v, d) {
    if (v === null || v === undefined) return "–";
    if (v === true) return "TRUE";
    if (v === false) return "FALSE";
    if (typeof v !== "number") return String(v);
    const x = v * (d?.factor ?? 1), dec = d?.decimals;
    return x.toLocaleString(document.documentElement.lang, dec !== undefined ? { minimumFractionDigits: dec, maximumFractionDigits: dec, useGrouping: Math.abs(x) >= 10000 } : { maximumSignificantDigits: 8, useGrouping: false });
  }
  /** alarm outside lolo/hihi, warn outside lo/hi, else ok; null without limits */
  function level(x, l) {
    if (!l || x === null || !Object.keys(l).length) return null;
    if (l.hihi !== undefined && x > l.hihi || l.lolo !== undefined && x < l.lolo) return "alarm";
    if (l.hi !== undefined && x > l.hi || l.lo !== undefined && x < l.lo) return "warn";
    return "ok";
  }
  function stateOf(v, states) {
    const hit = (states || []).find(s => s.value === v || typeof v !== "boolean" && String(s.value).toLowerCase() === String(v).toLowerCase()
      || typeof v === "string" && v.toLowerCase().endsWith("." + String(s.value).toLowerCase()));
    if (hit) return { text: hit.text, state: hit.state || "info" };
    if (v === null || v === undefined) return { text: "–", state: "off" };
    return typeof v === "boolean" ? { text: v ? "TRUE" : "FALSE", state: v ? "info" : "off" } : { text: show(v), state: "off" };
  }

  /** {station} -> the chosen value, in every text of the page */
  function fill(node, params) {
    if (typeof node === "string") return node.replace(/\{([a-z][a-z0-9]{0,19})\}/g, (m, k) => Object.hasOwn(params, k) ? params[k] : m);
    if (Array.isArray(node)) return node.map(n => fill(n, params));
    if (node && typeof node === "object") return Object.fromEntries(Object.entries(node).map(([k, v]) => [k, fill(v, params)]));
    return node;
  }

  // ---------------------------------------------------------------- the blocks
  // each: (block, box, page) -> function(now) that draws the values, or nothing. page.v(symbol) = {value, error, comment}
  // or {} before the first reading; page.hist(symbol, seconds) = [[time, value], ...] since the page is open
  const problem = r => r.error ? `<div class="hint x">${esc(r.error)}</div>` : "";
  const unit = d => d.unit ? ` <small>${esc(d.unit)}</small>` : "";

  function poly(pts, t0, t1, lo, hi, w, h, c) {
    const seg = []; let cur = [];
    for (const [t, v] of pts) { if (v === null) { if (cur.length) seg.push(cur); cur = []; continue; }
      cur.push(((t - t0) / (t1 - t0) * w).toFixed(1) + "," + (h - 4 - (v - lo) / (hi - lo) * (h - 8)).toFixed(1)); }
    if (cur.length) seg.push(cur);
    return seg.map(s => `<polyline points="${s.join(" ")}" fill="none" stroke="${c}" stroke-width="2" vector-effect="non-scaling-stroke"/>`).join("");
  }
  const range = vals => { let lo = Math.min(...vals), hi = Math.max(...vals); if (!isFinite(lo)) return [0, 1]; if (hi === lo) { const p = Math.abs(hi) * .1 || 1; lo -= p; hi += p; } return [lo, hi]; };

  const kinds = {
    value(b, box, pg) {
      const hist = b.spark && pg.hist(b.symbol, 60);
      return now => {
        const r = pg.v(b.symbol), x = scaled(r.value, b), lv = level(x, b.limits);
        let h = `<div class="big ${lv === "alarm" ? "s-alarm" : ""}">${esc(show(r.value, b))}${unit(b)}</div>` + problem(r);
        if (lv && !r.error) h += `<div class="pill s-${lv}">${esc(pg.t["lv_" + lv])}</div>`;
        if (hist) { const p = hist().map(([t, v]) => [t, scaled(v, b)]), [lo, hi] = range(p.map(q => q[1]).filter(v => v !== null));
          h += `<svg viewBox="0 0 200 34" preserveAspectRatio="none" style="width:100%;height:34px;display:block" aria-hidden="true">${poly(p, now - 60000, now, lo, hi, 200, 34, "var(--s1)")}</svg>`; }
        const lim = b.limits ? Object.entries(b.limits).map(([k, v]) => `${pg.t["lim_" + k]} ${show(v)}`).join(" · ") : "";
        if (b.note || lim) h += `<div class="hint">${esc([b.note, lim].filter(Boolean).join(" · "))}</div>`;
        put(box, h);
      };
    },
    kpi(b, box, pg) {
      return () => { put(box, `<div class="kpis">` + b.items.map(d => { const r = pg.v(d.symbol), lv = level(scaled(r.value, d), d.limits);
        return `<div><div class="hint">${esc(d.label)}</div><div class="mid ${lv && lv !== "ok" ? "s-" + lv : ""}">${esc(show(r.value, d))}${unit(d)}</div>${problem(r)}${d.note ? `<div class="hint">${esc(d.note)}</div>` : ""}</div>`; }).join("") + "</div>"); };
    },
    lamp(b, box, pg) {
      return () => { put(box, `<div class="lamps">` + b.items.map(d => { const r = pg.v(d.symbol), s = stateOf(r.value, d.states), none = r.error || r.value === undefined;
        return `<div title="${esc(r.error || d.symbol)}"><span class="led ${none ? "l-none" : "l-" + s.state}" aria-hidden="true"></span><span style="flex:1">${esc(d.label)}</span><b class="says s-${none ? "off" : s.state}">${esc(r.error ? pg.t.unreadable : s.text)}</b></div>`; }).join("") + "</div>"); };
    },
    bits(b, box, pg) {
      const n = b.count ?? 16, names = new Map((b.bits || []).map(x => [x.bit, x]));
      return () => { const r = pg.v(b.symbol), v = num(r.value), on = [];
        let h = "";
        for (let i = n - 1; i >= 0; i--) { const set = v !== null && Math.floor((v < 0 ? v + 4294967296 : v) / 2 ** i) % 2 === 1, d = names.get(i); if (set) on.push([i, d]);
          h += `<div class="${set ? "on l-" + (d?.state || "info") : ""}" title="${esc(i + (d ? ": " + d.text : ""))}">${i}</div>`; }
        put(box, `<div class="bits">${h}</div>${problem(r)}<div class="hint" style="margin-top:8px">` + (v === null ? "–" : on.length ? on.reverse().map(([i, d]) => `<b class="s-${d?.state || "info"}">${esc(d?.text || "Bit " + i)}</b>`).join(" · ") : esc(pg.t.noBit)) + "</div>"); };
    },
    gauge(b, box, pg) {
      return () => { const r = pg.v(b.symbol), x = scaled(r.value, b), lv = level(x, b.limits), c = lv === "alarm" ? "var(--bad)" : lv === "warn" ? "var(--warn)" : "var(--s1)";
        const f = q => Math.min(1, Math.max(0, (q - b.min) / (b.max - b.min))), limits = Object.entries(b.limits || {});
        if (b.style === "linear") { put(box, `<div class="mid">${esc(show(r.value, b))}${unit(b)}</div><div class="meter">${x === null ? "" : `<i style="width:${f(x) * 100}%;background:${c}"></i>`}${limits.map(([k, v]) => `<b class="${k.length === 4 ? "crit" : ""}" style="left:${f(v) * 100}%" title="${esc(pg.t["lim_" + k])} ${show(v)}"></b>`).join("")}</div><div class="ends"><span>${show(b.min)}</span><span>${show(b.max)}</span></div>` + problem(r)); return; }
        const at = (q, rad) => { const a = Math.PI * (1 - f(q)); return (90 + rad * Math.cos(a)).toFixed(1) + " " + (88 - rad * Math.sin(a)).toFixed(1); };
        put(box, `<svg viewBox="0 0 180 108" style="width:100%;max-width:240px;display:block;margin:0 auto" role="img" aria-label="${esc(show(r.value, b) + " " + (b.unit || ""))}"><path d="M 20 88 A 70 70 0 0 1 160 88" fill="none" stroke="var(--soft)" stroke-width="14"/>` +
          (x === null || f(x) === 0 ? "" : `<path d="M 20 88 A 70 70 0 0 1 ${at(x, 70)}" fill="none" stroke="${c}" stroke-width="14"/>`) +
          limits.map(([k, v]) => `<path d="M ${at(v, 61)} L ${at(v, 79)}" stroke="${k.length === 4 ? "var(--bad)" : "var(--mut)"}" stroke-width="2"/>`).join("") +
          `<text x="90" y="80" text-anchor="middle" font-size="22" font-weight="600" fill="var(--ink)">${esc(show(r.value, b))}</text><text x="90" y="97" text-anchor="middle" font-size="11" fill="var(--mut)">${esc(b.unit || "")}</text><text x="20" y="106" text-anchor="middle" font-size="10" fill="var(--mut)">${show(b.min)}</text><text x="160" y="106" text-anchor="middle" font-size="10" fill="var(--mut)">${show(b.max)}</text></svg>` + problem(r)); };
    },
    progress(b, box, pg) {
      const lo = b.min ?? 0, hi = b.max ?? 100;
      return () => { const r = pg.v(b.symbol), x = scaled(r.value, b), p = x === null ? 0 : Math.min(100, Math.max(0, (x - lo) / (hi - lo) * 100));
        put(box, `<div class="mid">${esc(show(r.value, b))}${unit(b)}</div><div class="meter"><i style="width:${p}%"></i></div>${b.note ? `<div class="hint">${esc(b.note)}</div>` : ""}` + problem(r)); };
    },
    trend(b, box, pg) {
      // ranges: only the page of an I/O signal (io.js) has them - buttons for the time shown, a time axis, and since when a signal is on
      let sec = b.ranges ? b.ranges[1] : b.seconds ?? 60; const hist = b.items.map(d => pg.hist(d.symbol, b.seconds ?? 60)), W = 600; let plot = box, draw = null;
      if (b.ranges) {
        const bar = el("", "examples ranges"); plot = el(""); plot.style.display = "contents"; box.append(bar, plot);
        b.ranges.forEach(s => { const x = document.createElement("button"); x.type = "button"; x.className = "chipbtn"; x.textContent = span(s); x.setAttribute("aria-pressed", s === sec); x.onclick = () => { sec = s; bar.querySelectorAll("button").forEach(y => y.setAttribute("aria-pressed", y === x)); draw(Date.now()); }; bar.append(x); });
      }
      return draw = now => {
        const t0 = now - sec * 1000, rows = hist.map(h => h()), cut = r => { let i = r.length; while (i > 0 && r[i - 1][0] > t0) i--; return i ? [[t0, r[i - 1][1]], ...r.slice(i)] : r; };
        // a BOOL has a lane of its own with edges, numbers share the area above
        const bool = b.items.map((d, i) => { const v = pg.v(d.symbol).value; return typeof v === "boolean" || (v === null || v === undefined) && rows[i].some(p => typeof p[1] === "boolean"); }), lanes = bool.filter(Boolean).length, analog = lanes < bool.length;
        const top = !lanes ? 160 : analog ? 120 : 0, lane = Math.max(analog ? 26 : 30, (160 - top) / (lanes || 1)), H = top + lanes * lane, series = rows.map((r, i) => cut(r).map(([t, v]) => [t, scaled(v, b.items[i])]));
        const [a, z] = range(series.filter((r, i) => !bool[i]).flat().map(p => p[1]).filter(v => v !== null)), lo = b.min ?? a, hi = Math.max(b.max ?? z, lo + 1e-9), pct = y => (y / H * 100).toFixed(2) + "%", line = (x1, y1, x2, y2) => `<line x1="${x1}" x2="${x2}" y1="${y1}" y2="${y2}" stroke="var(--soft)" vector-effect="non-scaling-stroke"/>`;
        const step = b.ranges ? [5, 10, 15, 30, 60, 120, 300].find(s => s >= sec / 6) || 600 : 0, ticks = []; if (step) for (let t = Math.ceil(t0 / step / 1000) * step * 1000; t < now; t += step * 1000) ticks.push([t, (t - t0) / (now - t0)]);
        let svg = (analog ? [1, 2, 3].map(q => line(0, top * q / 4, W, top * q / 4)).join("") : "") + ticks.map(([, x]) => line((x * W).toFixed(1), 0, (x * W).toFixed(1), H)).join(""), marks = "", n = 0;
        series.forEach((p, i) => {
          if (!bool[i]) { svg += poly(p, t0, now, lo, hi, W, top, color(i)); return; }
          const y = top + n++ * lane, edge = []; let was = null, on = "", x0 = 0; const X = t => (t - t0) / (now - t0) * W;
          if (p.length && p[p.length - 1][1] !== null) p.push([now, p[p.length - 1][1]]);
          for (const [t, v] of p) { if (was !== null && v !== was) edge.push([t, was]); if (was === 1 && v !== 1) on += `<rect x="${x0.toFixed(1)}" y="4" width="${Math.max(1, X(t) - x0).toFixed(1)}" height="${lane - 8}"/>`; if (v === 1 && was !== 1) x0 = X(t); edge.push([t, v]); was = v; }
          if (was === 1) on += `<rect x="${x0.toFixed(1)}" y="4" width="${(W - x0).toFixed(1)}" height="${lane - 8}"/>`;
          svg += (y ? line(0, y, W, y) : "") + `<g transform="translate(0 ${y})"><g fill="${color(i)}" opacity=".16">${on}</g>${poly(edge, t0, now, 0, 1, W, lane, color(i))}</g>`;
          marks += lanes === 1 && !analog ? `<span style="top:3px">TRUE</span><span style="bottom:3px">FALSE</span>` : `<span class="lane" style="top:calc(${pct(y)} + 3px)">${esc(b.items[i].label)}</span>`;
        });
        const since = i => { const h = rows[i], v = h.length ? h[h.length - 1][1] : null; if (typeof v !== "boolean") return ""; let k = h.length - 1; while (k > 0 && h[k - 1][1] === v) k--; return ` ${pg.t.since} ${span((now - h[k][0]) / 1000)}${k ? "" : " +"}`; };
        put(plot, `<div class="plotbox"><svg class="plot" viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" style="height:${H}px" role="img" aria-label="${esc(b.title || b.items.map(d => d.label).join(", "))}">${svg}</svg>` +
          (analog ? `<span style="top:3px">${esc(show(+hi.toPrecision(4)))}</span><span style="${lanes ? `top:calc(${pct(top)} - 20px)` : "bottom:3px"}">${esc(show(+lo.toPrecision(4)))}</span>` : "") + marks + (step ? "" : `<span class="when">${esc(pg.t.last)} ${span(sec)}</span>`) + "</div>" +
          (step ? `<div class="axis">${ticks.filter(([, x]) => x > .05 && x < .95).map(([t, x]) => `<i style="left:${(x * 100).toFixed(2)}%">${new Date(t).toLocaleTimeString(document.documentElement.lang, { hour: "2-digit", minute: "2-digit", ...(step < 60 ? { second: "2-digit" } : {}) })}</i>`).join("")}</div>` : "") + `<div class="legend now${b.ranges ? " wide" : ""}">` +
          b.items.map((d, i) => { const r = pg.v(d.symbol); return `<span title="${esc(r.error || d.symbol)}"><b style="color:${color(i)}">■</b><span>${esc(d.label)}</span><b>${r.error ? `<span class="x">${esc(pg.t.unreadable)}</span>` : b.ranges && typeof r.value === "boolean" ? esc((r.value ? pg.t.ioOn : pg.t.ioOff) + since(i)) : esc(show(r.value, d)) + " " + esc(d.unit || "")}</b></span>`; }).join("") + "</div>");
      };
    },
    timeline(b, box, pg) {
      const sec = b.seconds ?? 60, hist = pg.hist(b.symbol, sec), palette = new Map(b.states.map((s, i) => [s.text, s.state === "alarm" ? "var(--bad)" : s.state === "warn" ? "var(--warn)" : s.state === "off" ? "var(--mut)" : color(i)]));
      return now => {
        const r = pg.v(b.symbol), runs = [];
        for (const [t, v] of hist()) { const s = v === null ? null : stateOf(v, b.states).text, l = runs[runs.length - 1]; if (l && l.s === s) continue; if (l) l.to = t; runs.push({ s, from: t }); }
        const t0 = now - sec * 1000, last = runs[runs.length - 1]; if (last) last.to = now;
        const pct = (x, y) => Math.max(0, (y - Math.max(x, t0)) / (sec * 10));
        put(box, `<div class="strip">` + (runs.length ? `<div style="width:${pct(t0, runs[0].from)}%"></div>` : "") + runs.map(x => { const w = pct(x.from, x.to); return `<div style="width:${w}%;background:${x.s === null ? "none" : palette.get(x.s) || "var(--s8)"}" title="${esc(x.s ?? pg.t.unreadable)}">${w > 12 ? esc(x.s) : ""}</div>`; }).join("") + "</div>" + problem(r) +
          `<div class="legend">` + b.states.map(s => `<span><b style="color:${palette.get(s.text)}">■</b> ${esc(s.text)}</span>`).join("") + "</div>" +
          (last && last.s !== null ? `<div style="font-size:13px;margin-top:6px"><b>${esc(last.s)}</b> ${esc(pg.t.since)} ${span((now - last.from) / 1000)}${runs.length === 1 ? " +" : ""}</div>` : ""));
      };
    },
    chart(b, box, pg) {
      return () => {
        const rows = b.items.map((d, i) => ({ d, r: pg.v(d.symbol), x: scaled(pg.v(d.symbol).value, b), c: color(i) })), max = Math.max(0, ...rows.map(q => q.x ?? 0)), sum = rows.reduce((a, q) => a + Math.max(0, q.x ?? 0), 0);
        const text = q => q.r.error ? `<span class="x">${esc(pg.t.unreadable)}</span>` : `${esc(show(q.r.value, b))} ${esc(b.unit || "")}`;
        if (b.style !== "pie") { put(box, `<div class="bars">` + rows.map(q => `<div>${esc(q.d.label)} <span class="hint">${text(q)}</span><div class="meter" style="height:10px"><i style="width:${max > 0 ? Math.max(0, q.x ?? 0) / max * 100 : 0}%;background:${q.c}"></i></div></div>`).join("") + "</div>"); return; }
        let off = 25;
        put(box, `<div class="dev"><svg viewBox="0 0 42 42" style="width:120px;height:120px" aria-hidden="true"><circle cx="21" cy="21" r="15.915" fill="none" stroke="var(--soft)" stroke-width="6"/>` + rows.map(q => { const p = sum > 0 ? Math.max(0, q.x ?? 0) / sum * 100 : 0, s = `<circle cx="21" cy="21" r="15.915" fill="none" stroke="${q.c}" stroke-width="6" stroke-dasharray="${p} ${100 - p}" stroke-dashoffset="${off}"/>`; off = (off - p + 100) % 100; return p ? s : ""; }).join("") + `</svg><div style="font-size:13px">` +
          rows.map(q => `<div><b style="color:${q.c}">■</b> ${esc(q.d.label)} <span class="hint">${text(q)}</span></div>`).join("") + "</div></div>");
      };
    },
    table(b, box, pg) {
      const items = b.items || (pg.members.get(b.symbol) || {}).items || [], info = pg.members.get(b.symbol) || {};
      return () => { put(box, info.error ? `<div class="hint x">${esc(info.error)}</div>` : `<div class="scroll"><table><thead><tr><th scope="col">${esc(pg.t.signal)}</th><th scope="col" style="text-align:right">${esc(pg.t.value)}</th></tr></thead><tbody>` + items.map(d => { const r = pg.v(d.symbol);
        return `<tr><td title="${esc(d.symbol)}">${d.path ? `<span class="mono">${esc(d.label)}</span>` : esc(d.label)}${d.comment ? `<div class="hint">${esc(d.comment)}</div>` : ""}</td><td class="v">${r.error ? `<span class="x" title="${esc(r.error)}">${esc(pg.t.unreadable)}</span>` : esc(show(r.value, d)) + " " + esc(d.unit || "")}</td></tr>`; }).join("") + "</tbody></table></div>" + (info.more ? `<div class="hint">${esc(pg.t.more)}</div>` : "")); };
    },
    events(b, box, pg) {
      const list = []; let filter = "all", drawn = "";
      const before = new Map();
      const bar = el("", "examples"), body = el(""); bar.style.marginBottom = "8px"; box.append(bar, body);
      const draw = () => { const l = list.filter(e => filter === "all" || filter === "active" && !e.to || e.cls === filter), key = filter + JSON.stringify(l) + pg.t.signal; if (key === drawn) return; drawn = key;
        bar.innerHTML = ""; [["all", pg.t.evAll], ["active", pg.t.evActive], ["error", pg.t.evErrors], ["warning", pg.t.evWarnings]].forEach(([k, t]) => { const x = document.createElement("button"); x.type = "button"; x.className = "chipbtn"; x.textContent = t; x.setAttribute("aria-pressed", filter === k); x.onclick = () => { filter = k; draw(); }; bar.append(x); });
        put(body, l.length ? `<div class="scroll"><table><thead><tr><th scope="col">${esc(pg.t.came)}</th><th scope="col">${esc(pg.t.message)}</th><th scope="col">${esc(pg.t.gone)}</th></tr></thead><tbody>` + l.map(e => `<tr><td class="mono">${e.old ? "≤ " : ""}${clock(e.from)}</td><td><span class="pill s-${e.cls === "error" ? "alarm" : e.cls === "warning" ? "warn" : "info"}" style="margin:0 6px 0 0">${esc(pg.t["ev_" + e.cls])}</span>${esc(e.text)}</td><td class="mono">${e.to ? clock(e.to) : `<b>${esc(pg.t.active)}</b>`}</td></tr>`).join("") + "</tbody></table></div>" : `<p class="hint">${esc(pg.t.noEvents)}</p>`); };
      const foot = el(`${esc(pg.t.watching)} ${clock(pg.start)}`, "hint"); foot.style.marginTop = "6px"; box.append(foot);
      const bad = el("", "hint x"); box.append(bad);
      return now => {
        const lost = [];
        for (const d of b.items) { const r = pg.v(d.symbol); if (r.error) { lost.push(d.text); continue; } if (r.value === undefined) continue;
          const on = r.value === true || typeof r.value === "number" && r.value !== 0, was = before.get(d.symbol);
          if (on && !was) list.unshift({ text: d.text, cls: d.class || "error", from: now, to: 0, old: was === undefined, id: d.symbol });
          if (!on && was) { const e = list.find(x => x.id === d.symbol && !x.to); if (e) e.to = now; }
          before.set(d.symbol, on); }
        if (list.length > 200) list.length = 200;
        bad.textContent = lost.length ? pg.t.unreadable + ": " + lost.join(", ") : ""; draw();
      };
    },
    log(b, box, pg) {
      const last = new Map(), body = el("", "logbox"); body.tabIndex = 0; box.append(body);
      return now => { for (const d of b.items) { const r = pg.v(d.symbol); if (r.value === undefined && !r.error) continue;
        const s = d.states && !r.error ? stateOf(r.value, d.states) : { text: r.error ? pg.t.unreadable : show(r.value, d) + (d.unit ? " " + d.unit : ""), state: "" };
        if (last.get(d.symbol) === s.text) continue; last.set(d.symbol, s.text);
        const line = el(`<span class="hint">${clock(now)}</span> ${esc(d.label)}: <b class="s-${s.state}">${esc(s.text)}</b>`); body.prepend(line); while (body.children.length > 200) body.lastChild.remove(); } };
    },
    device(b, box, pg) {
      return () => { const r = b.state ? pg.v(b.state) : {}, s = stateOf(r.value, b.states);
        put(box, `<div class="dev">` + (b.state || b.sub ? `<div style="flex:1 1 130px">${b.state ? `<span class="pill s-${r.error ? "off" : s.state}" style="margin:0">${esc(r.error ? pg.t.unreadable : s.text)}</span>` : ""}${b.sub ? `<div class="hint">${esc(b.sub)}</div>` : ""}</div>` : "") +
          (b.items || []).map(d => { const q = pg.v(d.symbol); return `<div title="${esc(q.error || d.symbol)}"><div class="hint">${esc(d.label)}</div><div class="mid">${q.error ? `<small class="x">${esc(pg.t.unreadable)}</small>` : esc(show(q.value, d)) + unit(d)}</div></div>`; }).join("") + "</div>"); };
    },
    plc(b, box, pg) {
      const t = (b.port ? b.port + ":" : "") + `TwinCAT_SystemInfoVarList._TaskInfo[${b.task ?? 1}].`; const ms = { factor: 0.0001, decimals: 3 };
      return () => { const h = pg.health() || {}, state = b.port ? ((h.plcs || []).find(p => p.port === b.port) || {}).state : h.plc, row = (a, v) => `<tr><th scope="row">${esc(a)}</th><td class="v">${v}</td></tr>`, st = s => `<b class="s-${s === "Run" ? "ok" : "alarm"}">${esc(s ?? "–")}</b>`;
        put(box, `<table><tbody>` + row("Runtime", st(h.runtime)) + row(pg.t.plc, st(state)) + row(`${pg.t.cycle} (Task ${b.task ?? 1})`, esc(show(pg.v(t + "CycleTime").value, { factor: 0.0001 })) + " ms") + row(pg.t.exec, esc(show(pg.v(t + "LastExecTime").value, ms)) + " ms") + "</tbody></table>" + problem(pg.v(t + "CycleTime"))); };
    },
    text(b, box) { box.className = "md"; put(box, md(b.text)); },
    section(b, box) { box.remove(); },
    link(b, box, pg) { const a = document.createElement("a"); a.className = "btn"; a.textContent = b.label + " →"; a.href = "/p/" + b.page + "?" + new URLSearchParams(b.params || {}); a.onclick = e => pg.open && (e.preventDefault(), pg.open(b.page, b.params || {})); box.append(a); },
    insight(b, box, pg) {
      const out = el("", "note md"); out.style.background = "var(--sub)"; out.hidden = true;
      const q = el("", "examples"); box.append(q, out);
      b.questions.forEach(t => { const x = document.createElement("button"); x.type = "button"; x.className = "chipbtn"; x.textContent = t; q.append(x);
        x.onclick = async () => { q.querySelectorAll("button").forEach(y => y.disabled = true); out.hidden = false; out.style.marginTop = "10px"; out.innerHTML = `<b>${esc(t)}</b><p class="hint">${esc(pg.t.thinking)}</p>`;
          try { await pg.ask(t, html => { out.innerHTML = `<p><b>${esc(t)}</b></p>` + html; }); } catch (e) { out.innerHTML = `<p><b>${esc(t)}</b></p><p class="x">${esc(e.message)}</p>`; }
          q.querySelectorAll("button").forEach(y => y.disabled = false); }; });
    },
    condition(b, box, pg) {
      const list = b.style === "list", head = el(esc(b.condition), "mono hint"), body = el(""); if (list) box.append(head); box.append(body); if (!list) body.title = b.condition;
      let last = null, wide = 0; const draw = r => { last = r; wide = body.clientWidth; put(body, list ? conditionHtml(r, pg.t) : gatesHtml(r, pg.t, wide, b.labels)); };
      if (!list) new ResizeObserver(() => { if (last && Math.abs(body.clientWidth - wide) > 8) draw(last); }).observe(body);
      pg.every(3000, async () => { try { draw(await pg.api("/api/condition", { text: b.condition, pou: b.pou, method: b.method, instance: b.instance, port: b.port })); } catch (e) { put(body, `<p class="hint x">${esc(e.message)}</p>`); } });
    },
    sequence(b, box, pg) { sequenceBlock(b, box, pg); },
    io(b, box, pg) {
      const body = el(""); box.append(body); const q = b.terminal ? "terminal=" + encodeURIComponent(b.terminal) : "symbol=" + encodeURIComponent(b.symbol || "");
      const row = (ok, name, small, text, cls) => `<li><span class="led l-${ok === true ? "ok" : ok === false ? "alarm" : "none"}" aria-hidden="true"></span><span>${name}${small ? `<br><small>${small}</small>` : ""}</span><b class="s-${ok === true ? "ok" : ok === false ? "alarm" : "off"}">${esc(text)}</b></li>`;
      pg.every(3000, async () => { try {
        const r = await pg.api("/api/io/at?" + q), t = pg.t; if (!r.found) { put(body, `<p class="hint">${esc(t.ioNoWay)}</p>`); return; }
        const say = x => x.link ? t["ioLink_" + x.link] : x.state ? x.state + (x.ok ? "" : " · " + t.ioNotOp) : t.ioNoState;
        put(body, `<ul class="iosteps">` + row(r.master.ok, esc(r.master.name), esc(t.ioMaster), r.master.state || t.ioNoState) + r.way.map(x => row(x.ok, x.here ? `<b>${esc(x.name)}</b>` : esc(x.name), esc(x.desc || x.product), say(x))).join("") +
          (r.channel ? `<li><span class="led" style="visibility:hidden" aria-hidden="true"></span><span>${esc(r.channel)}<br><small>${esc(r.output ? t.ioOut : t.ioIn)}</small></span></li>` : "") + "</ul>" +
          (r.off ? `<p class="note warn">${esc(t.ioOff2)}</p>` : "") + (r.others && r.others.length ? `<p class="note bad">${esc(t.ioOthers)} ${esc(r.others.join(", "))}</p>` : "") + (r.master.why ? `<p class="hint">${esc(t.ioNoBus)} ${esc(r.master.why)}</p>` : ""));
      } catch (e) { put(body, `<p class="hint x">${esc(e.message)}</p>`); } });
    },
    advisor(b, box, pg) {
      const body = el(""), go = document.createElement("button"); go.type = "button"; go.className = "btn"; go.textContent = pg.t.advGo; box.append(body, go);
      go.onclick = async () => { go.disabled = true; body.innerHTML = `<p class="hint">${esc(pg.t.thinking)}</p>`; try { advisorInto(body, await pg.api("/api/advisor"), pg.t); } catch (e) { body.innerHTML = `<p class="x">${esc(e.message)}</p>`; } go.disabled = false; };
      go.click();
    },
    trace(b, box, pg) {
      const go = document.createElement("button"), out = el(""); go.type = "button"; go.className = "btn"; go.textContent = `${pg.t.record} (${b.seconds ?? 10} s)`; box.append(go, out); out.style.marginTop = "8px";
      go.onclick = async () => { go.disabled = true; try {
        const { id } = await pg.api("/api/trace", { vars: b.items.map(d => d.symbol), intervalMs: b.intervalMs ?? 20, seconds: b.seconds ?? 10 });
        for (;;) { await new Promise(r => setTimeout(r, 700)); if (pg.gone()) { pg.api("/api/trace/stop", { id }).catch(() => {}); return; }
          const t = await pg.api("/api/trace?id=" + encodeURIComponent(id)); traceInto(out, t, b.items.map(d => d.label), pg.t); if (t.done) break; }
      } catch (e) { out.innerHTML = `<p class="x">${esc(e.message)}</p>`; } go.disabled = false; };
    },
    tabs(b, box, pg) {
      const bar = el("", "tabs"); bar.setAttribute("role", "tablist"); box.append(bar);
      const draws = [], panes = b.tabs.map((t, i) => { const pane = el("", "grid"); pane.hidden = i > 0; pane.setAttribute("role", "tabpanel"); draws.push(...build(t.blocks, pane, pg)); box.append(pane);
        const x = document.createElement("button"); x.type = "button"; x.setAttribute("role", "tab"); x.setAttribute("aria-selected", i === 0); x.textContent = t.title; bar.append(x);
        x.onclick = () => { panes.forEach((p, k) => p.hidden = k !== i); bar.querySelectorAll("button").forEach(y => y.setAttribute("aria-selected", y === x)); }; return pane; });
      return now => draws.forEach(d => d(now));
    }
  };

  // ---------------------------------------------------------------- tiles: blocks with a place of their own on the grid (x, y, w, h)
  const ROW = 44, GRID = 14, TALL = { value: 3, kpi: 3, lamp: 4, bits: 4, gauge: 5, progress: 3, trend: 5, timeline: 4, chart: 5, table: 6, events: 5, log: 6, device: 5, condition: 6, sequence: 13, io: 6, trace: 9, plc: 5, advisor: 6, insight: 5, text: 3, section: 1, link: 2, tabs: 10 };
  const usualWidth = b => b.type === "section" ? 12 : b.w ?? (b.type === "tabs" || b.type === "sequence" ? 12 : 4);
  const hit = (a, b) => a.x < b.x + b.w && b.x < a.x + a.w && a.y < b.y + b.h && b.y < a.y + a.h;
  /** No two tiles on one place and no empty rows above one. The tile that is moved keeps its place, the others make room: up when they fit there, else down. */
  function pack(tiles, moved) {
    const order = l => [...l].sort((a, b) => a.y - b.y || a.x - b.x), put = moved ? [moved] : [], free = (t, y) => y >= 0 && !put.some(p => hit({ ...t, y }, p));
    for (const t of order(tiles.filter(t => t !== moved))) {
      if (!free(t, t.y)) { let y = t.y; while (y >= 0 && !free(t, y)) y--; if (y < 0) { y = t.y; while (!free(t, y)) y++; } t.y = y; }
      put.push(t);
    }
    const done = []; for (const t of order(tiles)) { while (t.y > 0 && !done.some(p => hit({ ...t, y: t.y - 1 }, p))) t.y--; done.push(t); }
  }
  /** The tiles of a page, or null when nobody arranged it; a block without a place comes below the others. */
  function tilesOf(blocks) {
    if (!blocks.some(b => b.h !== undefined)) return null;
    const list = blocks.map(b => { const w = usualWidth(b); return b.h === undefined ? { x: 0, y: 1e4, w, h: TALL[b.type] ?? 4 } : { x: Math.min(b.x, 12 - w), y: b.y, w, h: b.h }; });
    pack(list); return list;
  }
  const lay = (sec, t) => { for (const k of ["x", "y", "w", "h"]) sec.style.setProperty("--" + k, k === "x" || k === "y" ? t[k] + 1 : t[k]); };

  /** Lets the person move the tiles and change their size; blocks() gives the blocks of the page with their new places. */
  function arrange(grid, blocks, shown, t) {
    if (grid.clientWidth <= 660) return null;
    const secs = [...grid.children], box = grid.getBoundingClientRect(), rows = px => Math.max(1, Math.ceil((px + GRID - 4) / (ROW + GRID))), col = () => (grid.clientWidth + GRID) / 12;
    const tiles = tilesOf(blocks) || secs.map((s, i) => { const r = s.getBoundingClientRect(), w = usualWidth(blocks[i]); return { x: Math.min(12 - w, Math.round((r.left - box.left) / col())), y: Math.round((r.top - box.top) / (ROW + GRID)), w, h: blocks[i].type === "section" ? 1 : Math.min(40, Math.max(2, rows(r.height))) }; });
    pack(tiles); grid.classList.add("board", "arrange");
    const draw = () => secs.forEach((s, i) => lay(s, tiles[i])); draw();
    const scroller = () => { let e = grid.parentElement; while (e && !(e.scrollHeight > e.clientHeight && /auto|scroll/.test(getComputedStyle(e).overflowY))) e = e.parentElement; return e || document.scrollingElement; };
    secs.forEach((sec, i) => {
      const me = tiles[i], least = blocks[i].type === "section" ? 1 : 2, name = shown[i].title || blocks[i].type, cover = el("", "tile");
      const sizes = [[3, 3], [3, 8], [6, 6], [12, 6], [12, 13]];
      cover.innerHTML = `<div class="tilebar" tabindex="0" role="button" aria-label="${esc(t.tileMove + ": " + name)}"><svg viewBox="0 0 24 24" aria-hidden="true"><path d="M8 5h.01M8 12h.01M8 19h.01M16 5h.01M16 12h.01M16 19h.01"/></svg><b>${esc(name)}</b><span></span></div>` +
        `<select aria-label="${esc(t.tileSize + ": " + name)}"><option value="">${esc(t.tileSize)}</option>${sizes.map((s, k) => `<option value="${k}">${esc(t.tileSizes[k])} (${s[0]} × ${s[1]})</option>`).join("")}</select><div class="corner" aria-hidden="true"><svg viewBox="0 0 24 24"><path d="M20 8 8 20M20 15l-5 5"/></svg></div>`;
      sec.append(cover); const bar = cover.querySelector(".tilebar"), corner = cover.querySelector(".corner"), pick = cover.querySelector("select"), say = cover.querySelector("span");
      const tell = () => { say.textContent = `${me.w} × ${me.h}`; }; tell();
      /** From the places at the start, so what was pushed away comes back when the tile goes on. */
      const change = (start, to) => { tiles.forEach((x, k) => Object.assign(x, start[k])); Object.assign(me, to); me.w = Math.min(12, Math.max(2, me.w)); me.h = Math.min(40, Math.max(least, me.h)); me.x = Math.min(12 - me.w, Math.max(0, me.x)); me.y = Math.max(0, me.y); pack(tiles, me); draw(); tell(); };
      const now = () => tiles.map(x => ({ ...x }));
      pick.onchange = () => { const s = sizes[pick.value]; pick.value = ""; if (s) change(now(), { w: s[0], h: least === 1 ? 1 : s[1] }); };
      bar.onkeydown = e => { const d = { ArrowLeft: [-1, 0], ArrowRight: [1, 0], ArrowUp: [0, -1], ArrowDown: [0, 1] }[e.key]; if (!d) return; e.preventDefault();
        if (e.shiftKey) { change(now(), { w: Math.min(12 - me.x, me.w + d[0]), h: me.h + d[1] }); return; }
        // up and down go past the neighbour, one row alone would change nothing
        const y0 = me.y, x0 = me.x, start = now(); for (let n = 1; n < 60; n++) { change(start, { x: x0 + d[0] * n, y: y0 + d[1] * n }); if (me.y !== y0 || me.x !== x0 || y0 + d[1] * n < 0) break; } sec.scrollIntoView({ block: "nearest" }); };
      const drag = (grip, size) => {
        let start = null, last = null, gx = 0, gy = 0, frame = 0;
        const move = () => { const g = grid.getBoundingClientRect(), x = last.clientX - g.left - gx, y = last.clientY - g.top - gy, r = ROW + GRID;
          if (size) change(start, { w: Math.min(12 - start[i].x, Math.round((x + GRID) / col()) - start[i].x), h: Math.round((y + GRID) / r) - start[i].y });
          else { change(start, { x: Math.round(x / col()), y: Math.round(y / r) }); sec.style.translate = `${x - me.x * col()}px ${y - me.y * r}px`; } };
        // near the edge the page goes on
        const edge = () => { if (!start) return; const s = scroller(), r = s === document.scrollingElement ? { top: 0, bottom: innerHeight } : s.getBoundingClientRect(), d = last.clientY > r.bottom - 48 ? 12 : last.clientY < r.top + 96 ? -12 : 0, was = s.scrollTop; if (d) { s.scrollTop += d; if (s.scrollTop !== was) move(); } frame = requestAnimationFrame(edge); };
        grip.onpointerdown = e => { if (e.button) return; e.preventDefault(); bar.focus({ preventScroll: true }); grip.setPointerCapture(e.pointerId); const r = sec.getBoundingClientRect(); gx = e.clientX - (size ? r.right : r.left); gy = e.clientY - (size ? r.bottom : r.top); start = now(); last = e; sec.classList.add("moving"); frame = requestAnimationFrame(edge); };
        grip.onpointermove = e => { if (start) { last = e; move(); } };
        grip.onpointerup = grip.onpointercancel = e => { if (!start) return; if (e.type === "pointercancel") change(start, {}); start = null; cancelAnimationFrame(frame); sec.style.translate = ""; sec.classList.remove("moving"); };
      };
      drag(bar, false); drag(corner, true);
    });
    return { blocks: () => blocks.map((b, i) => ({ ...b, ...tiles[i] })).sort((a, b) => a.y - b.y || a.x - b.x) };
  }

  function build(blocks, grid, pg) {
    const draws = [], tiles = grid.classList.contains("top") ? tilesOf(blocks) : null; grid.classList.toggle("board", !!tiles);
    for (const [i, b] of blocks.entries()) {
      const sec = document.createElement("section"); sec.className = "b card t-" + b.type + (b.type === "section" ? " sec" : ""); sec.style.setProperty("--w", usualWidth(b)); if (tiles) lay(sec, tiles[i]);
      if (b.title) { const h = document.createElement("h3"); h.textContent = b.title; sec.append(h); }
      const box = el(""); sec.append(box); grid.append(sec);
      const d = kinds[b.type]?.(b, box, pg); if (d) draws.push(d);
      if (!["section", "link", "tabs"].includes(b.type)) sizes(sec, box, b, pg, i);
    }
    return draws;
  }

  // ---------------------------------------------------------------- the size of what a tile shows, and one tile over the whole window
  const ICON = d => `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${d}"/></svg>`, LESS = "M5 12h14", MORE = "M5 12h14M12 5v14";
  const button = (cls, name, html, f) => { const x = document.createElement("button"); x.type = "button"; x.className = cls; x.title = name; x.setAttribute("aria-label", name); x.innerHTML = html; x.onclick = f; return x; };
  /** Two fingers or Ctrl+wheel: zoom(z). One finger scrolls as usual. */
  function pinching(area, size, zoom) {
    let start = null; const far = e => Math.hypot(e.touches[0].clientX - e.touches[1].clientX, e.touches[0].clientY - e.touches[1].clientY) || 1;
    area.addEventListener("wheel", e => { if (!e.ctrlKey) return; e.preventDefault(); zoom(size() * Math.exp(-e.deltaY * .0015)); }, { passive: false });
    area.addEventListener("touchstart", e => { start = e.touches.length === 2 ? { d: far(e), z: size() } : null; }, { passive: true });
    area.addEventListener("touchmove", e => { if (!start || e.touches.length !== 2) return; e.preventDefault(); zoom(start.z * far(e) / start.d); }, { passive: false });
    for (const k of ["touchend", "touchcancel"]) area.addEventListener(k, () => { start = null; });
  }
  function sizes(sec, box, b, pg, i) {
    const t = pg.t, q = t.seq, chain = b.type === "sequence", key = `tcagent-tile${location.pathname}/${b.title || b.type}/${i}`;      // a chain has a zoom of its own
    let size = 1, big = null; try { size = Math.min(3, Math.max(.6, parseFloat(localStorage.getItem(key)) || 1)); } catch { }
    const tools = document.createElement("span"); tools.className = "tools";
    const usual = button("pct", q.zoomFull, "", () => zoom(1)), max = button("max", t.tileMax + (b.title ? ": " + b.title : ""), ICON("M9 4H4v5M15 4h5v5M9 20H4v-5M15 20h5v-5"), () => open());
    tools.append(usual, max); sec.append(tools); if (!b.title) sec.classList.add("bare");
    const show = z => { box.style.zoom = z === 1 ? "" : z; };
    function zoom(z) {
      if (big) { big.size = Math.min(6, Math.max(.6, z)); show(big.size); big.pct.textContent = Math.round(big.size * 100) + " %"; return; }
      size = Math.min(3, Math.max(.6, z)); if (Math.abs(size - 1) < .04) size = 1; show(size); usual.hidden = size === 1; usual.textContent = Math.round(size * 100) + " %";
      try { size === 1 ? localStorage.removeItem(key) : localStorage.setItem(key, size.toFixed(2)); } catch { }
    }
    if (!chain) { zoom(size); pinching(sec, () => big ? big.size : size, zoom); }
    /** The largest size at which everything is to be seen without scrolling and without a broken word. */
    function fit() {
      if (b.type === "trend") return zoom(Math.min(2, Math.max(1, box.clientWidth / (big.size || 1) / 700)));
      sec.classList.add("fit"); let z = 4.5;
      for (; z > 1; z -= .25) { show(z); if (box.scrollHeight <= box.clientHeight + 1 && box.scrollWidth <= box.clientWidth + 1 && ![...box.querySelectorAll("*")].some(e => e.scrollWidth > e.clientWidth + 1 && e.clientWidth && !e.closest("svg"))) break; }
      sec.classList.remove("fit"); if (z > 1.25) z -= .25; zoom(["text", "insight", "log", "advisor", "table", "events", "condition"].includes(b.type) ? Math.min(z, 2.5) : z);
    }
    function open() {
      const d = document.createElement("dialog"), place = document.createElement("div"), head = el("", "bar"), body = el("", "pagebox"), one = el("", "one board"), name = document.createElement("h2");
      d.className = "bigtile"; name.textContent = b.title || t.tileOne; d.setAttribute("aria-label", name.textContent);
      place.className = sec.className; place.style.cssText = sec.style.cssText + `;height:${sec.offsetHeight}px;visibility:hidden`;
      const pct = button("", t.tileFit, "", () => fit()), group = el("", "sqzoom"), shut = button("btn primary shut", t.close, ICON("M6 6l12 12M18 6L6 18"), () => d.close());
      group.append(button("", q.zoomOut, ICON(LESS), () => zoom(Math.round(big.size / 1.2 * 20) / 20)), pct, button("", q.zoomIn, ICON(MORE), () => zoom(Math.round(big.size * 1.2 * 20) / 20)));
      head.append(name); if (!chain) head.append(group); head.append(shut); d.append(head, body); body.append(one); document.body.append(d);
      sec.replaceWith(place); one.append(sec); big = { size: 1, pct }; show(1); d.showModal(); shut.focus({ preventScroll: true }); if (!chain) fit();
      // Back on a phone closes the tile and does not leave the view
      let back = false; const stop = f => { const g = e => { e.stopImmediatePropagation(); f && f(); }; window.addEventListener("popstate", g, { capture: true, once: true }); return () => window.removeEventListener("popstate", g, { capture: true }); };
      history.pushState({ tile: true }, ""); const off = stop(() => { back = true; d.close(); });
      const turned = chain ? null : new ResizeObserver(() => { if (big && big.w !== innerWidth) { big.w = innerWidth; if (big.seen) fit(); big.seen = true; } }); if (turned) turned.observe(body);
      const away = leave => { if (!big) return; big = null; if (turned) turned.disconnect(); off(); pg.over.delete(away); place.replaceWith(sec); d.remove(); if (!chain) show(size); if (!leave && !back) { stop(); history.back(); } if (!leave) max.focus({ preventScroll: true }); };
      d.onclose = () => away(false); pg.over.add(away);
    }
  }

  // ---------------------------------------------------------------- shared with the tools next to the chat
  function conditionHtml(r, t) {
    const val = v => v === true ? `<span class="t">TRUE</span>` : v === false ? `<span class="f">FALSE</span>` : "?";
    const blocking = new Set((r.missing || []).flat().map(m => m.atom));
    const node = (n, d) => n.op === "atom"
      ? `<div style="padding-left:${d * 16}px" class="${blocking.has(n.atom) ? "blk" : ""}"><span class="mono">${esc(r.atoms[n.atom].text)}</span> ${val(n.value)}${blocking.has(n.atom) ? " ← " + esc(t.blocks) : ""}</div>`
      : `<div style="padding-left:${d * 16}px"><b>${esc(n.op.toUpperCase())}</b> ${val(n.value)}</div>` + n.kids.map(k => node(k, d + 1)).join("");
    return `<div class="tree"><b>${esc(t.result)}:</b> ${val(r.result)} <span class="hint">${esc(r.time)}</span>${node(r.tree, 0)}</div>`;
  }

  const measure = (() => { let c; return (s, font) => { c ??= document.createElement("canvas").getContext("2d"); c.font = font; return c.measureText(s).width; }; })();
  const FONT = '"Segoe UI",system-ui,sans-serif', cut = (s, w, font) => { if (measure(s, font) <= w) return s; let n = s.length; while (n > 1 && measure(s.slice(0, n) + "…", font) > w) n--; return s.slice(0, n) + "…"; };

  /** The condition as logic gates, drawn like the condition view of the IDE: the parts on the left with a lamp, gates (&, ≥1, =1)
      with right-angled lines, NOT as a dot. What is TRUE is green and thicker, what is not readable grey and dashed, the parts
      that keep the result FALSE are marked. labels: [{part, label}] in plain words; else the comment of the declaration. */
  function gatesHtml(r, t, width, labels) {
    const same = s => String(s ?? "").replace(/\s+/g, "").toLowerCase(), given = new Map((labels || []).map(l => [same(l.part), l.label]));
    const blocking = new Map((r.missing || []).flat().map(m => [m.atom, m.want]));
    // NOT is no gate but a dot at the input it belongs to
    const op = n => String(n.op).toLowerCase(), build = n => { let not = false; while (op(n) === "not" && n.kids.length) { not = !not; n = n.kids[0]; }
      const g = { op: op(n), atom: n.atom, value: n.value ?? null, kids: [], not: false }; if (n.op !== "atom" && n.op !== "const") g.kids = (n.kids || []).map(k => { const x = build(k); return { ...x.g, not: x.not }; }); return { g, not }; };
    const { g: root, not: rootNot } = build(r.tree), leaves = [], text = i => (r.atoms[i] || {}).text ?? "?";
    const name = i => given.get(same(text(i))) ?? comment(i) ?? text(i);
    const opsOf = i => (r.operands || []).filter(o => o.atom === i && !o.constant);
    const comment = i => { const o = opsOf(i); return o.length === 1 && o[0].comment ? o[0].comment : null; };
    const walk = g => g.kids.length ? g.kids.forEach(walk) : leaves.push(g); walk(root);
    const depth = g => g.h = g.kids.length ? 1 + Math.max(...g.kids.map(depth)) : 0, levels = depth(root);
    const room = width || 600, tight = room < 480, rowH = 44, colW = tight ? 48 : 66, gateW = tight ? 30 : 38, right = levels * colW + (tight ? 80 : 92), big = "600 13px " + FONT, small = "11.5px " + FONT;
    leaves.forEach((g, i) => { g.y = 24 + i * rowH;
      if (g.op === "const") { g.top = g.value ? "TRUE" : "FALSE"; g.sub = ""; return; }
      const o = opsOf(g.atom), bad = o.find(x => x.error), compare = o.length > 1 || /[<>=]/.test(text(g.atom));
      g.top = name(g.atom); g.bad = !!bad; g.sub = bad ? t.unreadable + ": " + bad.error : [g.top === text(g.atom) ? "" : text(g.atom), compare ? o.map(x => show(x.value)).join(" · ") : ""].filter(Boolean).join("  →  "); });
    const natural = Math.max(...leaves.map(g => Math.max(measure(g.top, big), measure(g.sub, small)))) + 12;
    const labelW = Math.max(110, Math.min(natural, Math.max(110, room - right - 46), 420)), start = 24 + labelW + 22, W = start + right, H = leaves.length * rowH + 6;
    const place = g => { if (!g.kids.length) return g.y; const ys = g.kids.map(place); g.x = start + (g.h - 1) * colW; return g.y = (ys[0] + ys[ys.length - 1]) / 2; }; place(root);
    const ink = v => v === true ? "var(--ok)" : v === false ? "var(--ink)" : "var(--mut)", pen = v => `stroke="${ink(v)}" stroke-width="${v === true ? 2.6 : 1.4}"${v === null ? ' stroke-dasharray="4 3"' : ""}`;
    const wire = (x1, x2, y, v) => `<line x1="${x1}" x2="${x2}" y1="${y}" y2="${y}" ${pen(v)}/>`, dot = (x, y, v) => `<circle cx="${x}" cy="${y}" r="4" fill="var(--card)" ${pen(v === null ? null : !v)}/>`;
    const out = g => g.kids.length ? g.x + gateW : start - 18;
    let s = "";
    leaves.forEach(g => { const stop = blocking.has(g.atom) && g.op === "atom", v = g.bad ? null : g.value;
      if (stop) s += `<rect x="1" y="${g.y - 19}" width="${start - 20}" height="38" rx="6" fill="var(--badT)"/>`;
      s += `<circle cx="13" cy="${g.y}" r="7" fill="${v === true ? "var(--ok)" : "none"}" ${pen(v)}/><g><title>${esc([g.top, g.sub].filter(Boolean).join("\n"))}</title><text x="28" y="${g.sub ? g.y - 2 : g.y + 5}" style="font:${esc(big)}" fill="var(--${g.bad ? "mut" : "ink"})">${esc(cut(g.top, labelW - 8, big))}</text>` +
        (g.sub ? `<text x="28" y="${g.y + 13}" style="font:${esc(small)}" fill="var(--mut)">${esc(cut(g.sub, labelW - 8, small))}</text>` : "") + "</g>"; });
    const gate = g => { if (!g.kids.length) return; g.kids.forEach(gate);
      const a = Math.min(g.kids[0].y - 14, g.y - 18), z = Math.max(g.kids[g.kids.length - 1].y + 14, g.y + 18), sym = { and: "&", and_then: "&", or: "≥1", or_else: "≥1", xor: "=1" }[g.op] ?? g.op;
      g.kids.forEach(k => { s += wire(out(k), g.x - (k.not ? 8 : 0), k.y, k.value) + (k.not ? dot(g.x - 4, k.y, k.value) : ""); });
      s += `<rect x="${g.x}" y="${a}" width="${gateW}" height="${z - a}" rx="3" fill="var(--${g.value === true ? "okT" : "card"})" ${pen(g.value)}/><text x="${g.x + gateW / 2}" y="${g.y + 5}" text-anchor="middle" style="font:${esc("600 15px " + FONT)}" fill="${ink(g.value)}">${esc(sym)}</text>`; };
    gate(root);
    const res = r.result ?? null, rx = W - 74, word = res === true ? "TRUE" : res === false ? "FALSE" : "?", tone = res === true ? "ok" : res === false ? "bad" : "mut";
    s += wire(out(root), rx - (rootNot ? 8 : 0), root.y, root.value) + (rootNot ? dot(rx - 4, root.y, root.value) : "") +
      `<rect x="${rx}" y="${root.y - 13}" width="70" height="26" rx="13" fill="var(--${tone === "mut" ? "card" : tone + "T"})" stroke="var(--${tone})" stroke-width="1.6"/><text x="${rx + 35}" y="${root.y + 5}" text-anchor="middle" style="font:${esc("700 13px " + FONT)}" fill="var(--${tone})">${word}</text>`;
    // in words what is missing: the shortest two ways
    const way = w => w.slice(0, 4).map(m => name(m.atom) + (m.want === false ? " = FALSE" : "")).join(` ${t.and} `) + (w.length > 4 ? " …" : ""), ways = r.missing || [];
    const lines = res === true ? [] : res === null ? [t.condUnknown] : ways.slice(0, 2).map((w, i) => (i ? t.or : t.missingFor) + " " + way(w)); if (ways.length > 2 && lines.length > 1) lines.push(t.or + " …");
    return `<div class="scroll"><svg viewBox="0 0 ${W} ${H}" style="display:block;width:${Math.round(Math.max(Math.min(W, room), W * .72))}px" role="img" aria-label="${esc(`${t.result}: ${word}. ${lines.join(" ")}`)}">${s}</svg></div>` + lines.map(l => `<div class="missing">${esc(l)}</div>`).join("") + `<div class="hint">${esc(r.time)}</div>`;
  }

  // ---------------------------------------------------------------- step chain (SFC): the chart, its live state, one step in detail
  /** A line that changes the size of the part behind it: drag it (mouse or finger), or the arrow keys; a double click or tap gives the usual size back.
      get/set the size in pixels, null = the usual one; up = the part grows against the axis (it is below or right of the line). */
  function splitter(line, o) {
    const row = line.classList.contains("row"), most = () => Math.max(o.min, o.max()), fit = v => Math.round(Math.min(most(), Math.max(o.min, v)));
    const keep = v => { try { v === null ? localStorage.removeItem(o.key) : localStorage.setItem(o.key, v); } catch { } }, tell = () => { line.setAttribute("aria-valuemin", o.min); line.setAttribute("aria-valuemax", Math.round(most())); line.setAttribute("aria-valuenow", Math.round(o.get())); };
    const to = v => { const x = v === null ? null : fit(v); o.set(x); tell(); return x; };
    let from = null, size = 0, last = null, tapped = 0;
    line.onpointerdown = e => { if (e.button) return; e.preventDefault(); line.setPointerCapture(e.pointerId); from = row ? e.clientY : e.clientX; size = o.get(); last = null; line.classList.add("drag"); };
    line.onpointermove = e => { if (from !== null) last = to(size + ((row ? e.clientY : e.clientX) - from) * (o.up ? -1 : 1)); };
    line.onpointerup = line.onpointercancel = () => { if (from === null) return; from = null; line.classList.remove("drag"); if (last !== null && Math.abs(last - size) > 3) { keep(last); return; }
      if (last !== null) to(size);
      if (Date.now() - tapped < 450) { tapped = 0; keep(null); to(null); } else tapped = Date.now(); };
    line.onkeydown = e => { const d = { [row ? "ArrowDown" : "ArrowRight"]: 1, [row ? "ArrowUp" : "ArrowLeft"]: -1 }[e.key]; if (!d) return; e.preventDefault(); keep(to(o.get() + d * 24 * (o.up ? -1 : 1))); };
    // the size of the last time, within the room there is now
    return () => { let v = null; try { v = parseFloat(localStorage.getItem(o.key)); } catch { } to(v > 0 ? v : null); };
  }
  const NS = 214, TH = 40, GAP = 30;
  /** Two lines of a text at most, by its measured width. */
  function twoLines(s, w, font) {
    if (measure(s, font) <= w) return [s];
    const words = s.split(" "); let a = words.shift(); while (words.length && measure(a + " " + words[0], font) <= w) a += " " + words.shift();
    return words.length ? [cut(a, w, font), cut(words.join(" "), w, font)] : [cut(a, w, font)];
  }
  const secs = s => s < 60 ? s.toLocaleString(document.documentElement.lang, { minimumFractionDigits: 1, maximumFractionDigits: 1 }) + " s" : span(s);

  /** The chart as SVG: steps below each other, branches side by side, a jump leaves to the right. Every transition has its way
      drawn a second time (class way), shown when the chain took it. */
  function chartSvg(chart, t) {
    const all = l => l.flatMap(n => [n, ...(n.branches || []).flatMap(all)]), nodes = all(chart), steps = nodes.filter(n => n.kind === "step"), trans = nodes.filter(n => n.kind === "transition");
    const big = "600 13px " + FONT, small = "11.5px " + FONT, lines = new Map(steps.map(n => [n, twoLines(n.title, NS - 52, big)])), SH = Math.max(...[...lines.values()].map(l => l.length)) > 1 ? 64 : 48;
    // the same text at most of the transitions (nState = OK) says nothing: only in the tooltip
    const often = new Map(); trans.forEach(n => often.set(n.name, (often.get(n.name) || 0) + 1));
    const quiet = n => !n.title && often.get(n.name) > 3 && often.get(n.name) > trans.length * .4;
    let base = "", ways = "", ticks = "", boxes = "", W = 0, H = 0; const at = new Map();
    const d = p => "M" + p.map(q => q.join(" ")).join("L"), line = p => { base += `<path d="${d(p)}"/>`; }, paths = [];
    const step = (n, x, y) => { const l = lines.get(n), named = n.title !== n.name; at.set(n.name, { x, y, w: NS, h: SH });
      boxes += `<g class="sqs" data-step="${esc(n.name)}" tabindex="0" role="button" aria-label="${esc(n.title + (named ? " (" + n.name + ")" : ""))}"><title>${esc(n.title + (named ? " (" + n.name + ")" : ""))}</title><rect x="${x}" y="${y}" width="${NS}" height="${SH}" rx="6"/>` +
        (n.initial ? `<rect class="in" x="${x + 3.5}" y="${y + 3.5}" width="${NS - 7}" height="${SH - 7}" rx="4"/>` : "") +
        `<path class="done" d="M${x + 13} ${y + SH / 2}l5 5 9-11"/><path class="run" d="M${x + 14} ${y + SH / 2 - 8}l12 8-12 8z"/><circle class="idle" cx="${x + 20}" cy="${y + SH / 2}" r="5"/>` +
        l.map((s, i) => `<text x="${x + 38}" y="${y + 19 + i * 16}" style="font:${esc(big)}">${esc(s)}</text>`).join("") +
        `<text class="m" x="${x + 38}" y="${y + SH - 10}" style="font:${esc(small)}">${named ? esc(n.name) : ""}</text><text class="m time" x="${x + NS - 10}" y="${y + SH - 10}" text-anchor="end" style="font:${esc(small)}"></text></g>`; };
    /** One column; lead = the line that comes in. Gives its width, its end and the way that is still open at the end. */
    const column = (l, x, y, lead) => {
      const ax = x + NS / 2; let w = NS, open = true, way = null, entry = lead;
      l.forEach((n, i) => {
        if (!open) return;
        if (n.kind === "step") { step(n, x, y); y += SH; way = null; entry = [[ax, y]]; }
        else if (n.kind === "transition") {
          const my = y + TH / 2; line([[ax, y], [ax, y + TH]]); way = { id: n.id, p: [...(entry || [[ax, y]]), [ax, y + TH]] }; paths.push(way);
          const text = n.title || n.name, room = NS / 2 + GAP - 26;
          ticks += `<g class="sqt" data-way="${esc(n.id)}"><title>${esc([n.title, n.name].filter(Boolean).join("\n"))}</title><rect x="${ax - 16}" y="${my - 2}" width="32" height="4"/>` + (quiet(n) ? "" : `<text x="${ax + 22}" y="${my + 4}" style="font:${esc(small)}">${esc(cut(text, room, small))}</text>`) + "</g>";
          y += TH; entry = null;
        } else if (n.kind === "jump") {
          const to = ax + 58, p = [[ax, y], [ax, y + 12], [to, y + 12]]; line(p); if (way) way.p.push(...p);
          ticks += `<g class="sqj" data-jump="${esc(n.name)}"><title>${esc(t.jump + " " + n.name)}</title><path d="M${to} ${y + 6}l10 6-10 6z"/><text x="${to + 16}" y="${y + 16}" style="font:${esc("600 12px " + FONT)}">${esc(n.name)}</text></g>`;
          w = Math.max(w, NS / 2 + 78 + measure(n.name, "600 12px " + FONT)); y += 26; open = false;
        } else {
          const par = n.kind === "parallel", top = y + (i && l[i - 1].kind === "step" ? 12 : 4), into = way; let bx = x; const cols = [];
          for (const b of n.branches) { const c = column(b, bx, top + (par ? 6 : 0), par ? null : [...(entry || [[ax, y]]), [ax, top], [bx + NS / 2, top]]); cols.push({ ...c, ax: bx + NS / 2 }); bx += c.w + GAP; }
          line([[ax, y], [ax, top]]); if (into && !par) into.p.push([ax, top]);
          const rail = (a, z, yy) => { if (par) { line([[a - 40, yy], [z + 40, yy]]); line([[a - 40, yy + 4], [z + 40, yy + 4]]); } else line([[a, yy], [z, yy]]); };
          rail(ax, cols[cols.length - 1].ax, top); if (par) cols.forEach(c => line([[c.ax, top + 4], [c.ax, top + 6]]));
          const back = cols.filter(c => c.open), end = Math.max(...cols.map(c => c.y)) + 4; w = Math.max(w, bx - GAP - x);
          if (back.length) { back.forEach(c => { line([[c.ax, c.y], [c.ax, end]]); if (c.way && !par) c.way.p.push([c.ax, end], [ax, end], [ax, end + 10]); }); rail(ax, Math.max(...back.map(c => c.ax)), end); line([[ax, end + (par ? 4 : 0)], [ax, end + 10]]); y = end + 10; }
          else { y = end; open = false; }
          way = null; entry = [[ax, y]];
        }
      });
      return { w, y, open, way };
    };
    const c = column(chart, 6, 6, null); W = c.w + 14; H = c.y + 10;
    ways = paths.map(p => `<path data-way="${esc(p.id)}" d="${d(p.p)}"/>`).join("");
    return { W, H, at, steps, html: `<svg class="sq" viewBox="0 0 ${W} ${H}" width="${W}" height="${H}" role="group" aria-label="${esc(t.chain)}"><g class="base">${base}</g><g class="ways">${ways}</g>${ticks}${boxes}</svg>` };
  }

  /** What a way out of the step still needs, in words: the comment of the variable, else the part as in the code. */
  function holdsBack(look) {
    if (!look || !look.missing || !look.missing.length) return [];
    return look.missing[0].map(m => { const o = (look.operands || []).filter(q => q.atom === m.atom && !q.constant), text = look.atoms[m.atom].text, c = o.length === 1 && o[0].comment && !/[<>=]/.test(text) ? o[0].comment : null;
      return { text: c || text, code: c ? text : null, want: m.want, unread: look.atoms[m.atom].value === null }; });
  }
  const holdText = (list, t) => list.slice(0, 4).map(h => h.text + (h.want === false ? " = FALSE" : "")).join(` ${t.and} `) + (list.length > 4 ? " …" : "");

  function sequenceBlock(b, box, pg) {
    const t = pg.t, q = t.seq, args = { instance: b.instance, ...(b.pou ? { pou: b.pou } : {}), ...(b.port ? { port: b.port } : {}) }, ask = (path, more) => pg.api(path + "?" + new URLSearchParams({ ...args, ...more }));
    box.innerHTML = `<div class="sqhead"><span class="pill s-off" role="status"></span><span class="gap"></span><span class="sqzoom" role="group">${[["out", "zoomOut", "M5 12h14"], ["full", "zoomFull"], ["in", "zoomIn", "M5 12h14M12 5v14"], ["fit", "zoomFit", "M4 9V4h5M15 4h5v5M20 15v5h-5M9 20H4v-5"]].map(([k, l, p]) => `<button type="button" data-zoom="${k}" title="${esc(q[l])}" aria-label="${esc(q[l])}">${p ? `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${p}"/></svg>` : "100 %"}</button>`).join("")}</span><button type="button" class="btn sqmode"></button><button type="button" class="btn sqall"></button></div><div class="note warn sqnote" hidden></div>` +
      `<div class="sqbody"><div class="sqchart" tabindex="-1"></div><div class="split col" role="separator" aria-orientation="vertical" tabindex="0" aria-label="${esc(q.widthOf)}"></div><div class="sqdetail" hidden><div class="sqtitle"><h4></h4><button type="button" class="iconbtn" aria-label="${esc(t.close)}" title="${esc(t.close)}">×</button></div>` +
      `<div class="tabs" role="tablist">${["wait", "code", "runs"].map(k => `<button type="button" role="tab" data-tab="${k}">${esc(q[k])}</button>`).join("")}</div><div class="sqpane"></div><button type="button" class="btn primary sqone">${esc(q.explainStep)}</button></div></div><div class="note md sqanswer" hidden></div>`;
    const $ = s => box.querySelector(s), chartBox = $(".sqchart"), detail = $(".sqdetail"), pane = $(".sqpane"), note = $(".sqnote"), answer = $(".sqanswer"), pill = $(".pill");
    let chain = null, svg = null, live = null, open = null, tab = "wait", step = null, moved = 0, file = null, lead = null, drawn = "", fetching = 0, compact = b.style === "compact" || (b.style === undefined && box.clientWidth > 0 && box.clientWidth < 420);
    // -------------------------------------------- zoom, and the line between the chart and the step
    let zoom = 1;
    function size() { const s = chartBox.querySelector("svg.sq"); $(".sqzoom").hidden = compact; if (!s || !svg) return; s.setAttribute("width", svg.W * zoom); s.setAttribute("height", svg.H * zoom); $("[data-zoom=full]").textContent = Math.round(zoom * 100) + " %"; }
    /** The point x, y of the chart box (its middle when left out) stays where it is. */
    function zoomTo(z, x = chartBox.clientWidth / 2, y = chartBox.clientHeight / 2) { const old = zoom, left = chartBox.scrollLeft + x, top = chartBox.scrollTop + y; zoom = Math.min(2, Math.max(.2, z)); moved = Date.now(); size(); chartBox.scrollLeft = left * zoom / old - x; chartBox.scrollTop = top * zoom / old - y; }
    const steps = d => zoomTo(Math.round((zoom * (d > 0 ? 1.2 : 1 / 1.2)) * 20) / 20 || .2);
    box.querySelectorAll("[data-zoom]").forEach(x => { x.onclick = () => { const k = x.dataset.zoom; if (!svg) return; if (k === "in") steps(1); else if (k === "out") steps(-1); else if (k === "full") zoomTo(1);
      else zoomTo(Math.min(1, (chartBox.clientWidth - 2) / svg.W, (parseFloat(getComputedStyle(chartBox).maxHeight) || chartBox.clientHeight) / svg.H)); }; });
    chartBox.addEventListener("wheel", e => { if (!e.ctrlKey || compact) return; e.preventDefault(); const r = chartBox.getBoundingClientRect(); zoomTo(zoom * Math.exp(-e.deltaY * .0015), e.clientX - r.left, e.clientY - r.top); }, { passive: false });
    // two fingers: the distance is the zoom, the point between them stays (one finger scrolls)
    let pinch = null; const two = e => { const [a, c] = e.touches, r = chartBox.getBoundingClientRect(); return { d: Math.hypot(a.clientX - c.clientX, a.clientY - c.clientY) || 1, x: (a.clientX + c.clientX) / 2 - r.left, y: (a.clientY + c.clientY) / 2 - r.top }; };
    chartBox.addEventListener("touchstart", e => { pinch = e.touches.length === 2 && !compact ? { ...two(e), zoom } : null; }, { passive: true });
    chartBox.addEventListener("touchmove", e => { if (!pinch || e.touches.length !== 2) return; e.preventDefault(); const n = two(e); zoomTo(pinch.zoom * n.d / pinch.d, n.x, n.y); }, { passive: false });
    ["touchend", "touchcancel"].forEach(k => chartBox.addEventListener(k, () => { pinch = null; }));
    const body = $(".sqbody"), widthNow = splitter($(".split"), { key: "tcagent-step-width", min: 300, max: () => body.clientWidth - 280, up: true, get: () => detail.offsetWidth, set: v => { detail.style.width = v === null || !body.classList.contains("wide") ? "" : v + "px"; } });
    function sides() { const wide = !detail.hidden && body.clientWidth >= 720; body.classList.toggle("wide", wide); widthNow(); }
    new ResizeObserver(sides).observe(body);
    const titled = name => { const n = svg && svg.steps.find(s => s.name === name); return n ? n.title : name; };
    const long = a => { const u = live.usual[a.step]; return u !== undefined && a.seconds > Math.max(2 * u, u + 2); };

    async function load() {
      chain = await ask("/api/sequence"); svg = chartSvg(chain.chart, q);
      chartBox.innerHTML = svg.html;
      chartBox.querySelectorAll(".sqs").forEach(g => { const go = () => choose(g.dataset.step); g.onclick = go; g.onkeydown = e => { if (e.key === "Enter" || e.key === " ") { e.preventDefault(); go(); } }; });
      chartBox.querySelectorAll(".sqj").forEach(g => { g.onclick = () => center(g.dataset.jump); });
      mode(); size(); lead = null;
    }
    function mode() { $(".sqzoom").hidden = compact; $(".sqmode").textContent = compact ? q.whole : q.compact; chartBox.classList.toggle("small", compact); drawn = ""; if (compact) chartBox.innerHTML = ""; else if (svg && !chartBox.querySelector("svg")) { const s = svg; chartBox.innerHTML = s.html; } }
    $(".sqmode").onclick = async () => { compact = !compact; chartBox.innerHTML = ""; if (compact) mode(); else { await load().catch(() => {}); } draw(); };
    function center(name) { const p = svg && svg.at.get(name), s = chartBox.querySelector("svg"); if (!p || !s) return; const k = s.getBoundingClientRect().width / svg.W || 1;
      chartBox.scrollTo({ left: (p.x + p.w / 2) * k - chartBox.clientWidth / 2, top: (p.y + p.h / 2) * k - chartBox.clientHeight / 2, behavior: matchMedia("(prefers-reduced-motion:reduce)").matches ? "auto" : "smooth" }); }
    ["wheel", "pointerdown", "keydown"].forEach(e => chartBox.addEventListener(e, () => { moved = Date.now(); }, { passive: true }));

    function choose(name) { open = name; step = null; detail.hidden = !name; sides(); chartBox.querySelectorAll(".sqs").forEach(g => g.classList.toggle("open", g.dataset.step === name)); if (name) { $("h4").textContent = titled(name) + (titled(name) !== name ? ` (${name})` : ""); pane.innerHTML = `<p class="hint">${esc(t.thinking)}</p>`; tabs(); detailNow(); } }
    $(".sqtitle button").onclick = () => choose(null);
    function tabs() { detail.querySelectorAll("[data-tab]").forEach(x => x.setAttribute("aria-selected", x.dataset.tab === tab)); }
    detail.querySelectorAll("[data-tab]").forEach(x => { x.onclick = () => { tab = x.dataset.tab; tabs(); drawPane(); }; });

    async function detailNow() {
      const name = open || (compact && live && live.active[0] ? live.active[0].step : null); if (!name) return;
      const mine = ++fetching;
      try { const s = await ask("/api/sequence/step", { step: name }); if (mine !== fetching) return; step = s; } catch (e) { if (mine !== fetching) return; if (open) pane.innerHTML = `<p class="hint x">${esc(e.message)}</p>`; return; }
      if (open) drawPane(); else draw();
    }

    // -------------------------------------------- one step
    const value = v => v === true ? `<span class="chip t1">TRUE</span>` : v === false ? `<span class="chip f1">FALSE</span>` : `<span class="chip">${esc(cut(typeof v === "number" ? v.toLocaleString(document.documentElement.lang, { maximumSignificantDigits: 7, useGrouping: false }) : String(v ?? "–"), 150, "12px " + FONT))}</span>`;
    const goal = w => w.to.map(x => x.title).join(` ${t.and} `) || q.end;
    function waitHtml(s, wide) {
      const on = live && live.active.find(a => a.step === s.name), many = s.ways.length > 2; let h = "";
      if (s.error) h += `<p class="hint x">${esc(s.error)}</p>`;
      if (!on) h += `<p class="hint">${esc(q.notActive)}</p>`;
      else { const u = live.usual[s.name], next = s.ways.map(w => holdText(holdsBack(w.look), t)).filter(Boolean);
        h += `<div class="note ${long(on) ? "warn" : "info"}"><b>${esc(next.length ? q.waitsFor + " " + (many ? q.several : next.join(` ${t.or} `)) : q.goesOn)}</b>` + (u !== undefined ? `<div>${esc(q.usual.replace("{u}", secs(u)).replace("{n}", secs(on.seconds)))}</div>` : "") + "</div>"; }
      for (const w of s.ways) {
        const back = holdsBack(w.look), done = w.look && w.look.result === true, call = back.some(x => x.unread && /\(/.test(x.text));
        const inner = (w.look && w.look.tree ? gatesHtml(w.look, t, wide) : `<p class="mono hint">${esc(w.condition)}</p>` + (w.look && w.look.error ? `<p class="hint">${esc(w.look.error)}</p>` : "")) + (call ? `<p class="hint">${esc(q.call)}</p>` : "") + (w.derived ? `<p class="hint">${esc(q.derived)} <span class="mono">${esc(w.text)}</span></p>` : "");
        const head = `${esc(q.next)} <b>${esc(goal(w))}</b>${w.jump ? ` (${esc(q.back)})` : ""} <span class="pill s-${done ? "ok" : "off"}">${esc(done ? q.met : q.notMet)}</span>`;
        h += many ? `<details class="sqway" data-id="${esc(w.id)}"><summary>${head}${back.length ? `<div class="hint">${esc(holdText(back, t))}</div>` : ""}</summary>${inner}</details>` : `<div class="sqway"><div>${head}</div>${inner}</div>`;
      }
      return h || `<p class="hint">${esc(q.noWay)}</p>`;
    }
    function codeHtml(s) {
      if (!s.codeOn) return `<p class="hint">${esc(q.codeOff)}</p>`;
      const vals = new Map(s.vars.map(v => [v.text.toLowerCase(), v])), kind = { entry: q.entry, action: q.action, exit: q.exit }, when = { entry: q.entryWhen, action: q.actionWhen, exit: q.exitWhen };
      const lines = l => l === null || l === undefined ? `<p class="hint">${esc(q.notText)}</p>` : `<div class="code"><table><tbody>` + l.map((x, i) => `<tr${x.mark ? ` class="mark"` : ""}><td class="no">${i + 1}</td><td class="src">${x.parts.map(([c, y]) => c ? `<span class="c-${esc(c)}">${esc(y)}</span>` : esc(y)).join("")}</td><td class="vals">${(x.vars || []).slice(0, 4).map(v => { const r = vals.get(v.toLowerCase()); return r ? `<span title="${esc(v)}">${value(r.value)}</span>` : ""; }).join("")}</td></tr>`).join("") + "</tbody></table></div>";
      let h = s.error ? `<p class="hint x">${esc(s.error)}</p>` : "";
      s.code.forEach(c => { const w = c.kind === "way" && s.ways.find(y => y.id === c.name); h += `<div class="ends sqpart"><b>${w ? esc(q.next) + " " + esc(goal(w)) + esc(q.when) : esc(kind[c.kind])}</b><span>${w ? "" : esc(when[c.kind])}</span></div>` + lines(c.lines); });
      if (!s.code.some(c => c.kind !== "way")) h = `<p class="hint">${esc(q.noCode)}</p>` + h;
      if (s.vars.length) h += `<div class="scroll"><table class="sqvars"><thead><tr><th scope="col">${esc(q.variable)}</th><th scope="col">${esc(q.meaning)}</th><th scope="col" style="text-align:right">${esc(t.value)}</th></tr></thead><tbody>` + s.vars.map(v => `<tr><td class="mono" title="${esc(v.path)}">${esc(v.text)}</td><td>${esc(v.comment || "")}</td><td class="v">${value(v.value)}</td></tr>`).join("") + "</tbody></table></div>";
      return h;
    }
    function runsHtml(name) {
      const r = (live && live.runs || []).filter(x => x.step === name), u = live && live.usual[name], max = Math.max(...r.map(x => x.seconds), .1);
      if (!r.length) return `<p class="hint">${esc(q.noRuns)}</p>`;
      return (u !== undefined ? `<p>${esc(q.usualIs)} <b>${esc(secs(u))}</b></p>` : "") + `<table><tbody>` + r.map(x => `<tr><td class="mono">${esc(x.at)}</td><td style="width:60%"><div class="meter" style="height:10px"><i style="width:${x.seconds / max * 100}%"></i></div></td><td class="v">${x.whole ? "" : "≥ "}${esc(secs(x.seconds))}</td></tr>`).join("") + `</tbody></table><p class="hint">${esc(q.runsNote)}</p>`;
    }
    let last = "";
    function drawPane() {
      if (!open || !step || step.name !== open) return;
      const h = tab === "wait" ? waitHtml(step, pane.clientWidth) : tab === "code" ? codeHtml(step) : runsHtml(open); if (h === last && pane.dataset.of === open + tab) return;
      const same = pane.dataset.of === open + tab, was = same ? [...pane.querySelectorAll("details[open]")].map(d => d.dataset.id) : [], left = same ? [...pane.querySelectorAll(".code")].map(c => c.scrollLeft) : [];
      last = h; pane.innerHTML = h; pane.dataset.of = open + tab;
      pane.querySelectorAll("details").forEach(d => { d.open = was.includes(d.dataset.id); }); pane.querySelectorAll(".code").forEach((c, i) => { c.scrollLeft = left[i] || 0; });
    }

    // -------------------------------------------- the chart now
    function draw() {
      if (!svg || !live) return;
      const a = live.active[0], stuck = a && live.active.some(long), chat = (pg.health() || {}).chat;
      $(".sqall").hidden = $(".sqone").hidden = !chat; $(".sqall").textContent = q.explainAll;
      pill.className = "pill s-" + (!a ? "off" : stuck ? "warn" : "info"); pill.textContent = a ? (stuck ? q.waitsSince : q.activeSince) + " " + (a.atLeast ? "≥ " : "") + secs(a.seconds) : live.error || live.source === "none" ? q.unknown : q.reading;
      const why = live.error ? t.lost + " " + live.error : live.unknown ? q.mismatch.replace("{s}", live.unknown) : live.source === "none" ? q.noFlag : ""; if (note.textContent !== why) note.textContent = why; note.hidden = !why;
      const passed = new Set(live.passed), taken = new Set(live.taken), now = new Map(live.active.map(x => [x.step, x]));
      if (compact) { compactNow(a, passed); return; }
      chartBox.querySelectorAll(".sqs").forEach(g => { const n = g.dataset.step, on = now.get(n), l = live.last[n];
        g.classList.toggle("on", !!on); g.classList.toggle("ok", !on && passed.has(n)); g.classList.toggle("long", !!on && long(on));
        g.querySelector(".time").textContent = on ? (on.atLeast ? "≥ " : "") + secs(on.seconds) : l === undefined ? "" : passed.has(n) ? secs(l) : q.last + " " + secs(l); });
      chartBox.querySelectorAll("[data-way]").forEach(g => g.classList.toggle("ok", taken.has(g.dataset.way)));
      if (a && a.step !== lead) { if (lead === null || Date.now() - moved > 15000) center(a.step); lead = a.step; }
    }
    function compactNow(a, passed) {
      const i = a ? svg.steps.findIndex(s => s.name === a.step) : -1, before = live.before, s = step && a && step.name === a.step ? step : null;
      const row = (cls, name, right) => `<button type="button" class="sqrow ${cls}" data-step="${esc(name)}"><span>${esc(titled(name))}</span><span>${esc(right)}</span></button>`;
      const next = s ? [...new Set(s.ways.flatMap(w => w.to.map(x => x.name)))] : [], back = s ? s.ways.map(w => holdText(holdsBack(w.look), t)).filter(Boolean) : [], u = a && live.usual[a.step];
      const h = (i >= 0 ? `<div class="sqbar" aria-hidden="true">${svg.steps.slice(0, 60).map(x => `<i class="${x.name === a.step ? "on" : passed.has(x.name) ? "ok" : ""}"></i>`).join("")}</div>` : "") +
        (before && a ? row("ok", before.step, secs(before.seconds)) : "") + (a ? row("on" + (long(a) ? " long" : ""), a.step, secs(a.seconds)) : `<p class="hint">${esc(q.noneActive)}</p>`) +
        (next.length === 1 ? row("", next[0], q.then) : next.length ? `<div class="hint sqmore">${esc(q.then)}: ${next.slice(0, 3).map(n => esc(titled(n))).join(` ${esc(t.or)} `)}${next.length > 3 ? " …" : ""}</div>` : "") +
        (back.length ? `<div class="note ${long(a) ? "warn" : "info"}"><b>${esc(q.waitsFor)} ${esc(back.length > 2 ? q.several : back.join(` ${t.or} `))}</b>${u !== undefined ? `<div>${esc(q.usual.replace("{u}", secs(u)).replace("{n}", secs(a.seconds)))}</div>` : ""}</div>` : "");
      if (h === drawn) return; const had = chartBox.contains(document.activeElement) ? document.activeElement.dataset.step : null; drawn = h; chartBox.innerHTML = h;
      chartBox.querySelectorAll(".sqrow").forEach(r => { r.onclick = () => choose(r.dataset.step); if (r.dataset.step === had) r.focus(); });
    }

    async function explain(button, text, about) {
      box.querySelectorAll(".sqall,.sqone").forEach(x => { x.disabled = true; }); answer.hidden = false; answer.innerHTML = `<b>${esc(text)}</b><p class="hint">${esc(t.thinking)}</p>`; answer.scrollIntoView({ block: "nearest" });
      try { await pg.ask(text, html => { answer.innerHTML = `<p><b>${esc(text)}</b></p>` + html; }, { ...args, ...about }); } catch (e) { answer.innerHTML = `<p><b>${esc(text)}</b></p><p class="x">${esc(e.message)}</p>`; }
      box.querySelectorAll(".sqall,.sqone").forEach(x => { x.disabled = false; });
    }
    $(".sqall").onclick = e => explain(e.target, q.askAll.replace("{c}", b.title || chain.pou), {});
    $(".sqone").onclick = e => { const n = open; if (n) explain(e.target, (live && live.active.some(x => x.step === n) ? q.askNow : q.askStep).replace("{s}", titled(n) + (titled(n) !== n ? ` (${n})` : "")), { step: n }); };

    pg.every(500, async () => {
      try {
        if (!chain) await load();
        live = await ask("/api/sequence/live", open ? { step: open } : {});
        if (file !== null && live.file !== file) { await load(); if (open && !svg.at.has(open)) choose(null); else if (open) choose(open); } file = live.file;
        draw(); if (open && tab !== "code") drawPane();
      } catch (e) { pill.className = "pill s-off"; pill.textContent = q.unknown; note.hidden = false; note.textContent = e.message; $(".sqall").hidden = !chain; $(".sqmode").hidden = !chain; return; }
      $(".sqmode").hidden = false;
    });
    pg.every(1000, detailNow);
  }

  /** The order of a finding: closed at first, with what it is for and a button that copies the text one sees. */
  const orderHtml = (f, t) => `<details class="ev order"><summary>${esc(t.orderShow)}</summary><p>${esc(t.orderHint)}</p><pre>${esc(f.order)}</pre><button class="btn" type="button" data-copy>${esc(t.copy)}</button></details>`;
  function copyButtons(box, t) {
    box.querySelectorAll("button[data-copy]").forEach(b => b.onclick = () => { b.textContent = copyText(b.parentElement.querySelector("pre").textContent) ? t.copied : t.notCopied; });
  }

  /** Copies a text, with its formatting when there is html. By the copy command of the browser: a frame in an HMI may not use navigator.clipboard. */
  function copyText(plain, html) {
    const had = document.activeElement, box = document.createElement("textarea"); let done = false;
    box.value = plain; box.readOnly = true; box.style.cssText = "position:fixed;top:0;left:-9999px;font-size:16px";
    const fill = e => { e.preventDefault(); e.clipboardData.setData("text/plain", plain); if (html) e.clipboardData.setData("text/html", html); done = true; };
    document.body.append(box); box.focus({ preventScroll:true }); box.select(); box.setSelectionRange(0, plain.length);
    document.addEventListener("copy", fill, { once:true });
    try { done = document.execCommand("copy") && done; } catch { done = false; }
    document.removeEventListener("copy", fill); box.remove(); if (had && had.focus) had.focus({ preventScroll:true });
    return done;
  }

  /** The text of an answer for other programs: without drawings, a link to a document of this page as its name. */
  function plainOf(text) {
    const box = el(md(String(text ?? "").replace(/```tcagent-diagram[\s\S]*?(```|$)/g, "")));
    box.querySelectorAll("a.doclink").forEach(a => a.replaceWith(a.textContent)); box.querySelectorAll(".mono").forEach(s => { const c = document.createElement("code"); c.textContent = s.textContent; s.replaceWith(c); });
    const html = box.innerHTML.replace(/ class="[^"]*"/g, "");
    box.querySelectorAll("li").forEach(li => li.prepend(li.parentElement.nodeName === "OL" ? [...li.parentElement.children].indexOf(li) + 1 + ". " : "- "));
    box.style.cssText = "position:fixed;top:0;left:-9999px;width:800px"; document.body.append(box); const plain = box.innerText.trim(); box.remove();      // innerText needs the layout for its line ends
    return { plain, html };
  }

  function advisorInto(box, r, t) {
    let h = r.now.length ? r.now.map(f => `<div class="find"><b class="x">●</b> ${esc(f.text)}${f.details.map(d => `<div class="hint mono">${esc(d)}</div>`).join("")}</div>`).join("") : `<p>${esc(t.nothingWrong)}</p>`;
    const open = r.open || [];
    if (open.length) h += `<h3 style="font-size:13px;margin:12px 0 4px">${esc(t.openFindings)}</h3>` + open.map((f, i) => `<div class="find"><b>${esc(f.finding)}</b><div class="hint">${esc([f.time, f.confidence].filter(Boolean).join(" · "))}</div>${f.order ? orderHtml(f, t) : ""}</div>`).join("");
    box.innerHTML = h;
    copyButtons(box, t);
  }

  function traceInto(box, t, labels, tx) {
    const pts = t.points, W = 900, on = t.channels.map(c => c.binary), bands = on.filter(Boolean).length, analog = on.length > bands, H = (analog ? 170 : 8) + bands * 26;
    let svg = "";
    if (pts.length > 1) { const t0 = pts[0][0], t1 = Math.max(pts[pts.length - 1][0], t0 + 1); let band = 0;
      t.channels.forEach((c, k) => { const row = pts.map(p => [p[0], p[k + 1] ?? null]);
        if (!on[k]) { const [lo, hi] = range([c.min, c.max].filter(v => typeof v === "number")); svg += poly(row, t0, t1, lo, hi, W, 160, color(k)); return; }
        const top = (analog ? 170 : 4) + band++ * 26, step = []; let p = null; for (const [x, v] of row) { if (p !== null && v !== p && v !== null) step.push([x, p]); step.push([x, v]); p = v; }
        svg += `<g transform="translate(0 ${top})">${poly(step, t0, t1, 0, 1, W, 24, color(k))}</g>`; }); }
    const n = v => typeof v === "number" ? esc(show(+v.toPrecision(6))) : "";
    box.innerHTML = `<svg class="plot" viewBox="0 0 ${W} ${H}" preserveAspectRatio="none" style="height:${H}px" role="img" aria-label="Trace">${svg}</svg><div class="scroll"><table style="margin-top:8px"><thead><tr><th scope="col">${esc(tx.signal)}</th><th scope="col">min</th><th scope="col">max</th><th scope="col">${esc(tx.edges)}</th></tr></thead><tbody>` +
      t.channels.map((c, k) => `<tr><td title="${esc(c.name)}"><b style="color:${color(k)}">■</b> ${esc(labels?.[k] ?? c.name)}</td><td>${n(c.min)}</td><td>${n(c.max)}</td><td>${c.binary ? "↑" + c.rising.length + " ↓" + c.falling.length : ""}</td></tr>`).join("") +
      `</tbody></table></div><p class="hint">${t.rows} ${esc(tx.samples)} · ${(t.durationMs / 1000).toFixed(1)} s · ${t.gaps} ${esc(tx.gaps)}${t.error ? " · " + esc(t.error) : ""}${t.done ? ` · <a href="/api/trace.csv?id=${encodeURIComponent(t.id)}">CSV</a>` : " · " + esc(tx.running)}</p>`;
  }

  // ---------------------------------------------------------------- a whole page
  /** Shows a page in box. ctx: {t: texts, api, health, ask, open, onLink}. Returns {close}. */
  function mount(box, page, params, ctx) {
    const values = new Map(), history = new Map(), timers = []; let closed = false, es = null;
    const key = s => s.toLowerCase(), wanted = new Map();
    const p = fill({ ...page, params: undefined }, params);
    const pg = {
      t: ctx.t, api: ctx.api, health: ctx.health, ask: ctx.ask, open: ctx.open, start: Date.now(), members: new Map(), over: new Set(), gone: () => closed,
      v: s => { if (!wanted.has(key(s))) wanted.set(key(s), s); return values.get(key(s)) || {}; },
      hist: (s, sec) => { const k = key(s), h = history.get(k) || { max: 0, rows: [] }; h.max = Math.max(h.max, sec); history.set(k, h); wanted.set(k, wanted.get(k) || s); return () => { const from = Date.now() - sec * 1000; const i = h.rows.findIndex(r => r[0] >= from); return i < 0 ? [] : h.rows.slice(Math.max(0, i - 1)); }; },
      every: (ms, f) => { let busy = false; const run = async () => { if (busy || closed || document.hidden) return; busy = true; try { await f(); } finally { busy = false; } }; run(); timers.push(setInterval(run, ms)); }
    };
    const root = el("", "pagebox"), note = el("", "note bad"), grid = el("", "grid top"); note.hidden = true; root.append(note, grid); box.replaceChildren(root);
    const all = bs => bs.flatMap(b => b.type === "tabs" ? b.tabs.flatMap(t => all(t.blocks)) : [b]);
    (async () => {
      for (const b of all(p.blocks)) if (b.type === "table" && b.symbol && !pg.members.has(b.symbol))
        try { const r = await ctx.api("/api/members?s=" + encodeURIComponent(b.symbol)); pg.members.set(b.symbol, { more: r.more, items: r.members.map(m => ({ symbol: m.path, path: m.path, label: m.name, comment: m.comment })) }); } catch (e) { pg.members.set(b.symbol, { error: e.message, items: [] }); }
      if (closed) return;
      const draws = build(p.blocks, grid, pg), draw = () => { const now = Date.now(); for (const d of draws) d(now); };
      draw();                                                    // asks for every symbol once, so wanted is complete
      const list = [...wanted.values()], cut = list.splice(ctx.maxSymbols || 60);
      cut.forEach(s => values.set(key(s), { error: ctx.t.tooMany }));
      const lost = m => { note.textContent = m; note.hidden = false; root.classList.add("stale"); };
      if (!list.length) return;
      // signals with a QR code are recorded all the time: the lines begin before the page was opened
      if (history.size) try { const old = await ctx.api("/api/history?s=" + encodeURIComponent(list.filter(s => history.has(key(s))).slice(0, 60).join(";"))), at = Date.now(); for (const [s, rows] of Object.entries(old)) { const h = history.get(key(s)); if (h && !h.rows.length) h.rows = rows.map(([t, v]) => [at + t, v]); } } catch { }
      if (closed) return; draw();
      es = new EventSource("/api/stream?ms=500&s=" + encodeURIComponent(list.join(";")));
      es.onmessage = m => { const d = JSON.parse(m.data), now = Date.now();
        if (d.error) { lost(ctx.t.lost + " " + d.error); gap(now); return; }
        note.hidden = true; root.classList.remove("stale");
        for (const v of d.values) { if (v.error === "not found in the PLC") v.error = ctx.t.notInPlc; values.set(key(v.path), v); const h = history.get(key(v.path)); if (!h) continue;
          h.rows.push([now, v.error ? null : v.value]); const from = now - h.max * 1000; let i = 0; while (i + 1 < h.rows.length && h.rows[i + 1][0] < from) i++; if (i) h.rows.splice(0, i); }
        if (!document.hidden) draw(); };
      es.onerror = () => { lost(ctx.t.serverLost); gap(Date.now()); };
      function gap(now) { for (const h of history.values()) if (h.rows.length && h.rows[h.rows.length - 1][1] !== null) h.rows.push([now, null]); }
    })();
    return { close() { closed = true; [...pg.over].forEach(f => f(true)); timers.forEach(clearInterval); if (es) es.close(); }, arrange: blocks => grid.children.length ? arrange(grid, blocks, p.blocks, ctx.t) : null };
  }

  return { mount, fill, md, docLink, esc, show, level, stateOf, conditionHtml, gatesHtml, splitter, advisorInto, copyButtons, copyText, plainOf, traceInto, types: Object.keys(kinds) };
})();
if (typeof module !== "undefined") module.exports = Blocks;
