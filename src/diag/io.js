/* The QR codes of the I/Os (TcAgent-internal#652): /io = the list on the PC with the stickers, /s/S12 = what a scanned code
   shows, /print/stickers = the sheet for the printer. A code holds only an ID; what it belongs to is in the project (DiagIo.cs).
   Uses $, L, api, go, context and store of app.js. SPDX-License-Identifier: MIT */
"use strict";
const Io = (() => {
  const esc = Blocks.esc, MAX = 8;
  /** label sheets A4: columns, rows, size of a label, margin left and top, gap between the columns (mm) */
  const SHEETS = { "21": [3, 7, 63.5, 38.1, 7.25, 15.15, 2.5], "24": [3, 8, 70, 37, 0, .5, 0], "40": [4, 10, 48.5, 25.4, 8, 21.5, 0], "65": [5, 13, 38.1, 21.2, 4.75, 10.7, 2.5] };
  const fill = (t, o) => t.replace(/\{([a-z]+)\}/g, (m, k) => o[k] ?? m);
  const short = c => c.comment || (c.symbol || c.name).split(".").pop();

  // ---------------------------------------------------------------- the list
  let list = null, moving = null; const picked = new Map();        // key -> the text for the sticker

  async function show() {
    const box = $("iobox"); box.onclick = clicked; box.oninput = typed; box.onchange = typed;
    if (!list) box.innerHTML = `<p class="hint">${esc(L.loading)}</p>`;
    try { list = await api("/api/io"); } catch (e) { box.innerHTML = `<p class="note bad">${esc(e.message)}</p>`; return; }
    draw(); pick();
  }

  // ---- a whole bus at once: its signals and its terminals; ?pick=Device 1 (EtherCAT)^Term 1 comes from the menu of the I/O tree in the IDE
  const text1 = c => c.label && c.label.text || short(c), text2 = t => t.label && t.label.text || t.name + (t.product && !t.name.includes(t.product.split(" ")[0]) ? " " + t.product : "");
  const signalsOf = ts => ts.flatMap(t => t.channels.filter(c => c.symbol).map(c => [c.key, text1(c)])), terminalsOf = ts => ts.filter(t => t.channels.some(c => c.symbol)).map(t => [t.key, text2(t)]);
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
    const q = $("ioq") ? $("ioq").value : "", all = $("ioall") ? $("ioall").checked : false, sheet = store.get("tcagent-sheet", "21"), n = list.devices.reduce((a, d) => a + d.terminals.length, 0);
    const notes = [];
    if (list.addressWhy) notes.push(["bad", esc(list.addressWhy)]);
    else notes.push([list.fixed ? "info" : "warn", esc(fill(list.fixed ? L.ioAddress : L.ioAddressAuto, { a: list.address }))]);
    list.problems.forEach(p => notes.push(["warn", esc(p)]));
    if (!n) notes.push(["warn", esc(L.ioNone)]);
    const lost = list.changed.filter(c => c.state === "lost"), found = list.changed.filter(c => c.state !== "lost");
    $("iobox").innerHTML = `<div class="pane">${notes.map(([c, t]) => `<div class="note ${c}">${t}</div>`).join("")}` +
      (lost.length ? `<div class="note bad"><b>${esc(L.ioLost)}</b>${lost.map(c => `<div class="iorow"><b class="ioid">${esc(c.id)}</b><span class="iotext">${esc(c.text || c.was)}<br><small>${esc(L.ioWas)} ${esc([c.was, c.wasAt].filter((x, i, a) => x && a.indexOf(x) === i).join(" · "))}</small></span>` +
        (list.edit ? moving === c.id ? `<button class="btn" type="button" data-stop="1">${esc(L.cancel)}</button>` : `<button class="btn" type="button" data-move="${c.id}">${esc(L.ioAssign)}</button>` : "") + "</div>").join("")}</div>` : "") +
      (moving ? `<div class="note info" id="iomoving">${esc(fill(L.ioChoose, { id: moving }))}</div>` : "") +
      (found.length ? `<details class="note info"><summary>${esc(fill(L.ioFound, { n: found.length }))}</summary>${found.map(c => `<div><b>${esc(c.id)}</b> ${esc(c.state === "renamed" ? c.was + " → " + c.now : c.wasAt + " → " + c.nowAt)}</div>`).join("")}${list.edit ? `<button class="btn" type="button" data-keep="1" style="margin-top:8px">${esc(L.ioKeep)}</button>` : ""}</details>` : "") +
      `<div class="row"><div><label for="ioq">${esc(L.ioFind)}</label><input type="text" id="ioq" autocomplete="off" maxlength="80"></div><label class="iocheck"><input type="checkbox" id="ioall"> ${esc(L.ioAll)}</label></div></div><div id="iotree"></div>` +
      (list.edit ? `<div id="iofoot"><b id="iocount" role="status"></b><button class="btn" type="button" id="ionew" hidden>${esc(L.ioOnlyNew)}</button><label for="iosheet">${esc(L.ioSheet)}</label><select id="iosheet">${Object.entries(SHEETS).map(([k, s]) => `<option value="${k}"${k === sheet ? " selected" : ""}>${s[0]} × ${s[1]} (${s[2].toLocaleString(langNow())} × ${s[3].toLocaleString(langNow())} mm)</option>`).join("")}</select>
        <label for="ioskip">${esc(L.ioSkip)}</label><input type="text" inputmode="numeric" id="ioskip" value="1" maxlength="2"><button class="btn primary" type="button" id="ioprint">${esc(L.ioPrint)}</button><p class="hint" id="iosay" role="status"></p></div>` : "");
    $("ioq").value = q; $("ioall").checked = all; tree();
  }

  function tree() {
    const words = $("ioq").value.toLowerCase().split(/\s+/).filter(Boolean), all = $("ioall").checked, open = new Set([...document.querySelectorAll("#iotree details[open]")].map(d => d.dataset.key));
    const mark = (signal, key, label, text) => moving ? (moving[0] === "S") === signal && !label ? `<button class="btn" type="button" data-here="${esc(key)}">${esc(L.ioHere)}</button>` : "<span></span>"
      : list.edit ? `<label class="iocheck"><input type="checkbox" data-pick="${esc(key)}" data-text="${esc(label && label.text || text)}"${picked.has(key) ? " checked" : ""}><span class="off">${esc(text)}</span></label>` : "<span></span>";
    const id = l => l ? `<a class="ioid" href="/s/${l.id}" data-open="${l.id}">${l.id}</a>` : `<span class="ioid"></span>`;
    const name = (key, text, small) => `<span class="iotext">${picked.has(key) ? `<input type="text" data-name="${esc(key)}" maxlength="60" value="${esc(picked.get(key))}" aria-label="${esc(L.ioText)}">` : esc(text)}<br><small>${small}</small></span>`;
    $("iotree").innerHTML = list.devices.map((d, di) => {
      const chip = (all, rows, label, term) => list.edit && !moving && rows.length ? `<button type="button" class="chipbtn" data-all="${all}" data-dev="${di}"${term === undefined ? "" : ` data-term="${term}"`} aria-pressed="${allIn(rows)}">${esc(label)} (${rows.length})</button>` : "";
      const parts = d.terminals.map((t, ti) => {
        const hit = s => words.every(w => s.toLowerCase().includes(w)), own = [t.name, t.product, t.label && t.label.id, t.label && t.label.text].join(" ");
        const rows = t.channels.filter(c => (all || c.symbol || c.label) && hit([own, c.name, c.symbol, c.comment, c.label && c.label.id, c.label && c.label.text].join(" ")));
        if (!rows.length && !(hit(own) && (all || t.label || words.length))) return "";
        const text = text2({ ...t, label: null }), n = signalsOf([t]).concat([[t.key]]).filter(([k]) => picked.has(k)).length;
        return `<details data-key="${esc(t.key)}"${words.length || open.has(t.key) || moving ? " open" : ""}><summary><b>${esc(t.name)}</b> <span class="hint">${esc(t.desc || t.product)}${t.off ? " · " + esc(L.ioOff2) : ""}</span><span class="gap"></span><span class="hint">${n ? `<b>${esc(fill(L.ioCount, { n }))}</b> · ` : ""}${rows.length || ""}</span></summary>` +
          `<div class="iorow">${mark(false, t.key, t.label, text)}${id(t.label)}${name(t.key, t.label && t.label.text || text, esc(L.ioTerminal))}${chip("s", signalsOf([t]), L.ioAllSignals, ti)}</div>` +
          rows.map(c => `<div class="iorow">${mark(true, c.key, c.label, short(c))}${id(c.label)}${name(c.key, c.label && c.label.text || short(c), `${esc(c.output ? L.ioOut : L.ioIn)} · ${esc(c.name)}${c.symbol ? ` · <span class="mono">${esc(c.symbol)}</span>` : " · " + esc(L.ioFree)}`)}</div>`).join("") + "</details>";
      }).join("");
      return parts ? `<section class="pane"><h3>${esc(d.name)}</h3><div class="examples" style="margin-bottom:8px">${chip("s", signalsOf(d.terminals), L.ioAllSignals)}${chip("t", terminalsOf(d.terminals), L.ioAllTerminals)}</div>${parts}</section>` : "";
    }).join("") || `<p class="pane hint">${esc(L.ioNothing)}</p>`;
    count();
  }
  const count = () => { if ($("iocount")) { $("iocount").textContent = fill(L.ioCount, { n: picked.size }); $("ioprint").disabled = !picked.size; $("ionew").hidden = !known().length || known().length === picked.size; } };
  const known = () => list.devices.flatMap(d => d.terminals).flatMap(t => [t, ...t.channels]).filter(x => x.label && picked.has(x.key)).map(x => x.key);

  function typed(e) {
    const x = e.target;
    if (x.id === "ioq" && e.type === "input" || x.id === "ioall" && e.type === "change") tree();
    if (x.id === "iosheet") store.set("tcagent-sheet", x.value);
    if (x.dataset.name) picked.set(x.dataset.name, x.value);
    if (x.dataset.pick && e.type === "change") { if (x.checked) picked.set(x.dataset.pick, x.dataset.text.slice(0, 60)); else picked.delete(x.dataset.pick); const k = x.dataset.pick; tree(); const again = [...document.querySelectorAll("#iotree [data-pick]")].find(y => y.dataset.pick === k); if (again) again.focus({ preventScroll: true }); }
  }
  async function clicked(e) {
    const b = e.target.closest("button, a[data-open]"); if (!b) return;
    const say = t => { $("iosay").textContent = t; };
    try {
      if (b.dataset.open) { if (e.ctrlKey || e.metaKey) return; e.preventDefault(); go(null, null, "/s/" + b.dataset.open); }
      else if (b.dataset.move) { moving = b.dataset.move; draw(); $("iomoving").scrollIntoView({ block: "nearest" }); }
      else if (b.dataset.stop) { moving = null; draw(); }
      else if (b.dataset.here) { b.disabled = true; await api("/api/io/assign", { id: moving, key: b.dataset.here }); moving = null; await show(); }
      else if (b.dataset.keep) { b.disabled = true; await api("/api/io/give", { items: [] }); await show(); }
      else if (b.dataset.all) { const rows = rowsOf(b); put(rows, !allIn(rows)); say(""); const at = b.dataset; tree(); const again = document.querySelector(`#iotree [data-all="${at.all}"][data-dev="${at.dev}"]` + (at.term === undefined ? ":not([data-term])" : `[data-term="${at.term}"]`)); if (again) again.focus({ preventScroll: true }); }
      else if (b.id === "ionew") { known().forEach(k => picked.delete(k)); say(""); tree(); }
      else if (b.id === "ioprint") {
        if (picked.size > 1000) { say(L.ioTooMany); return; }
        const keys = list.devices.flatMap(d => d.terminals).flatMap(t => [t.key, ...t.channels.map(c => c.key)]).filter(k => picked.has(k)), s = $("iosheet").value, first = Math.min(SHEETS[s][0] * SHEETS[s][1], Math.max(1, parseInt($("ioskip").value) || 1)); b.disabled = true; say(L.ioMaking);
        const r = await api("/api/io/give", { items: keys.map(k => ({ key: k, text: picked.get(k) })) }); picked.clear(); await show(); say("");
        showSheet(`/stickers.pdf?sheet=${s}&skip=${first - 1}&lang=${langNow()}&ids=${r.ids.join(",")}`, r.ids.length);
      }
    } catch (x) { if ($("iosay")) say(x.message); b.disabled = false; }
  }

  // ---------------------------------------------------------------- a scanned code
  // Several signals of one part of the machine on one page: while collecting, each newly scanned code is added.
  const HALF_HOUR = 1800000;
  const kept = () => { try { const c = JSON.parse(store.get("tcagent-collect", "null")); return c && Date.now() - c.at < HALF_HOUR && Array.isArray(c.ids) ? c.ids.filter(x => /^[SK]\d+$/.test(x)).slice(0, MAX) : null; } catch { return null; } };
  const keep = ids => store.set("tcagent-collect", ids ? JSON.stringify({ ids, at: Date.now() }) : "null");
  let view = null;
  function close() { if (view) view.close(); view = null; }

  function blocksOf(items) {
    const say = [{ value: true, text: L.ioOn, state: "ok" }, { value: false, text: L.ioOff, state: "off" }], name = s => s.label, all = [];
    for (const i of items) if (i.signals) i.signals.forEach(s => all.push({ ...s, label: s.text || s.comment || s.name, part: true })); else if (i.symbol) all.push({ ...i, label: i.text || i.comment || i.symbol });
    const bools = all.filter(s => s.bool), numbers = all.filter(s => !s.bool), lines = bools.filter(s => !s.part).concat(bools.filter(s => s.part).slice(0, 8)), one = all.length === 1, blocks = [];
    if (bools.length) blocks.push({ type: "lamp", title: L.ioNow, w: one ? 4 : 12, items: bools.map(s => ({ symbol: s.symbol, label: name(s), states: say })) });
    if (numbers.length === 1 && one) blocks.push({ type: "value", title: L.ioNow, w: 4, symbol: numbers[0].symbol }); else if (numbers.length) blocks.push({ type: "kpi", title: L.ioNow, w: 12, items: numbers.map(s => ({ symbol: s.symbol, label: name(s) })) });
    lines.forEach(s => blocks.push({ type: "timeline", title: one ? L.ioBefore : name(s), w: one ? 8 : 12, seconds: 600, symbol: s.symbol, states: say }));
    if (numbers.length) blocks.push({ type: "trend", title: L.ioBefore, w: one ? 8 : 12, seconds: 600, items: numbers.slice(0, 8).map(s => ({ symbol: s.symbol, label: name(s) })) });
    const ways = new Set(); for (const i of items) { const k = i.terminal || i.symbol; if (k && !ways.has(k)) { ways.add(k); blocks.push({ type: "io", title: L.ioWay + (items.length > 1 ? " " + i.id : ""), w: items.length > 1 ? 6 : 12, ...(i.terminal ? { terminal: i.terminal } : { symbol: i.symbol }) }); } }
    if (health && health.chat && all.length) { const s = all.slice(0, 4).map(x => `${x.label} (${x.symbol})`).join(", ").slice(0, 200); blocks.push({ type: "insight", title: L.ioAsk, w: 12, questions: [fill(L.ioAsk1, { s }), fill(L.ioAsk2, { s })] }); }
    return blocks;
  }

  async function scanned(id) {
    let ids = kept(); if (ids && !ids.includes(id)) ids = ids.concat(id).slice(-MAX); if (ids) keep(ids);
    const shown = ids || [id], here = () => location.pathname === "/s/" + id;
    close(); $("sigbar").innerHTML = ""; $("sigsay").innerHTML = ""; $("sigbox").innerHTML = `<p class="hint">${esc(L.loading)}</p>`; $("signal").scrollTop = 0;
    let r; try { r = await api("/api/signals?ids=" + shown.join(",")); } catch (e) { if (here()) $("sigbox").innerHTML = `<p class="note bad">${esc(e.message)}</p>`; return; }
    if (!here()) return;
    const title = i => i.text || i.comment || i.name || i.symbol || "", first = r.items.find(i => i.id === id);
    $("sigtitle").textContent = shown.length > 1 ? fill(L.ioSeveral, { n: shown.length }) : id + (title(first) ? " · " + title(first) : ""); document.title = $("sigtitle").textContent + " - TcAgent";
    const more = document.createElement("button"); more.type = "button"; more.className = "btn"; more.textContent = ids ? L.ioCollectEnd : L.ioCollect; more.onclick = () => { keep(ids ? null : shown); scanned(id); }; $("sigbar").append(more);
    if (ids) shown.forEach(x => { const c = document.createElement("button"), i = r.items.find(y => y.id === x); c.type = "button"; c.className = "chipbtn"; c.textContent = `${x} ${title(i)} ✕`; c.setAttribute("aria-label", `${L.ioDrop} ${x}`); c.onclick = () => { const rest = shown.filter(y => y !== x); keep(rest.length ? rest : null); if (!rest.length || x !== id) scanned(id); else go(null, null, "/s/" + rest[rest.length - 1]); }; $("sigbar").append(c); });
    const notes = ids ? [["info", L.ioCollecting]] : [];
    r.items.forEach(i => { if (i.state === "unknown") notes.push(["bad", fill(L.ioUnknown, i)]); else if (i.state === "lost") notes.push(["bad", fill(L.ioGone, i)]); else if (!i.symbol && !i.signals) notes.push(["warn", fill(L.ioUnlinked, i)]); });
    $("sigsay").innerHTML = notes.map(([c, t]) => `<p class="note ${c}">${esc(t)}</p>`).join("");
    const blocks = blocksOf(r.items.filter(i => i.state !== "unknown" && i.state !== "lost"));
    if (blocks.length) view = Blocks.mount($("sigbox"), { format: "tcagent.page/1", title: id, blocks }, {}, context()); else $("sigbox").innerHTML = "";
  }

  // ---------------------------------------------------------------- the sheet for the printer
  async function print() {
    const q = new URLSearchParams(location.search), s = SHEETS[q.get("sheet")] || SHEETS["21"], [cols, rows, w, h, left, top, gap] = s, skip = Math.max(0, Math.min(cols * rows - 1, parseInt(q.get("skip")) || 0));
    document.body.classList.add("print", "stickers"); const box = document.createElement("div"); box.id = "printbox"; document.body.append(box);
    const r = await api("/api/signals?ids=" + (q.get("ids") || "").replace(/[^SK0-9,]/g, "")); if (!r.address) throw new Error("no address");
    const cells = [...Array(skip).fill(""), ...r.items.map(i => `<div class="sticker" style="height:${h}mm">${Qr.svg(r.address + "/s/" + i.id, i.id)}<div><b>${esc(i.id)}</b><span>${esc(i.text || i.comment || i.name || "")}</span></div></div>`)], pages = [];
    while (cells.length) pages.push(cells.splice(0, cols * rows));
    box.innerHTML = pages.map(p => `<div class="sheet" style="padding:${top}mm 0 0 ${left}mm;grid-template-columns:repeat(${cols},${w}mm);grid-auto-rows:${h}mm;column-gap:${gap}mm;font-size:${h > 30 ? 10 : 8}pt">${p.map(c => c || "<div></div>").join("")}</div>`).join("");
  }
  return { show, scanned, close, print, blocksOf };
})();
