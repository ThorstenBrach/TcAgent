/* The building blocks of the web Advisor's pages (#651). A page is data (src/DiagPages.cs checks it); this file turns it into
   HTML. Every text of a page or of the PLC goes through esc() or textContent, nothing of it runs. Nothing here writes: the
   only requests are live values, members of a structure, a condition, a trace and the look of the Advisor.
   SPDX-License-Identifier: MIT */
"use strict";
const Blocks = (() => {
  const esc = s => String(s ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
  const el = (html, cls) => { const d = document.createElement("div"); if (cls) d.className = cls; d.innerHTML = html ?? ""; return d; };
  const color = i => `var(--s${i % 8 + 1})`;
  const clock = t => new Date(t).toLocaleTimeString(document.documentElement.lang);
  const span = s => s < 60 ? Math.floor(s) + " s" : s < 3600 ? Math.floor(s / 60) + " min" + (s % 60 >= 1 ? " " + Math.floor(s % 60) + " s" : "") : Math.floor(s / 3600) + " h " + Math.floor(s % 3600 / 60) + " min";

  /** a small, safe markdown: paragraphs, headings, bullet lists, **bold**, `code`, a page of a reference document */
  const docLink = (id, page, name) => `<a class="doclink" href="/doc/${id}${+page ? "#page=" + +page : ""}" target="_blank" rel="noopener">${name}${+page ? ", " + (document.documentElement.lang === "de" ? "Seite " : "page ") + +page : ""}</a>`;
  function md(text) {
    const out = []; let list = null;
    const close = () => { if (list) { out.push(`<ul>${list.join("")}</ul>`); list = null; } };
    for (const raw of String(text ?? "").split("\n")) {
      const line = esc(raw).replace(/\*\*(.+?)\*\*/g, "<b>$1</b>").replace(/`([^`]+)`/g, '<span class="mono">$1</span>')
        .replace(/\[\[doc:([0-9a-f]{16}):(\d{1,5}):([^\]]*)\]\]/g, (m, id, page, name) => docLink(id, page, name));
      const li = /^\s*[-*]\s+(.*)/.exec(line), h = /^#{1,4}\s+(.*)/.exec(line);
      if (li) { (list ??= []).push(`<li>${li[1]}</li>`); continue; }
      close();
      if (h) out.push(`<h3>${h[1]}</h3>`); else if (line.trim()) out.push(`<p>${line}</p>`);
    }
    close();
    return out.join("");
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
        box.innerHTML = h;
      };
    },
    kpi(b, box, pg) {
      return () => { box.innerHTML = `<div class="kpis">` + b.items.map(d => { const r = pg.v(d.symbol), lv = level(scaled(r.value, d), d.limits);
        return `<div><div class="hint">${esc(d.label)}</div><div class="mid ${lv && lv !== "ok" ? "s-" + lv : ""}">${esc(show(r.value, d))}${unit(d)}</div>${problem(r)}${d.note ? `<div class="hint">${esc(d.note)}</div>` : ""}</div>`; }).join("") + "</div>"; };
    },
    lamp(b, box, pg) {
      return () => { box.innerHTML = `<div class="lamps">` + b.items.map(d => { const r = pg.v(d.symbol), s = stateOf(r.value, d.states), none = r.error || r.value === undefined;
        return `<div title="${esc(r.error || d.symbol)}"><span class="led ${none ? "l-none" : "l-" + s.state}" aria-hidden="true"></span><span style="flex:1">${esc(d.label)}</span><b class="s-${none ? "off" : s.state}" style="font-size:12px">${esc(r.error ? pg.t.unreadable : s.text)}</b></div>`; }).join("") + "</div>"; };
    },
    bits(b, box, pg) {
      const n = b.count ?? 16, names = new Map((b.bits || []).map(x => [x.bit, x]));
      return () => { const r = pg.v(b.symbol), v = num(r.value), on = [];
        let h = "";
        for (let i = n - 1; i >= 0; i--) { const set = v !== null && Math.floor((v < 0 ? v + 4294967296 : v) / 2 ** i) % 2 === 1, d = names.get(i); if (set) on.push([i, d]);
          h += `<div class="${set ? "on l-" + (d?.state || "info") : ""}" title="${esc(i + (d ? ": " + d.text : ""))}">${i}</div>`; }
        box.innerHTML = `<div class="bits">${h}</div>${problem(r)}<div class="hint" style="margin-top:8px">` + (v === null ? "–" : on.length ? on.reverse().map(([i, d]) => `<b class="s-${d?.state || "info"}">${esc(d?.text || "Bit " + i)}</b>`).join(" · ") : esc(pg.t.noBit)) + "</div>"; };
    },
    gauge(b, box, pg) {
      return () => { const r = pg.v(b.symbol), x = scaled(r.value, b), lv = level(x, b.limits), c = lv === "alarm" ? "var(--bad)" : lv === "warn" ? "var(--warn)" : "var(--s1)";
        const f = q => Math.min(1, Math.max(0, (q - b.min) / (b.max - b.min))), limits = Object.entries(b.limits || {});
        if (b.style === "linear") { box.innerHTML = `<div class="mid">${esc(show(r.value, b))}${unit(b)}</div><div class="meter">${x === null ? "" : `<i style="width:${f(x) * 100}%;background:${c}"></i>`}${limits.map(([k, v]) => `<b class="${k.length === 4 ? "crit" : ""}" style="left:${f(v) * 100}%" title="${esc(pg.t["lim_" + k])} ${show(v)}"></b>`).join("")}</div><div class="ends"><span>${show(b.min)}</span><span>${show(b.max)}</span></div>` + problem(r); return; }
        const at = (q, rad) => { const a = Math.PI * (1 - f(q)); return (90 + rad * Math.cos(a)).toFixed(1) + " " + (88 - rad * Math.sin(a)).toFixed(1); };
        box.innerHTML = `<svg viewBox="0 0 180 108" style="width:100%;max-width:240px;display:block;margin:0 auto" role="img" aria-label="${esc(show(r.value, b) + " " + (b.unit || ""))}"><path d="M 20 88 A 70 70 0 0 1 160 88" fill="none" stroke="var(--soft)" stroke-width="14"/>` +
          (x === null || f(x) === 0 ? "" : `<path d="M 20 88 A 70 70 0 0 1 ${at(x, 70)}" fill="none" stroke="${c}" stroke-width="14"/>`) +
          limits.map(([k, v]) => `<path d="M ${at(v, 61)} L ${at(v, 79)}" stroke="${k.length === 4 ? "var(--bad)" : "var(--mut)"}" stroke-width="2"/>`).join("") +
          `<text x="90" y="80" text-anchor="middle" font-size="22" font-weight="600" fill="var(--ink)">${esc(show(r.value, b))}</text><text x="90" y="97" text-anchor="middle" font-size="11" fill="var(--mut)">${esc(b.unit || "")}</text><text x="20" y="106" text-anchor="middle" font-size="10" fill="var(--mut)">${show(b.min)}</text><text x="160" y="106" text-anchor="middle" font-size="10" fill="var(--mut)">${show(b.max)}</text></svg>` + problem(r); };
    },
    progress(b, box, pg) {
      const lo = b.min ?? 0, hi = b.max ?? 100;
      return () => { const r = pg.v(b.symbol), x = scaled(r.value, b), p = x === null ? 0 : Math.min(100, Math.max(0, (x - lo) / (hi - lo) * 100));
        box.innerHTML = `<div class="mid">${esc(show(r.value, b))}${unit(b)}</div><div class="meter"><i style="width:${p}%"></i></div>${b.note ? `<div class="hint">${esc(b.note)}</div>` : ""}` + problem(r); };
    },
    trend(b, box, pg) {
      const sec = b.seconds ?? 60, hist = b.items.map(d => pg.hist(d.symbol, sec));
      return now => {
        const series = b.items.map((d, i) => hist[i]().map(([t, v]) => [t, scaled(v, d)])), vals = series.flat().map(p => p[1]).filter(v => v !== null);
        const [a, z] = range(vals), lo = b.min ?? a, hi = Math.max(b.max ?? z, lo + 1e-9);
        box.innerHTML = `<div class="plotbox"><svg class="plot" viewBox="0 0 600 160" preserveAspectRatio="none" style="height:160px" role="img" aria-label="${esc(b.title || b.items.map(d => d.label).join(", "))}">` +
          [40, 80, 120].map(y => `<line x1="0" x2="600" y1="${y}" y2="${y}" stroke="var(--soft)" vector-effect="non-scaling-stroke"/>`).join("") + series.map((p, i) => poly(p, now - sec * 1000, now, lo, hi, 600, 160, color(i))).join("") +
          `</svg><span style="top:3px">${esc(show(+hi.toPrecision(4)))}</span><span style="bottom:3px">${esc(show(+lo.toPrecision(4)))}</span></div><div class="legend">` +
          b.items.map((d, i) => { const r = pg.v(d.symbol); return `<span title="${esc(r.error || d.symbol)}"><b style="color:${color(i)}">■</b> ${esc(d.label)} ${r.error ? `<span class="x">${esc(pg.t.unreadable)}</span>` : esc(show(r.value, d)) + " " + esc(d.unit || "")}</span>`; }).join("") +
          `<span style="flex:1"></span><span>${esc(pg.t.last)} ${span(sec)}</span></div>`;
      };
    },
    timeline(b, box, pg) {
      const sec = b.seconds ?? 60, hist = pg.hist(b.symbol, sec), palette = new Map(b.states.map((s, i) => [s.text, s.state === "alarm" ? "var(--bad)" : s.state === "warn" ? "var(--warn)" : s.state === "off" ? "var(--mut)" : color(i)]));
      return now => {
        const r = pg.v(b.symbol), runs = [];
        for (const [t, v] of hist()) { const s = v === null ? null : stateOf(v, b.states).text, l = runs[runs.length - 1]; if (l && l.s === s) continue; if (l) l.to = t; runs.push({ s, from: t }); }
        const t0 = now - sec * 1000, last = runs[runs.length - 1]; if (last) last.to = now;
        const pct = (x, y) => Math.max(0, (y - Math.max(x, t0)) / (sec * 10));
        box.innerHTML = `<div class="strip">` + (runs.length ? `<div style="width:${pct(t0, runs[0].from)}%"></div>` : "") + runs.map(x => { const w = pct(x.from, x.to); return `<div style="width:${w}%;background:${x.s === null ? "none" : palette.get(x.s) || "var(--s8)"}" title="${esc(x.s ?? pg.t.unreadable)}">${w > 12 ? esc(x.s) : ""}</div>`; }).join("") + "</div>" + problem(r) +
          `<div class="legend">` + b.states.map(s => `<span><b style="color:${palette.get(s.text)}">■</b> ${esc(s.text)}</span>`).join("") + "</div>" +
          (last && last.s !== null ? `<div style="font-size:13px;margin-top:6px"><b>${esc(last.s)}</b> ${esc(pg.t.since)} ${span((now - last.from) / 1000)}${runs.length === 1 && last.from <= pg.start + 1500 ? " +" : ""}</div>` : "");
      };
    },
    chart(b, box, pg) {
      return () => {
        const rows = b.items.map((d, i) => ({ d, r: pg.v(d.symbol), x: scaled(pg.v(d.symbol).value, b), c: color(i) })), max = Math.max(0, ...rows.map(q => q.x ?? 0)), sum = rows.reduce((a, q) => a + Math.max(0, q.x ?? 0), 0);
        const text = q => q.r.error ? `<span class="x">${esc(pg.t.unreadable)}</span>` : `${esc(show(q.r.value, b))} ${esc(b.unit || "")}`;
        if (b.style !== "pie") { box.innerHTML = `<div class="bars">` + rows.map(q => `<div>${esc(q.d.label)} <span class="hint">${text(q)}</span><div class="meter" style="height:10px"><i style="width:${max > 0 ? Math.max(0, q.x ?? 0) / max * 100 : 0}%;background:${q.c}"></i></div></div>`).join("") + "</div>"; return; }
        let off = 25;
        box.innerHTML = `<div class="dev"><svg viewBox="0 0 42 42" style="width:120px;height:120px" aria-hidden="true"><circle cx="21" cy="21" r="15.915" fill="none" stroke="var(--soft)" stroke-width="6"/>` + rows.map(q => { const p = sum > 0 ? Math.max(0, q.x ?? 0) / sum * 100 : 0, s = `<circle cx="21" cy="21" r="15.915" fill="none" stroke="${q.c}" stroke-width="6" stroke-dasharray="${p} ${100 - p}" stroke-dashoffset="${off}"/>`; off = (off - p + 100) % 100; return p ? s : ""; }).join("") + `</svg><div style="font-size:13px">` +
          rows.map(q => `<div><b style="color:${q.c}">■</b> ${esc(q.d.label)} <span class="hint">${text(q)}</span></div>`).join("") + "</div></div>";
      };
    },
    table(b, box, pg) {
      const items = b.items || (pg.members.get(b.symbol) || {}).items || [], info = pg.members.get(b.symbol) || {};
      return () => { box.innerHTML = info.error ? `<div class="hint x">${esc(info.error)}</div>` : `<div class="scroll"><table><thead><tr><th scope="col">${esc(pg.t.signal)}</th><th scope="col" style="text-align:right">${esc(pg.t.value)}</th></tr></thead><tbody>` + items.map(d => { const r = pg.v(d.symbol);
        return `<tr><td title="${esc(d.symbol)}">${d.path ? `<span class="mono">${esc(d.label)}</span>` : esc(d.label)}${d.comment ? `<div class="hint">${esc(d.comment)}</div>` : ""}</td><td class="v">${r.error ? `<span class="x" title="${esc(r.error)}">${esc(pg.t.unreadable)}</span>` : esc(show(r.value, d)) + " " + esc(d.unit || "")}</td></tr>`; }).join("") + "</tbody></table></div>" + (info.more ? `<div class="hint">${esc(pg.t.more)}</div>` : ""); };
    },
    events(b, box, pg) {
      const list = []; let filter = "all", drawn = "";
      const before = new Map();
      const bar = el("", "examples"), body = el(""); bar.style.marginBottom = "8px"; box.append(bar, body);
      const draw = () => { const l = list.filter(e => filter === "all" || filter === "active" && !e.to || e.cls === filter), key = filter + JSON.stringify(l) + pg.t.signal; if (key === drawn) return; drawn = key;
        bar.innerHTML = ""; [["all", pg.t.evAll], ["active", pg.t.evActive], ["error", pg.t.evErrors], ["warning", pg.t.evWarnings]].forEach(([k, t]) => { const x = document.createElement("button"); x.type = "button"; x.className = "chipbtn"; x.textContent = t; x.setAttribute("aria-pressed", filter === k); x.onclick = () => { filter = k; draw(); }; bar.append(x); });
        body.innerHTML = l.length ? `<div class="scroll"><table><thead><tr><th scope="col">${esc(pg.t.came)}</th><th scope="col">${esc(pg.t.message)}</th><th scope="col">${esc(pg.t.gone)}</th></tr></thead><tbody>` + l.map(e => `<tr><td class="mono">${e.old ? "≤ " : ""}${clock(e.from)}</td><td><span class="pill s-${e.cls === "error" ? "alarm" : e.cls === "warning" ? "warn" : "info"}" style="margin:0 6px 0 0">${esc(pg.t["ev_" + e.cls])}</span>${esc(e.text)}</td><td class="mono">${e.to ? clock(e.to) : `<b>${esc(pg.t.active)}</b>`}</td></tr>`).join("") + "</tbody></table></div>" : `<p class="hint">${esc(pg.t.noEvents)}</p>`; };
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
        box.innerHTML = `<div class="dev">` + (b.state || b.sub ? `<div style="flex:1 1 130px">${b.state ? `<span class="pill s-${r.error ? "off" : s.state}" style="margin:0">${esc(r.error ? pg.t.unreadable : s.text)}</span>` : ""}${b.sub ? `<div class="hint">${esc(b.sub)}</div>` : ""}</div>` : "") +
          (b.items || []).map(d => { const q = pg.v(d.symbol); return `<div title="${esc(q.error || d.symbol)}"><div class="hint">${esc(d.label)}</div><div class="mid">${q.error ? `<small class="x">${esc(pg.t.unreadable)}</small>` : esc(show(q.value, d)) + unit(d)}</div></div>`; }).join("") + "</div>"; };
    },
    plc(b, box, pg) {
      const t = (b.port ? b.port + ":" : "") + `TwinCAT_SystemInfoVarList._TaskInfo[${b.task ?? 1}].`; const ms = { factor: 0.0001, decimals: 3 };
      return () => { const h = pg.health() || {}, state = b.port ? ((h.plcs || []).find(p => p.port === b.port) || {}).state : h.plc, row = (a, v) => `<tr><th scope="row">${esc(a)}</th><td class="v">${v}</td></tr>`, st = s => `<b class="s-${s === "Run" ? "ok" : "alarm"}">${esc(s ?? "–")}</b>`;
        box.innerHTML = `<table><tbody>` + row("Runtime", st(h.runtime)) + row(pg.t.plc, st(state)) + row(`${pg.t.cycle} (Task ${b.task ?? 1})`, esc(show(pg.v(t + "CycleTime").value, { factor: 0.0001 })) + " ms") + row(pg.t.exec, esc(show(pg.v(t + "LastExecTime").value, ms)) + " ms") + "</tbody></table>" + problem(pg.v(t + "CycleTime")); };
    },
    text(b, box) { box.className = "md"; box.innerHTML = md(b.text); },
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
      const draw = r => { body.innerHTML = list ? conditionHtml(r, pg.t) : gatesHtml(r, pg.t, body.clientWidth, b.labels); };
      pg.every(3000, async () => { try { draw(await pg.api("/api/condition", { text: b.condition, pou: b.pou, method: b.method, instance: b.instance, port: b.port })); } catch (e) { body.innerHTML = `<p class="hint x">${esc(e.message)}</p>`; } });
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

  function build(blocks, grid, pg) {
    const draws = [];
    for (const b of blocks) {
      const sec = document.createElement("section"); sec.className = "b card" + (b.type === "section" ? " sec" : ""); sec.style.setProperty("--w", b.type === "section" ? 12 : b.w ?? (b.type === "tabs" ? 12 : 4));
      if (b.title) { const h = document.createElement("h3"); h.textContent = b.title; sec.append(h); }
      const box = el(""); sec.append(box); grid.append(sec);
      const d = kinds[b.type]?.(b, box, pg); if (d) draws.push(d);
    }
    return draws;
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

  /** The order of a finding: closed at first, with what it is for and a button that copies the text one sees. */
  const orderHtml = (f, t) => `<details class="ev order"><summary>${esc(t.orderShow)}</summary><p>${esc(t.orderHint)}</p><pre>${esc(f.order)}</pre><button class="btn" type="button" data-copy>${esc(t.copy)}</button></details>`;
  function copyButtons(box, t) {
    box.querySelectorAll("button[data-copy]").forEach(b => b.onclick = async () => { try { await navigator.clipboard.writeText(b.parentElement.querySelector("pre").textContent); b.textContent = t.copied; } catch { b.textContent = t.notCopied; } });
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
      t: ctx.t, api: ctx.api, health: ctx.health, ask: ctx.ask, open: ctx.open, start: Date.now(), members: new Map(), gone: () => closed,
      v: s => { if (!wanted.has(key(s))) wanted.set(key(s), s); return values.get(key(s)) || {}; },
      hist: (s, sec) => { const k = key(s), h = history.get(k) || { max: 0, rows: [] }; h.max = Math.max(h.max, sec); history.set(k, h); wanted.set(k, wanted.get(k) || s); return () => { const from = Date.now() - sec * 1000; const i = h.rows.findIndex(r => r[0] >= from); return i < 0 ? [] : h.rows.slice(Math.max(0, i - 1)); }; },
      every: (ms, f) => { let busy = false; const run = async () => { if (busy || closed || document.hidden) return; busy = true; try { await f(); } finally { busy = false; } }; run(); timers.push(setInterval(run, ms)); }
    };
    const root = el("", "pagebox"), note = el("", "note bad"), grid = el("", "grid"); note.hidden = true; root.append(note, grid); box.replaceChildren(root);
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
    return { close() { closed = true; timers.forEach(clearInterval); if (es) es.close(); } };
  }

  return { mount, fill, md, docLink, esc, show, level, stateOf, conditionHtml, gatesHtml, advisorInto, copyButtons, traceInto, types: Object.keys(kinds) };
})();
if (typeof module !== "undefined") module.exports = Blocks;
