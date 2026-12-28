/* The QR codes of the I/Os (TcAgent-internal#652): /io = the list on the PC with the stickers, /s/S12 = what a scanned code
   shows (scan.js), /signal?key=.. = the same from the list, without a code, /print/stickers = the sheet for the printer. A code holds only
   an ID; what it belongs to is in the project (DiagIo.cs). A person never needs the ID: signals and terminals are shown by their
   reference designation, as in the electrical drawing. "@key" stands for a signal opened without a code.
   Uses $, L, api, go, context and store of app.js. SPDX-License-Identifier: MIT */
"use strict";
const Io = (() => {
  const esc = Blocks.esc, MAX = 8;
  const fill = (t, o) => t.replace(/\{([a-z]+)\}/g, (m, k) => o[k] ?? m);
  // ---- what a signal or terminal is called: the text of a person, else the designation, else the comment, else the variable
  const last = c => (c.symbol || c.channel || c.name || "").split(".").pop();
  const own = (text, ...auto) => text && !auto.includes(text) ? text : "";
  const nameOf = c => own(c.label ? c.label.text : c.text, c.comment, last(c)) || c.tag || c.comment || last(c);
  const plainOf = t => t.name + (t.product && !t.name.includes(t.product.split(" ")[0]) ? " " + t.product : "");
  const nameOfT = t => own(t.label ? t.label.text : t.text, plainOf(t)) || t.tag || plainOf(t);
  const wrap = s => esc(s).replace(/([-+=:])/g, "<wbr>$1").replace(/([_.])/g, "$1<wbr>");      // a long designation breaks at its parts

  // ---------------------------------------------------------------- the formats of the stickers (mm, text in pt)
  const lines = (a, b) => [{ text: "{name}", size: a, bold: true }, { text: "{comment}", size: b, bold: false }, { text: "{variable}", size: b, bold: false }];
  const a4 = (columns, rows, width, height, left, top, gapX) => ({ name: "", pageWidth: 210, pageHeight: 297, columns, rows, width, height, left, top, gapX, gapY: 0, qrSize: 0, copies: 1, invert: false, qr: "left", lines: height > 30 ? lines(11, 8) : lines(8, 6) });
  const roll = (name, width, height, a, b) => ({ name, pageWidth: width, pageHeight: height, columns: 1, rows: 1, width, height, left: 0, top: 0, gapX: 0, gapY: 0, qrSize: 0, copies: 1, invert: false, qr: "left", lines: lines(a, b) });
  const BUILTIN = {
    "21": a4(3, 7, 63.5, 38.1, 7.25, 15.15, 2.5), "24": a4(3, 8, 70, 37, 0, .5, 0), "40": a4(4, 10, 48.5, 25.4, 8, 21.5, 0), "65": a4(5, 13, 38.1, 21.2, 4.75, 10.7, 2.5),
    "dymo57": roll("DYMO 11354", 57, 32, 10, 7), "dymo89": roll("DYMO 99012", 89, 36, 14, 9), "niimbot50": roll("NIIMBOT", 50, 30, 9, 6.5), "niimbot40": roll("NIIMBOT", 40, 30, 7.5, 6), "brother62": roll("Brother DK-11209", 62, 29, 11, 8), "brother54": roll("Brother DK-11204", 54, 17, 9, 6.5),
    // folded around the cable: the middle stays free, both sides show the same
    "flag": { ...roll("", 62, 29, 7, 6), columns: 2, width: 27, gapX: 8, copies: 2, qr: "top", lines: [{ text: "{name}", size: 7, bold: true }] }
  };
  const say = n => n.toLocaleString(langNow()), size = f => `${say(f.width)} × ${say(f.height)} mm`;
  const titleOf = (k, f) => k === "flag" ? `${L.ioFlag} (${say(f.pageWidth)} × ${say(f.pageHeight)} mm)` : k.startsWith("=") ? f.name : f.name ? `${f.name} (${size(f)})` : `A4: ${f.columns} × ${f.rows} (${size(f)})`;
  const formats = own => ({ ...BUILTIN, ...Object.fromEntries(own.map(f => ["=" + f.name, f])) });
  const pageOf = f => Math.max(1, f.columns * f.rows);

  const MM = 25.4 / 72;                                          // a point in mm
  let pen = null; const penFont = l => `${l.bold ? "700 " : ""}100px Arial, Helvetica, sans-serif`;
  const widthOf = (text, l) => { pen ||= document.createElement("canvas").getContext("2d"); pen.font = penFont(l); return pen.measureText(text).width / 100 * l.size * MM; };
  /** Breaks at spaces and at the parts of a designation, only a part that is too long is cut. */
  function broken(l, w) {
    const out = []; let row = "";
    for (let part of l.text.split(/(?<=[ _.])|(?=[-+=:])|(?<=[a-z0-9])(?=[A-Z][a-z])/)) {
      if (row && widthOf((row + part).trimEnd(), l) > w) { out.push(row); row = ""; }
      while (part.length > 1 && widthOf(part.trimEnd(), l) > w) { let k = part.length - 1; while (k > 1 && widthOf(part.slice(0, k), l) > w) k--; out.push(part.slice(0, k)); part = part.slice(k); }
      row += part;
    }
    return [...out, row].map(x => x.trim()).filter(Boolean);
  }

  /** One sticker as it is printed, drawn or cut by a laser: all in mm, only what is black.
      i: {name, designation, comment, variable, terminal, channel, id}, code: what the QR code holds. */
  function sticker(i, holds, f) {
    const pad = Math.min(1.5, f.height * .06, f.width * .06), w = f.width - 2 * pad, h = f.height - 2 * pad, top = f.qr === "top", seen = new Set();
    const wanted = f.lines.map(l => ({ ...l, text: fill(l.text, i).trim() })).filter(l => { const x = l.text.toLowerCase(); return x && ![...seen].some(y => y.includes(x)) && seen.add(x); });
    const q = Math.min(f.qrSize || (top ? Math.min(w, wanted.length ? h * .68 : h) : Math.min(h, wanted.length ? w * .6 : w)), w, h), code = Qr.outline(holds, f.invert);
    const tw = top ? w : w - q - 1, th = top ? h - q : h, rows = wanted.flatMap(l => broken(l, tw).map(text => ({ text, size: l.size, bold: l.bold, high: l.size * MM * 1.15 })));
    let high = rows.reduce((a, r) => a + r.high, 0), over = tw < 4 && rows.length > 0; while (rows.length && high > th + .01) { high -= rows.pop().high; over = true; }
    const x = f.qr === "right" ? pad : top ? f.width / 2 : pad + q + 1; let y = top ? pad + q : pad + (h - high) / 2;
    const texts = rows.map(r => { const t = { ...r, x, y: y + r.size * MM * .92 }; y += r.high; return t; });
    return { w: f.width, h: f.height, qr: q, x: top ? (f.width - q) / 2 : f.qr === "right" ? f.width - pad - q : pad, y: top ? pad : (f.height - q) / 2, scale: q / code.size, path: code.path, texts, mid: top, over, name: i.name };
  }
  const mm = n => +n.toFixed(3);
  const svgOf = s => `<svg xmlns="http://www.w3.org/2000/svg" width="${s.w}mm" height="${s.h}mm" viewBox="0 0 ${s.w} ${s.h}"><title>${esc(s.name)}</title><path transform="translate(${mm(s.x)} ${mm(s.y)}) scale(${+s.scale.toFixed(5)})" fill="#000" fill-rule="evenodd" d="${s.path}"/>` +
    s.texts.map(t => `<text x="${mm(t.x)}" y="${mm(t.y)}" font-family="Arial, Helvetica, sans-serif" font-size="${mm(t.size * MM)}"${t.bold ? ' font-weight="700"' : ""}${s.mid ? ' text-anchor="middle"' : ""}>${esc(t.text)}</text>`).join("") + "</svg>";
  /** 300 dpi, for the apps that take pictures only */
  function pngOf(s) {
    const c = document.createElement("canvas"), k = 300 / 25.4; c.width = Math.round(s.w * k); c.height = Math.round(s.h * k); const g = c.getContext("2d"); g.fillStyle = "#fff"; g.fillRect(0, 0, c.width, c.height); g.fillStyle = "#000";
    // whole dots for each module, so that no edge is grey
    const dot = Math.max(1, Math.floor(s.scale * k)), rest = (s.scale * k - dot) * s.qr / s.scale / 2; g.setTransform(dot, 0, 0, dot, Math.round(s.x * k + rest), Math.round(s.y * k + rest)); g.fill(new Path2D(s.path), "evenodd");
    g.textAlign = s.mid ? "center" : "left"; for (const t of s.texts) { const z = t.size * MM * k / 100; g.setTransform(z, 0, 0, z, t.x * k, t.y * k); g.font = penFont(t); g.fillText(t.text, 0, 0); }
    return new Promise(r => c.toBlob(async b => r(new Uint8Array(await b.arrayBuffer())), "image/png"));
  }

  /** A ZIP file without compression. files: [name, bytes or text] */
  function zip(files) {
    const table = Array.from({ length: 256 }, (x, n) => { for (let k = 0; k < 8; k++) n = n & 1 ? 0xedb88320 ^ n >>> 1 : n >>> 1; return n >>> 0; }), utf = new TextEncoder(), parts = [], ends = []; let at = 0;
    const d = new Date(), time = d.getHours() << 11 | d.getMinutes() << 5 | d.getSeconds() >> 1, date = d.getFullYear() - 1980 << 9 | d.getMonth() + 1 << 5 | d.getDate();
    const head = (sig, nums) => { const v = new DataView(new ArrayBuffer(4 + nums.reduce((a, [, n]) => a + n, 0))); v.setUint32(0, sig, true); let o = 4; for (const [x, n] of nums) { n === 2 ? v.setUint16(o, x, true) : v.setUint32(o, x, true); o += n; } return new Uint8Array(v.buffer); };
    for (const [name, data] of files) {
      const n = utf.encode(name), b = typeof data === "string" ? utf.encode(data) : data; let crc = 0xffffffff; for (const x of b) crc = table[(crc ^ x) & 255] ^ crc >>> 8; crc = (crc ^ 0xffffffff) >>> 0;
      const same = [[20, 2], [0x800, 2], [0, 2], [time, 2], [date, 2], [crc, 4], [b.length, 4], [b.length, 4], [n.length, 2], [0, 2]];
      parts.push(head(0x04034b50, same), n, b); ends.push(head(0x02014b50, [[20, 2], ...same, [0, 2], [0, 2], [0, 2], [0, 4], [at, 4]]), n); at += 30 + n.length + b.length;
    }
    const size = ends.reduce((a, x) => a + x.length, 0); return new Blob([...parts, ...ends, head(0x06054b50, [[0, 2], [0, 2], [files.length, 2], [files.length, 2], [size, 4], [at, 4], [0, 2]])], { type: "application/zip" });
  }
  /** Everything another program can take: a table for label software, each label as a drawing (SVG) and as a picture (PNG). */
  async function pack(ids, f) {
    const r = await api("/api/signals?ids=" + ids.join(","));
    const x = await fetch("/stickers.xlsx?ids=" + ids.join(",")); if (!x.ok) throw new Error("stickers.xlsx: " + x.status);
    const files = [["labels.xlsx", new Uint8Array(await x.arrayBuffer())]], cell = v => /[",\r\n]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v, csv = [["Text", "Designation", "Comment", "Variable", "Terminal", "Channel", "ID", "QR code", "File"]];
    for (const [n, i] of r.items.entries()) {
      const w = wordsOf(i), file = `${String(n + 1).padStart(4, "0")} ${w.name.replace(/[\x00-\x1f<>:"/\\|?*]/g, "_").replace(/[. ]+$/, "")}`, s = sticker(w, codeOf(r.plant, i.id), f);
      files.push([`svg/${file}.svg`, svgOf(s)], [`png/${file}.png`, await pngOf(s)]); csv.push([w.name, w.designation, w.comment, i.symbol || "", w.terminal, w.channel, i.id, codeOf(r.plant, i.id), file]);
    }
    files.splice(1, 0, ["labels.csv", "\ufeff" + csv.map(l => l.map(cell).join(",")).join("\r\n") + "\r\n"]); return zip(files);
  }
  const codeOf = (plant, id) => `TCA:${plant}:${id}`;
  const wordsOf = i => ({ name: i.signals ? nameOfT(i) : nameOf(i), designation: i.tag || "", comment: i.signals ? i.product || "" : i.comment || "", variable: i.symbol ? last(i) : "", terminal: i.terminalName || "", channel: i.channel || "", id: i.id });

  // ---------------------------------------------------------------- the list
  let list = null, moving = null; const picked = new Map();        // key -> the text for the sticker

  async function show() {
    const box = $("iobox"); box.onclick = clicked; box.oninput = typed; box.onchange = typed;
    if (!list) box.innerHTML = `<p class="hint">${esc(L.loading)}</p>`;
    try { list = await api("/api/io"); } catch (e) { box.innerHTML = `<p class="note bad">${esc(e.message)}</p>`; return; }
    draw(); pick();
  }

  // ---- a whole bus at once: its signals and its terminals; ?pick=Device 1 (EtherCAT)^Term 1 comes from the menu of the I/O tree in the IDE
  const signalsOf = ts => ts.flatMap(t => t.channels.filter(c => c.symbol).map(c => [c.key, nameOf(c)])), terminalsOf = ts => ts.filter(t => t.channels.some(c => c.symbol)).map(t => [t.key, nameOfT(t)]);
  const put = (rows, on) => rows.forEach(([k, t]) => { if (!on) picked.delete(k); else if (!picked.has(k)) picked.set(k, t.slice(0, 60)); });
  const allIn = rows => rows.length > 0 && rows.every(([k]) => picked.has(k));
  const rowsOf = b => { const d = list.devices[b.dataset.dev], ts = b.dataset.term === undefined ? d.terminals : [d.terminals[b.dataset.term]]; return b.dataset.all === "t" ? terminalsOf(ts) : signalsOf(ts); };
  function pick() {
    const q = new URLSearchParams(location.search), want = q.getAll("pick"); if (!want.length) return;
    q.delete("pick"); history.replaceState(null, "", "/io" + (q.size ? "?" + q : ""));
    const ts = list.devices.flatMap(d => d.terminals).filter(t => want.some(p => t.path === p || t.path.startsWith(p + "^"))), all = [...terminalsOf(ts), ...signalsOf(ts)];
    if (!list.edit) return; put(all, true); tree();
    $("iosay").textContent = all.length ? fill(L.ioPicked, { p: want.map(w => w.split("^").pop()).join(", "), s: signalsOf(ts).length, t: terminalsOf(ts).length }) : fill(L.ioPickedNone, { p: want.map(w => w.split("^").pop()).join(", ") });
  }

  function draw() {
    const q = $("ioq") ? $("ioq").value : "", all = $("ioall") ? $("ioall").checked : false, sheets = formats(list.formats), kept1 = store.get("tcagent-sheet", "21"), sheet = sheets[kept1] ? kept1 : "21", n = list.devices.reduce((a, d) => a + d.terminals.length, 0);
    const notes = [];
    if (list.formatsWhy) notes.push(["warn", esc(list.formatsWhy)]);
    list.problems.forEach(p => notes.push(["warn", esc(p)]));
    if (!n) notes.push(["warn", esc(L.ioNone)]);
    const lost = list.changed.filter(c => c.state === "lost"), found = list.changed.filter(c => c.state !== "lost");
    $("iobox").innerHTML = `<div class="pane">${notes.map(([c, t]) => `<div class="note ${c}">${t}</div>`).join("")}` +
      (lost.length ? `<div class="note bad"><b>${esc(L.ioLost)}</b>${lost.map(c => `<div class="iorow"><span class="iotext"><b>${esc(c.text || c.was)}</b><br><small>${esc(c.id)} · ${esc(L.ioWas)} ${esc([c.was, c.wasAt].filter((x, i, a) => x && a.indexOf(x) === i).join(" · "))}</small></span>` +
        (list.edit ? moving === c.id ? `<button class="btn" type="button" data-stop="1">${esc(L.cancel)}</button>` : `<button class="btn" type="button" data-move="${c.id}">${esc(L.ioAssign)}</button>` : "") + "</div>").join("")}</div>` : "") +
      (moving ? `<div class="note info" id="iomoving">${esc(fill(L.ioChoose, { id: (list.changed.find(c => c.id === moving) || {}).text || moving }))}</div>` : "") +
      (found.length ? `<details class="note info"><summary>${esc(fill(L.ioFound, { n: found.length }))}</summary>${found.map(c => `<div><b>${esc(c.text || c.id)}</b> ${esc(c.state === "renamed" ? c.was + " → " + c.now : c.wasAt + " → " + c.nowAt)}</div>`).join("")}${list.edit ? `<button class="btn" type="button" data-keep="1" style="margin-top:8px">${esc(L.ioKeep)}</button>` : ""}</details>` : "") +
      `<div class="row"><div><label for="ioq">${esc(L.ioFind)}</label><input type="text" id="ioq" autocomplete="off" maxlength="80"></div><label class="iocheck"><input type="checkbox" id="ioall"> ${esc(L.ioAll)}</label></div></div><div id="iotree"></div>` +
      (list.edit ? `<div id="iofoot"><b id="iocount" role="status"></b><button class="btn" type="button" id="ionew" hidden>${esc(L.ioOnlyNew)}</button><label for="iosheet">${esc(L.ioSheet)}</label><select id="iosheet">${Object.entries(sheets).map(([k, f]) => `<option value="${esc(k)}"${k === sheet ? " selected" : ""}>${esc(titleOf(k, f))}</option>`).join("")}</select><button class="btn" type="button" id="ioformat">${esc(L.ioFormat)}</button>
        <span id="ioskips"><label for="ioskip">${esc(L.ioSkip)}</label><input type="text" inputmode="numeric" id="ioskip" value="1" maxlength="3"></span><button class="btn primary" type="button" id="ioprint">${esc(L.ioPrint)}</button><button class="btn" type="button" id="iotable" title="${esc(L.ioTableHint)}">${esc(L.ioTable)}</button><p class="hint" id="iosay" role="status"></p></div>` : "");
    $("ioq").value = q; $("ioall").checked = all; tree();
  }

  function tree() {
    const words = $("ioq").value.toLowerCase().split(/\s+/).filter(Boolean), all = $("ioall").checked, open = new Set([...document.querySelectorAll("#iotree details[open]")].map(d => d.dataset.key));
    const mark = (signal, key, label, text) => moving ? (moving[0] === "S") === signal && !label ? `<button class="btn" type="button" data-here="${esc(key)}">${esc(L.ioHere)}</button>` : "<span></span>"
      : list.edit ? `<label class="iocheck"><input type="checkbox" data-pick="${esc(key)}" data-text="${esc(text)}"${picked.has(key) ? " checked" : ""}><span class="off">${esc(text)}</span></label>` : "<span></span>";
    const to = key => `href="/signal?key=${encodeURIComponent(key)}" data-open="${esc(key)}"`;
    const name = (key, text, small, label, there) => `<span class="iotext">${picked.has(key) ? `<input type="text" data-name="${esc(key)}" maxlength="60" value="${esc(picked.get(key))}" aria-label="${esc(L.ioText)}">` : there ? `<a class="ioname" ${to(key)}>${wrap(text)}</a>` : `<b>${wrap(text)}</b>`}<br><small>${small}${label ? ` · <span class="iohas">${esc(L.ioHas)}</span>` : ""}</small></span>`;
    const look = (key, text) => moving ? "" : `<a class="iolook" ${to(key)} aria-label="${esc(L.ioLook + ": " + text)}" title="${esc(L.ioLook)}"><svg viewBox="0 0 24 24" width="22" height="22" fill="none" stroke="currentColor" stroke-width="2" aria-hidden="true"><path d="M4 4v16h16"/><path d="M7 15h3V9h4v6h3V9h3"/></svg></a>`;
    $("iotree").innerHTML = list.devices.map((d, di) => {
      const chip = (all, rows, label, term) => list.edit && !moving && rows.length ? `<button type="button" class="chipbtn" data-all="${all}" data-dev="${di}"${term === undefined ? "" : ` data-term="${term}"`} aria-pressed="${allIn(rows)}">${esc(label)} (${rows.length})</button>` : "";
      const parts = d.terminals.map((t, ti) => {
        const hit = s => words.every(w => s.toLowerCase().includes(w)), mine = [t.name, t.product, t.label && t.label.id, t.label && t.label.text].join(" ");
        const rows = t.channels.filter(c => (all || c.symbol || c.label) && hit([mine, c.name, c.symbol, c.comment, c.label && c.label.id, c.label && c.label.text].join(" ")));
        if (!rows.length && !(hit(mine) && (all || t.label || words.length))) return "";
        const text = nameOfT(t), n = signalsOf([t]).concat([[t.key]]).filter(([k]) => picked.has(k)).length;
        return `<details data-key="${esc(t.key)}"${words.length || open.has(t.key) || moving ? " open" : ""}><summary><b>${esc(t.name)}</b> <span class="hint">${esc(t.desc || t.product)}${t.off ? " · " + esc(L.ioOff2) : ""}</span><span class="gap"></span><span class="hint">${n ? `<b>${esc(fill(L.ioCount, { n }))}</b> · ` : ""}${rows.length || ""}</span></summary>` +
          `<div class="iorow">${mark(false, t.key, t.label, text)}${name(t.key, text, esc(L.ioTerminal), t.label, t.channels.some(c => c.symbol))}${chip("s", signalsOf([t]), L.ioAllSignals, ti)}${t.channels.some(c => c.symbol) ? look(t.key, text) : ""}</div>` +
          rows.map(c => `<div class="iorow">${mark(true, c.key, c.label, nameOf(c))}${name(c.key, nameOf(c), `${c.comment && c.comment !== nameOf(c) ? esc(c.comment) + " · " : ""}${esc(c.output ? L.ioOut : L.ioIn)} · ${esc(c.name.replace(c.tag && c.tag === nameOf(c) ? " · " + c.tag : "\0", ""))}${c.symbol ? ` · <span class="mono">${esc(c.symbol)}</span>` : " · " + esc(L.ioFree)}`, c.label, c.symbol)}${c.symbol ? look(c.key, nameOf(c)) : ""}</div>`).join("") + "</details>";
      }).join("");
      return parts ? `<section class="pane"><h3>${esc(d.name)}</h3><div class="examples" style="margin-bottom:8px">${chip("s", signalsOf(d.terminals), L.ioAllSignals)}${chip("t", terminalsOf(d.terminals), L.ioAllTerminals)}</div>${parts}</section>` : "";
    }).join("") || `<p class="pane hint">${esc(L.ioNothing)}</p>`;
    count();
  }
  const count = () => { if ($("iocount")) { $("iocount").textContent = fill(L.ioCount, { n: picked.size }); $("ioprint").disabled = $("iotable").disabled = !picked.size; $("ioskips").hidden = pageOf(formats(list.formats)[$("iosheet").value]) === 1; $("ionew").hidden = !known().length || known().length === picked.size; } };
  const known = () => list.devices.flatMap(d => d.terminals).flatMap(t => [t, ...t.channels]).filter(x => x.label && picked.has(x.key)).map(x => x.key);

  function typed(e) {
    const x = e.target;
    if (x.id === "ioq" && e.type === "input" || x.id === "ioall" && e.type === "change") tree();
    if (x.id === "iosheet") { store.set("tcagent-sheet", x.value); count(); }
    if (x.dataset.name) picked.set(x.dataset.name, x.value);
    if (x.dataset.pick && e.type === "change") { if (x.checked) picked.set(x.dataset.pick, x.dataset.text.slice(0, 60)); else picked.delete(x.dataset.pick); const k = x.dataset.pick; tree(); const again = [...document.querySelectorAll("#iotree [data-pick]")].find(y => y.dataset.pick === k); if (again) again.focus({ preventScroll: true }); }
  }
  async function clicked(e) {
    const b = e.target.closest("button, a[data-open]"); if (!b) return;
    const say = t => { $("iosay").textContent = t; };
    try {
      if (b.dataset.open) { if (e.ctrlKey || e.metaKey) return; e.preventDefault(); go(null, { key: b.dataset.open }, "/signal"); }
      else if (b.dataset.move) { moving = b.dataset.move; draw(); $("iomoving").scrollIntoView({ block: "nearest" }); }
      else if (b.dataset.stop) { moving = null; draw(); }
      else if (b.dataset.here) { b.disabled = true; await api("/api/io/assign", { id: moving, key: b.dataset.here }); moving = null; await show(); }
      else if (b.dataset.keep) { b.disabled = true; await api("/api/io/give", { items: [] }); await show(); }
      else if (b.dataset.all) { const rows = rowsOf(b); put(rows, !allIn(rows)); say(""); const at = b.dataset; tree(); const again = document.querySelector(`#iotree [data-all="${at.all}"][data-dev="${at.dev}"]` + (at.term === undefined ? ":not([data-term])" : `[data-term="${at.term}"]`)); if (again) again.focus({ preventScroll: true }); }
      else if (b.id === "ionew") { known().forEach(k => picked.delete(k)); say(""); tree(); }
      else if (b.id === "ioformat") editFormat();
      else if (b.id === "ioprint" || b.id === "iotable") {
        if (picked.size > 1000) { say(L.ioTooMany); return; }
        const keys = list.devices.flatMap(d => d.terminals).flatMap(t => [t.key, ...t.channels.map(c => c.key)]).filter(k => picked.has(k)), s = $("iosheet").value, first = Math.min(pageOf(formats(list.formats)[s]), Math.max(1, parseInt($("ioskip").value) || 1)), table = b.id === "iotable"; b.disabled = true; say(table ? L.ioPacking : L.ioMaking);
        const r = await api("/api/io/give", { items: keys.map(k => ({ key: k, text: picked.get(k) })) }); await show(); say(table ? L.ioPacking : "");
        if (table) { const a = document.createElement("a"); a.href = URL.createObjectURL(await pack(r.ids, formats(list.formats)[s])); a.download = "qr-codes.zip"; a.click(); setTimeout(() => URL.revokeObjectURL(a.href), 60000); say(fill(L.ioPacked, { n: r.ids.length })); }
        else showSheet(`/stickers.pdf?sheet=${encodeURIComponent(s)}&skip=${first - 1}&lang=${langNow()}&ids=${r.ids.join(",")}`, r.ids.length);
      }
    } catch (x) { if ($("iosay")) say(x.message); b.disabled = false; }
  }

  // ---------------------------------------------------------------- a format of one's own: numbers, lines, and what comes out
  function editFormat() {
    const all = formats(list.formats), k = $("iosheet").value, mine = k.startsWith("="), f = structuredClone(all[k]), d = document.createElement("dialog"); d.id = "iofmt"; d.setAttribute("aria-labelledby", "iofmttitle");
    const numbers = [["pageWidth", "ioF_page", "pageHeight"], ["columns", "ioF_count", "rows"], ["width", "ioF_label", "height"], ["left", "ioF_margin", "top"], ["gapX", "ioF_gap", "gapY"]], one = n => `<input type="text" inputmode="decimal" data-n="${n}" value="${say(f[n])}" maxlength="6" aria-label="${esc(L["ioF_" + n] || n)}">`;
    if (!mine) f.name = "";
    d.innerHTML = `<h2 id="iofmttitle">${esc(L.ioFormatTitle)}</h2><p class="hint">${esc(L.ioFormatHint)}</p><div class="fmt"><div><label class="fmtrow"><span>${esc(L.ioF_name)}</span><input type="text" id="fmtname" maxlength="40" value="${esc(f.name)}"></label>` +
      numbers.map(([a, t, b]) => `<div class="fmtrow"><span>${esc(L[t])}</span>${one(a)}<i>×</i>${one(b)}</div>`).join("") + `<div class="fmtrow"><span>${esc(L.ioF_copies)}</span>${one("copies")}</div><div class="fmtrow"><span>${esc(L.ioF_qr)}</span><select data-n="qr" aria-label="${esc(L.ioF_qr)}">${["left", "right", "top"].map(p => `<option value="${p}"${p === f.qr ? " selected" : ""}>${esc(L["ioF_" + p])}</option>`).join("")}</select>${one("qrSize")}</div><label class="fmtrow" title="${esc(L.ioF_invertHint)}"><span>${esc(L.ioF_invert)}<br><small class="hint">${esc(L.ioF_invertHint)}</small></span><span class="iocheck" style="flex:none"><input type="checkbox" id="fmtinvert"${f.invert ? " checked" : ""}></span></label></div>` +
      `<div><div class="fmtlabel" id="fmtshow"></div><p class="hint" id="fmtsay" role="status"></p></div></div><h3>${esc(L.ioF_lines)}</h3>` + [0, 1, 2, 3, 4].map(i => { const l = f.lines[i] || { text: "", size: 8 }; return `<div class="fmtline"><input type="text" data-line="${i}" maxlength="80" value="${esc(l.text)}" aria-label="${esc(L.ioF_line)} ${i + 1}"><input type="text" inputmode="decimal" data-size="${i}" value="${say(l.size)}" maxlength="4" aria-label="${esc(L.ioF_size)} ${i + 1}"><i>pt</i><label class="iocheck"><input type="checkbox" data-bold="${i}"${l.bold ? " checked" : ""}> <b>${esc(L.ioF_bold)}</b></label></div>`; }).join("") +
      `<div class="examples">${["name", "designation", "comment", "variable", "terminal", "channel"].map(v => `<button type="button" class="chipbtn" data-put="{${v}}">+ ${esc(L["ioV_" + v])}</button>`).join("")}</div><div class="bar fmtend">${mine ? `<button type="button" class="btn" id="fmtdel">${esc(L.del)}</button>` : ""}<span class="gap"></span><button type="button" class="btn" id="fmtno">${esc(L.cancel)}</button><button type="button" class="btn primary" id="fmtok">${esc(L.save)}</button></div>`;
    document.body.append(d); const at = s => d.querySelector(s), number = s => parseFloat(String(s).replace(",", ".")); let line = at('[data-line="0"]');
    // the first signal that is selected, else the first there is
    const all1 = list.devices.flatMap(x => x.terminals).flatMap(t => t.channels.filter(c => c.symbol).map(c => ({ ...c, channel: c.name, terminalName: t.name, id: "S1" }))), c = all1.find(x => picked.has(x.key)) || all1[0], sample = c ? { ...wordsOf(c), name: picked.get(c.key) || nameOf(c) } : { name: "+S1-B2:4", designation: "+S1-B2:4", comment: "", variable: "bSensor", terminal: "+S1-K4 (EL1008)", channel: "Channel 1", id: "S1" };
    const read = () => { const r = { name: at("#fmtname").value.trim(), qr: at('[data-n="qr"]').value, invert: at("#fmtinvert").checked, lines: [] }; d.querySelectorAll("input[data-n]").forEach(x => { r[x.dataset.n] = number(x.value); }); for (let i = 0; i < 5; i++) { const t = at(`[data-line="${i}"]`).value.trim(); if (t) r.lines.push({ text: t, size: number(at(`[data-size="${i}"]`).value), bold: at(`[data-bold="${i}"]`).checked }); } return r; };
    const show1 = () => { const r = read(), bad = ["width", "height"].some(n => !(r[n] >= 5)) || r.lines.some(l => !(l.size >= 3)) || !(r.qrSize >= 0); if (bad) return;
      const s = sticker(sample, codeOf(list.plant, "S1000"), r), z = Math.min(3, 300 / (r.width * 3.78), 210 / (r.height * 3.78)); at("#fmtshow").innerHTML = `<div style="zoom:${z.toFixed(3)}">${svgOf(s)}</div>`; const over = s.over; at("#fmtsay").textContent = [fill(L.ioF_qrIs, { n: say(Math.round(s.qr * 10) / 10) }), s.qr < 10 ? L.ioF_small : "", over ? L.ioF_over : ""].filter(Boolean).join(" "); at("#fmtsay").classList.toggle("x", s.qr < 10 || over); };
    d.addEventListener("focusin", e => { if (e.target.dataset.line) line = e.target; }); d.addEventListener("input", show1); d.addEventListener("change", show1); d.onclose = () => d.remove();
    d.addEventListener("click", async e => { const b = e.target.closest("button"); if (!b) return;
      if (b.id === "fmtno") d.close(); else if (b.dataset.put) { line.setRangeText(b.dataset.put, line.selectionStart, line.selectionEnd, "end"); line.focus(); show1(); }
      else if (b.id === "fmtok" || b.id === "fmtdel") { b.disabled = true; try { const r = read(); list.formats = (await api("/api/io/format", b.id === "fmtdel" ? { delete: f.name } : { format: r })).formats; store.set("tcagent-sheet", b.id === "fmtdel" ? "21" : "=" + r.name); d.close(); draw(); } catch (x) { at("#fmtsay").textContent = x.message; at("#fmtsay").classList.add("x"); at("#fmtsay").scrollIntoView({ block: "nearest" }); b.disabled = false; } } });
    d.showModal(); show1();
  }

  // ---------------------------------------------------------------- a scanned code
  // Several signals of one part of the machine on one page: while collecting, each newly scanned code is added.
  const HALF_HOUR = 1800000;
  const kept = () => { try { const c = JSON.parse(store.get("tcagent-collect", "null")); return c && Date.now() - c.at < HALF_HOUR && Array.isArray(c.ids) ? c.ids.filter(x => /^(@.+|[SK]\d+)$/.test(x)).slice(0, MAX) : null; } catch { return null; } };
  const keep = ids => store.set("tcagent-collect", ids ? JSON.stringify({ ids, at: Date.now() }) : "null");
  let view = null;
  function close() { if (view) view.close(); view = null; }

  function blocksOf(items) {
    const states = [{ value: true, text: L.ioOn, state: "ok" }, { value: false, text: L.ioOff, state: "off" }], name = s => s.label, all = [];
    for (const i of items) (i.signals || (i.symbol ? [i] : [])).forEach(s => { if (!all.some(x => x.symbol === s.symbol)) all.push({ ...s, label: nameOf(s) }); });
    const bools = all.filter(s => s.bool), numbers = all.filter(s => !s.bool), eight = l => l.length ? [l.slice(0, 8), ...eight(l.slice(8))] : [], one = all.length === 1, blocks = [];
    if (bools.length) blocks.push({ type: "lamp", title: L.ioNow, w: one ? 4 : 12, items: bools.map(s => ({ symbol: s.symbol, label: name(s), states })) });
    if (numbers.length === 1 && one) blocks.push({ type: "value", title: L.ioNow, w: 4, symbol: numbers[0].symbol }); else if (numbers.length) blocks.push({ type: "kpi", title: L.ioNow, w: 12, items: numbers.map(s => ({ symbol: s.symbol, label: name(s) })) });
    [...eight(bools), ...eight(numbers)].slice(0, 5).forEach(l => blocks.push({ type: "trend", title: L.ioTrend, w: one ? 8 : 12, seconds: 600, ranges: [30, 120, 600], items: l.map(s => ({ symbol: s.symbol, label: name(s) })) }));
    if (all.length) blocks.push({ type: "trace", title: L.ioTrace, w: 12, seconds: 10, intervalMs: 20, items: all.slice(0, 8).map(s => ({ symbol: s.symbol, label: name(s) })) });
    const ways = new Set(); for (const i of items) { const k = i.terminal || i.symbol; if (k && !ways.has(k)) { ways.add(k); blocks.push({ type: "io", title: L.ioWay + (items.length > 1 ? " " + title(i) : ""), w: items.length > 1 ? 6 : 12, ...(i.terminal ? { terminal: i.terminal } : { symbol: i.symbol }) }); } }
    if (health && health.chat && all.length) { const s = all.slice(0, 4).map(x => `${x.label} (${x.symbol})`).join(", ").slice(0, 200); blocks.push({ type: "insight", title: L.ioAsk, w: 12, questions: [fill(L.ioAsk1, { s }), fill(L.ioAsk2, { s })] }); }
    return blocks;
  }

  const title = i => i.signals ? nameOfT(i) : nameOf(i) || i.text || i.was || i.id;
  const open1 = id => id[0] === "@" ? go(null, { key: id.slice(1) }, "/signal") : go(null, null, "/s/" + id);
  async function scanned(id) {
    let ids = kept(); if (ids && !ids.includes(id)) ids = ids.concat(id).slice(-MAX); if (ids) keep(ids);
    const shown = ids || [id], here = () => id[0] === "@" ? location.pathname === "/signal" && new URLSearchParams(location.search).get("key") === id.slice(1) : location.pathname === "/s/" + id;
    close(); $("sigbar").innerHTML = ""; $("sigsay").innerHTML = ""; $("sigbox").innerHTML = `<p class="hint">${esc(L.loading)}</p>`; $("signal").scrollTop = 0;
    let r; try { r = await api("/api/signals?ids=" + shown.filter(x => x[0] !== "@").join(",") + shown.filter(x => x[0] === "@").map(x => "&key=" + encodeURIComponent(x.slice(1))).join("")); } catch (e) { if (here()) $("sigbox").innerHTML = `<p class="note bad">${esc(e.message)}</p>`; return; }
    if (!here()) return;
    const first = r.items.find(i => i.id === id);
    $("sigtitle").textContent = shown.length > 1 ? fill(L.ioSeveral, { n: shown.length }) : first.state === "unknown" ? L.ioTitle : title(first); document.title = $("sigtitle").textContent + " - TcAgent";
    if (list) { const b = document.createElement("button"); b.type = "button"; b.className = "btn"; b.textContent = "‹ " + L.ioTitle; b.onclick = () => go(null, null, "/io"); $("sigbar").append(b); }
    const more = document.createElement("button"); more.type = "button"; more.className = "btn"; more.textContent = ids ? L.ioCollectEnd : L.ioCollect; more.onclick = async () => { keep(ids ? null : shown); await scanned(id); if (!ids && health && health.phone) scan(); }; $("sigbar").append(more);
    if (ids) shown.forEach(x => { const c = document.createElement("button"), i = r.items.find(y => y.id === x); c.type = "button"; c.className = "chipbtn"; c.textContent = `${title(i)} ✕`; c.setAttribute("aria-label", `${L.ioDrop} ${title(i)}`); c.onclick = () => { const rest = shown.filter(y => y !== x); keep(rest.length ? rest : null); if (!rest.length || x !== id) scanned(id); else open1(rest[rest.length - 1]); }; $("sigbar").append(c); });
    const notes = ids ? [["info", list ? L.ioCollectingList : L.ioCollecting]] : [];
    r.items.forEach(i => { if (i.state === "unknown") notes.push(["bad", fill(L.ioUnknown, i)]); else if (i.state === "lost") notes.push(["bad", fill(L.ioGone, { id: i.text ? `${i.text} (${i.id})` : i.id, was: i.was })]); else if (!i.symbol && !i.signals) notes.push(["warn", fill(L.ioUnlinked, { id: title(i) })]); });
    const about = shown.length > 1 || !first || first.state === "unknown" || first.state === "lost" ? "" : [...new Set([first.tag, first.signals ? plainOf(first) : first.comment, first.symbol])].filter(x => x && x !== title(first)).join(" · ");
    $("sigsay").innerHTML = (about ? `<p class="hint" style="overflow-wrap:anywhere">${wrap(about)}</p>` : "") + notes.map(([c, t]) => `<p class="note ${c}">${esc(t)}</p>`).join("");
    const blocks = blocksOf(r.items.filter(i => i.state !== "unknown" && i.state !== "lost"));
    if (blocks.length) view = Blocks.mount($("sigbox"), { format: "tcagent.page/1", title: id, blocks }, {}, context()); else $("sigbox").innerHTML = "";
  }

  /** The camera on the phone: a sticker of this plant opens its page. */
  const scan = () => Scan.open(async c => {
    const r = await api("/api/signals?ids=" + c.id);
    if (c.plant !== r.plant) return L.scPlant;
    if (r.items[0].state === "unknown") return fill(L.ioUnknown, r.items[0]);
    go(null, null, "/s/" + c.id);
  });

  // ---------------------------------------------------------------- the sheet for the printer
  async function print() {
    const q = new URLSearchParams(location.search), key = q.get("sheet") || "21", f = formats(key[0] === "=" ? (await api("/api/io/formats")).formats : [])[key]; if (!f) throw new Error("no such format: " + key);
    const n = pageOf(f), skip = Math.max(0, Math.min(n - 1, parseInt(q.get("skip")) || 0)), paper = document.createElement("style"); paper.textContent = `@page sticker{size:${f.pageWidth}mm ${f.pageHeight}mm;margin:0}`; document.head.append(paper);
    document.body.classList.add("print", "stickers"); const box = document.createElement("div"); box.id = "printbox"; document.body.append(box);
    const r = await api("/api/signals?ids=" + (q.get("ids") || "").replace(/[^SK0-9,]/g, ""));
    const cells = [...Array(skip).fill("<div></div>"), ...r.items.flatMap(i => Array(f.copies).fill(svgOf(sticker(wordsOf(i), codeOf(r.plant, i.id), f))))], pages = [];
    while (cells.length) pages.push(cells.splice(0, n));
    box.innerHTML = pages.map(p => `<div class="sheet" style="width:${f.pageWidth}mm;height:${f.pageHeight - .4}mm;padding:${f.top}mm 0 0 ${f.left}mm;grid-template-columns:repeat(${f.columns},${f.width}mm);grid-auto-rows:${f.height}mm;gap:${f.gapY}mm ${f.gapX}mm">${p.join("")}</div>`).join("");
  }
  return { show, scanned, scan, close, print, blocksOf };
})();
