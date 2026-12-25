/* The page of the web Advisor: chat, the tools next to it, the saved pages and the preview of a new one. The building blocks
   are in blocks.js. SPDX-License-Identifier: MIT */
"use strict";
const T = {
  en: { connecting:"connecting ...", readonly:"READ-ONLY", askTitle:"Ask about the machine", newChat:"New conversation",
    welcome:"Ask in your own words what the machine does or why it does not start. I read the current values and the program, but I cannot change anything. I also build pages with live values for you, just say what they should show.",
    question:"Question", placeholder:"Why does the station not start?", send:"Ask", tabWatch:"Live values", tabTrace:"Trace", tabCond:"Condition", tabAdvisor:"Advisor",
    searchLabel:"Search signal (name or comment)", signal:"Signal", value:"Value", watchHint:"Search a signal and add it; the values update every half second.",
    traceVars:"Signals (separated by ;)", traceInterval:"Interval ms", traceSeconds:"Duration s", traceStart:"Start trace", traceStop:"Stop", edges:"Edges",
    condText:"Condition (as in the code)", condPou:"POU (optional)", condInst:"Instance (optional)", condGo:"Check", advGo:"Look now",
    roTitle:"Read-only.", roText:"This page cannot change code, values or the PLC state. Questions, traces and saved pages are logged.",
    evidence:"What I looked at", thinking:"looking ...", step:{ search:"searching signals", read:"reading values", code:"reading the program", cond:"checking a condition", plant:"checking the plant state", io:"looking at the I/O" }, stopAsk:"Stop", stopped:"Stopped. The next question starts a new conversation.", chatOff:"The chat is not available: ", remove:"Remove", runtime:"Runtime", plc:"PLC", project:"Project",
    matches:"project matches PLC", mismatch:"project may not match PLC", nothingWrong:"Nothing is wrong right now.", openFindings:"Open findings", order:"Copy order for engineer",
    copied:"copied", notCopied:"copying is not allowed here", result:"Result", blocks:"blocks", samples:"samples", gaps:"gaps", running:"recording ...",
    ex1:"Why does the machine not start?", ex2:"Which faults are active right now?", ex3:"What is the machine doing at the moment?", target:"Target",
    navHome:"Ask the machine", pages:"Pages", newPage:"New page", toLight:"Switch to light colours", toDark:"Switch to dark colours", toLang:"Auf Deutsch umschalten",
    building:"You are building a page: describe what it should show.", endBuild:"Finish", phBuild:"A page for station 3 with air pressure, step and faults", draft:"Preview", draftHint:"not saved yet",
    pageName:"Name (address of the page)", save:"Save", overwrite:"Replace the saved page", discard:"Discard", json:"Description (JSON)", apply:"Show", change:"Change", del:"Delete", delSure:"Really delete?",
    emptyDraft:"Describe the page in the chat, for example: ", emptyNoChat:"The chat is not available here. Enter a description below.", existsMsg:"A page with this name exists already.", problems:"The page cannot be used yet:",
    missing:"Not found in the PLC (these places stay empty):", making:"building the page ...", repairing:"correcting the draft ...", proposed:"Draft in the preview:", saved:"saved", broken:"This page cannot be shown: ",
    lv_ok:"in range", lv_warn:"outside the range", lv_alarm:"critical", lim_lolo:"critical below", lim_lo:"min", lim_hi:"max", lim_hihi:"critical above", unreadable:"not readable", notInPlc:"not found in the PLC", noBit:"no bit set", last:"last", since:"for",
    more:"More members are not shown.", came:"Came", gone:"Gone", message:"Message", active:"active", evAll:"All", evActive:"Active", evErrors:"Faults", evWarnings:"Warnings", ev_error:"Fault", ev_warning:"Warning", ev_info:"Info",
    noEvents:"No messages.", watching:"Watched since", cycle:"Cycle time", exec:"Execution time", record:"Record", tooMany:"too many signals on this page", lost:"No connection to the PLC, the values are old.", serverLost:"No connection to the web Advisor, the values are old." },
  de: { connecting:"verbinde ...", readonly:"NUR LESEN", askTitle:"Frage zur Maschine", newChat:"Neues Gespräch",
    welcome:"Fragen Sie in Ihren eigenen Worten, was die Maschine tut oder warum sie nicht startet. Ich lese die aktuellen Werte und das Programm, kann aber nichts ändern. Ich baue Ihnen auch Seiten mit Live-Werten, sagen Sie einfach, was sie zeigen sollen.",
    question:"Frage", placeholder:"Warum startet die Station nicht?", send:"Fragen", tabWatch:"Live-Werte", tabTrace:"Trace", tabCond:"Bedingung", tabAdvisor:"Advisor",
    searchLabel:"Signal suchen (Name oder Kommentar)", signal:"Signal", value:"Wert", watchHint:"Signal suchen und hinzufügen; die Werte werden jede halbe Sekunde aktualisiert.",
    traceVars:"Signale (getrennt mit ;)", traceInterval:"Intervall ms", traceSeconds:"Dauer s", traceStart:"Trace starten", traceStop:"Stopp", edges:"Flanken",
    condText:"Bedingung (wie im Code)", condPou:"POU (optional)", condInst:"Instanz (optional)", condGo:"Prüfen", advGo:"Jetzt prüfen",
    roTitle:"Nur lesen.", roText:"Diese Seite kann weder Code noch Werte noch den SPS-Zustand ändern. Fragen, Traces und gespeicherte Seiten werden protokolliert.",
    evidence:"Was ich angesehen habe", thinking:"sehe nach ...", step:{ search:"suche Signale", read:"lese Werte", code:"lese das Programm", cond:"prüfe eine Bedingung", plant:"prüfe den Anlagenzustand", io:"sehe die E/A an" }, stopAsk:"Stopp", stopped:"Gestoppt. Die nächste Frage beginnt ein neues Gespräch.", chatOff:"Der Chat ist nicht verfügbar: ", remove:"Entfernen", runtime:"Runtime", plc:"SPS", project:"Projekt",
    matches:"Projekt passt zur SPS", mismatch:"Projekt passt evtl. nicht zur SPS", nothingWrong:"Gerade ist nichts auffällig.", openFindings:"Offene Befunde", order:"Auftrag fürs Engineering kopieren",
    copied:"kopiert", notCopied:"Kopieren ist hier nicht erlaubt", result:"Ergebnis", blocks:"blockiert", samples:"Werte", gaps:"Lücken", running:"zeichne auf ...",
    ex1:"Warum startet die Maschine nicht?", ex2:"Welche Störungen sind gerade aktiv?", ex3:"Was macht die Maschine gerade?", target:"Ziel",
    navHome:"Maschine fragen", pages:"Seiten", newPage:"Neue Seite", toLight:"Auf helle Farben umschalten", toDark:"Auf dunkle Farben umschalten", toLang:"Switch to English",
    building:"Sie bauen eine Seite: Beschreiben Sie, was sie zeigen soll.", endBuild:"Fertig", phBuild:"Eine Seite für Station 3 mit Luftdruck, Schritt und Störungen", draft:"Vorschau", draftHint:"noch nicht gespeichert",
    pageName:"Name (Adresse der Seite)", save:"Speichern", overwrite:"Gespeicherte Seite ersetzen", discard:"Verwerfen", json:"Beschreibung (JSON)", apply:"Anzeigen", change:"Ändern", del:"Löschen", delSure:"Wirklich löschen?",
    emptyDraft:"Beschreiben Sie die Seite im Chat, zum Beispiel: ", emptyNoChat:"Der Chat ist hier nicht verfügbar. Geben Sie unten eine Beschreibung ein.", existsMsg:"Eine Seite mit diesem Namen gibt es schon.", problems:"Die Seite ist so noch nicht verwendbar:",
    missing:"In der SPS nicht gefunden (diese Stellen bleiben leer):", making:"baue die Seite ...", repairing:"korrigiere den Entwurf ...", proposed:"Entwurf in der Vorschau:", saved:"gespeichert", broken:"Diese Seite kann nicht angezeigt werden: ",
    lv_ok:"im Bereich", lv_warn:"außerhalb des Bereichs", lv_alarm:"kritisch", lim_lolo:"kritisch unter", lim_lo:"min.", lim_hi:"max.", lim_hihi:"kritisch über", unreadable:"nicht lesbar", notInPlc:"in der SPS nicht gefunden", noBit:"kein Bit gesetzt", last:"letzte", since:"seit",
    more:"Weitere Elemente werden nicht gezeigt.", came:"Gekommen", gone:"Gegangen", message:"Meldung", active:"aktiv", evAll:"Alle", evActive:"Aktiv", evErrors:"Störungen", evWarnings:"Warnungen", ev_error:"Störung", ev_warning:"Warnung", ev_info:"Info",
    noEvents:"Keine Meldungen.", watching:"Beobachtet seit", cycle:"Zykluszeit", exec:"Rechenzeit", record:"Aufzeichnen", tooMany:"zu viele Signale auf dieser Seite", lost:"Keine Verbindung zur SPS, die Werte sind alt.", serverLost:"Keine Verbindung zum Web Advisor, die Werte sind alt." }
};
let L = T.en, health = null, pages = { edit:false, pages:[] };
const $ = id => document.getElementById(id), esc = Blocks.esc;
const api = async (path, body) => {
  const r = await fetch(path, body === undefined ? {} : { method:"POST", headers:{ "Content-Type":"application/json", "X-TcAgent-Request":"1" }, body:JSON.stringify(body) });
  const j = await r.json().catch(() => ({ error:r.statusText }));
  if (!r.ok || j.error) throw new Error(j.error || r.statusText);
  return j;
};
const store = { get:(k, d) => { try { return localStorage.getItem(k) ?? d; } catch { return d; } }, set:(k, v) => { try { localStorage.setItem(k, v); } catch { } } };   // a framed page may have no storage

// ------------------------------------------------------------------ language, look, state of the machine
// the address (an HMI that embeds the page) before the choice on this device before the settings of the server
let lang = null;
{ const known = x => T[x] ? x : null; lang = known(new URLSearchParams(location.search).get("lang")) || known(store.get("tcagent-lang", "")); }
const langNow = () => lang || (health && health.language === "de" ? "de" : "en");
const tip = (b, text) => { b.title = text; b.setAttribute("aria-label", text); };
const isDark = () => document.documentElement.dataset.theme === "dark", lookTip = () => tip($("lookbtn"), isDark() ? L.toLight : L.toDark);
function applyLang() {
  document.documentElement.lang = langNow();
  L = T[langNow()];
  tip($("langbtn"), L.toLang); $("langbtn").lang = langNow() === "de" ? "en" : "de"; lookTip();
  document.querySelectorAll("[data-t]").forEach(e => { e.textContent = L[e.dataset.t]; });
  document.querySelectorAll("[data-ta]").forEach(e => e.setAttribute("aria-label", L[e.dataset.ta]));
  $("q").placeholder = building ? L.phBuild : L.placeholder;
  $("examples").innerHTML = "";
  [L.ex1, L.ex2, L.ex3].forEach(x => { const b = document.createElement("button"); b.type = "button"; b.className = "chipbtn"; b.textContent = x; b.onclick = () => { setBuilding(false); $("q").value = x; ask(); }; $("examples").appendChild(b); });
}
function setLook(name, keep) {
  document.documentElement.dataset.theme = name;
  if (keep) store.set("tcagent-look", name);
  lookTip();
}
$("lookbtn").onclick = () => setLook(isDark() ? "light" : "dark", true);

$("langbtn").onclick = async () => {
  lang = langNow() === "de" ? "en" : "de"; store.set("tcagent-lang", lang);
  const q = new URLSearchParams(location.search); q.delete("lang"); history.replaceState(null, "", location.pathname + (q.size ? "?" + q : ""));
  applyLang(); armSave(false); refreshHealth(); await loadPages();
  if (location.pathname !== "/") route();
};

async function refreshHealth() {
  try {
    health = await api("/api/health");
    const ok = s => s === "Run", part = (good, text) => `<span><span class="dot ${good ? "ok" : "bad"}"></span>${esc(text)}</span>`, code = health.code || "";
    $("status").innerHTML = `<span>${esc(L.target)} <b>${esc(health.target)}</b></span>` + part(ok(health.runtime), `${L.runtime} ${health.runtime}`) + ((health.plcs || []).length > 1 ? health.plcs.map(p => part(ok(p.state), `${p.name || L.plc + " " + p.port} ${p.state}`)).join("") : part(ok(health.plc), `${L.plc} ${health.plc}`)) +
      (health.project ? `<span>${esc(L.project)} <b>${esc(health.project)}</b></span>` : "") + (code.startsWith("CODE MAY NOT MATCH") ? part(false, L.mismatch) : code.startsWith("the project matches") ? part(true, L.matches) : "");
    $("status").title = code;
    $("ver").textContent = "TcAgent " + health.version;
  } catch (e) { $("status").textContent = e.message; }
}

// ------------------------------------------------------------------ chat
let session = null, building = false;
try { session = sessionStorage.getItem("tcagent-session"); } catch { }
function newSession() { const s = [...crypto.getRandomValues(new Uint32Array(4))].join("-").slice(0, 40); try { sessionStorage.setItem("tcagent-session", s); } catch { } return s; }
session ||= newSession();
$("newchat").onclick = () => { session = newSession(); $("msgs").querySelectorAll(".msg:not(:first-child)").forEach(m => m.remove()); };

function bubble(cls, html) { const d = document.createElement("div"); d.className = "msg " + cls; d.innerHTML = html; $("msgs").appendChild(d); $("msgs").scrollTop = 1e9; return d; }

$("ask").onsubmit = e => { e.preventDefault(); ask(); };
$("q").onkeydown = e => { if (e.key === "Enter" && !e.shiftKey && !e.isComposing) { e.preventDefault(); ask(); } };

/** One question to the chat; every event of the answer goes to on(event). */
async function chatEvents(body, on) {
  if (health && !health.chat) throw new Error(L.chatOff + (health.chatOff || ""));
  const r = await fetch("/api/chat", { method:"POST", headers:{ "Content-Type":"application/json", "X-TcAgent-Request":"1" }, body:JSON.stringify({ session, lang:langNow(), ...body }) });
  if (!r.ok) { const j = await r.json().catch(() => ({})); throw new Error(j.error || r.statusText); }
  const rd = r.body.getReader(), dec = new TextDecoder(); let buf = "";
  for (;;) {
    const { value, done } = await rd.read(); if (done) return;
    buf += dec.decode(value, { stream:true });
    let i; while ((i = buf.indexOf("\n\n")) >= 0) { const chunk = buf.slice(0, i); buf = buf.slice(i + 2); if (chunk.startsWith("data: ")) on(JSON.parse(chunk.slice(6))); }
  }
}
const answerHtml = (answer, tools, wait) => (answer ? Blocks.md(answer) : "") + (wait ? `<p class="hint wait">${esc(wait)}</p>` : "") +
  (tools.length ? `<details class="ev"><summary>${esc(L.evidence)} (${tools.length})</summary><ul>${tools.map(t => `<li>${esc(t)}</li>`).join("")}</ul></details>` : "");

// what a tool call means to the person who asked
const STEP = { ads_symbols:"search", ads_read:"read", tc_plc_search:"code", tc_plc_read:"code", tc_plc_references:"code", tc_tree:"code", tc_lib_signatures:"code",
  tc_condition:"cond", tc_plc_state:"plant", tc_advisor:"plant", tc_status:"plant", tc_io_vars:"io" };

let stopping = false;
$("stop").onclick = async () => {
  stopping = true; $("stop").disabled = true;
  try { await api("/api/chat/stop", { session }); } catch { }
};

async function ask() {
  const text = $("q").value.trim();
  if (!text || $("send").disabled) return;
  $("send").disabled = true; $("send").hidden = true; $("stop").hidden = false; $("stop").disabled = false; stopping = false;
  const me = bubble("me", esc(text)), box = bubble("bot", ""), page = building;
  let answer = "", tools = [], wait = L.thinking;
  const since = Date.now(), seconds = () => { const s = Math.round((Date.now() - since) / 1000); return s < 60 ? s + " s" : Math.floor(s / 60) + " min " + s % 60 + " s"; };
  const draw = () => { const open = box.querySelector("details[open]"); box.innerHTML = answerHtml(answer, tools, wait && wait + " (" + seconds() + ")"); if (open) box.querySelector("details").open = true; $("msgs").scrollTop = 1e9; };
  const tick = setInterval(() => { const h = box.querySelector(".hint.wait"); if (h && wait) h.textContent = wait + " (" + seconds() + ")"; }, 1000);
  draw(); $("q").value = "";
  try {
    await chatEvents(page ? { text, page:true, current:draft && draft.page } : { text }, ev => {
      if (ev.kind === "text") { answer += (answer ? "\n\n" : "") + ev.text; draw(); }
      else if (ev.kind === "tool") { tools.push(ev.tool + (ev.input ? " " + ev.input : "")); wait = (L.step[STEP[ev.tool]] || L.thinking.replace(/ \.\.\.$/, "")) + " ..."; draw(); }
      else if (ev.kind === "building") { wait = L.making; draw(); }
      else if (ev.kind === "repair") { wait = L.repairing; draw(); }
      else if (ev.kind === "error") bubble("err", esc(ev.text));
      else if (ev.kind === "page") { answer += (answer ? "\n\n" : "") + "**" + L.proposed + "** " + plain(ev.page && ev.page.title); if (!building) setBuilding(true); showDraft(ev.page, ev.check); }
    });
    wait = ""; if (stopping) answer += (answer ? "\n\n" : "") + L.stopped; if (answer || tools.length) draw(); else box.remove();
  } catch (e) { box.remove(); me.remove(); $("q").value = text; bubble("err", esc(e.message)); }
  finally { clearInterval(tick); $("send").disabled = false; $("send").hidden = false; $("stop").hidden = true; $("q").focus(); }
}

// ------------------------------------------------------------------ the tools next to the chat
$("tools").querySelectorAll("button").forEach(b => b.onclick = () => {
  $("tools").querySelectorAll("button").forEach(x => { x.setAttribute("aria-selected", x === b); $(x.dataset.pane).hidden = x !== b; });
});

let watched = [], es = null, searchTimer = null;
try { watched = JSON.parse(store.get("tcagent-watch", "[]")); } catch { }
$("search").oninput = () => { clearTimeout(searchTimer); searchTimer = setTimeout(search, 250); };
async function search() {
  const q = $("search").value.trim(), h = $("hits");
  if (q.length < 2) { h.hidden = true; return; }
  try {
    const r = await api("/api/symbols?q=" + encodeURIComponent(q));
    h.innerHTML = ""; h.hidden = r.hits.length === 0;
    r.hits.forEach(s => { const b = document.createElement("button"); b.type = "button";
      b.innerHTML = `<span class="mono">${esc(s.path)}</span> <small>${s.plc ? esc(s.plc) + " · " : ""}${esc(s.type)}${s.comment ? " · " + esc(s.comment) : ""}</small>`;
      b.onclick = () => { if (!watched.includes(s.path) && watched.length < 20) { watched.push(s.path); saveWatch(); } h.hidden = true; $("search").value = ""; };
      h.appendChild(b); });
  } catch (e) { h.hidden = false; h.textContent = e.message; }
}
function saveWatch() { store.set("tcagent-watch", JSON.stringify(watched)); startStream(); }
function stopStream() { if (es) es.close(); es = null; }
function startStream() {
  stopStream();
  const tb = $("watch"), rows = new Map(); tb.innerHTML = "";
  $("watchHint").hidden = watched.length > 0;
  watched.forEach(p => { const tr = document.createElement("tr"); rows.set(p, tr);
    tr.innerHTML = `<td><span class="mono">${esc(p)}</span><div class="hint"></div></td><td class="v">…</td><td><button class="btn" type="button" aria-label="${esc(L.remove)}">×</button></td>`;
    tr.querySelector("button").onclick = () => { watched = watched.filter(x => x !== p); saveWatch(); };
    tb.appendChild(tr); });
  if (!watched.length) return;
  es = new EventSource("/api/stream?ms=500&s=" + encodeURIComponent(watched.join(";")));
  const all = html => rows.forEach(tr => { tr.children[1].innerHTML = html; });
  es.onerror = () => all("–");
  es.onmessage = m => { const d = JSON.parse(m.data);
    if (d.error) { all("–"); return; }
    d.values.forEach(v => { const tr = rows.get(v.path); if (!tr) return;
      tr.children[1].innerHTML = v.error ? `<span class="x">${esc(v.error)}</span>` : v.value === true ? `<span class="t">TRUE</span>` : esc(Blocks.show(v.value));
      tr.querySelector(".hint").textContent = v.comment || ""; }); };
}

let traceId = null;
$("tvars").value = store.get("tcagent-trace", "");
$("tstart").onclick = async () => {
  $("tstart").disabled = true;
  try {
    store.set("tcagent-trace", $("tvars").value);
    traceId = (await api("/api/trace", { vars:$("tvars").value.split(";").map(s => s.trim()).filter(Boolean), intervalMs:+$("tiv").value, seconds:+$("tsec").value })).id;
    $("tstop").disabled = false;
    for (;;) { await new Promise(r => setTimeout(r, 700)); const t = await api("/api/trace?id=" + traceId); Blocks.traceInto($("tres"), t, null, L); if (t.done) break; }
  } catch (e) { $("tres").innerHTML = `<p class="x">${esc(e.message)}</p>`; }
  $("tstart").disabled = false; $("tstop").disabled = true;
};
$("tstop").onclick = () => traceId && api("/api/trace/stop", { id:traceId }).catch(() => { });

$("cgo").onclick = async () => {
  try {
    const r = await api("/api/condition", { text:$("ctext").value, pou:$("cpou").value, instance:$("cinst").value });
    const ops = (r.operands || []).filter(o => !o.constant).map(o => `<tr><td class="mono">${esc(o.path || o.text)}</td><td class="v">${o.error ? `<span class="x">${esc(o.error)}</span>` : esc(Blocks.show(o.value))}</td></tr>`).join("");
    $("cres").innerHTML = Blocks.conditionHtml(r, L) + (ops ? `<table style="margin-top:10px"><tbody>${ops}</tbody></table>` : "");
  } catch (e) { $("cres").textContent = e.message; }
};
$("ago").onclick = async () => {
  $("ares").innerHTML = `<p class="hint">${esc(L.thinking)}</p>`;
  try { Blocks.advisorInto($("ares"), await api("/api/advisor"), L); } catch (e) { $("ares").textContent = e.message; }
};

// ------------------------------------------------------------------ pages
let shown = null, preview = null, draft = null;       // shown: {name, page, view}; draft: {page, name (of the saved page it changes)}
const context = () => ({ t:L, api, health:() => health, open:go,
  ask:async (text, on) => { let answer = "", tools = []; await chatEvents({ text }, ev => { if (ev.kind === "text") answer += (answer ? "\n\n" : "") + ev.text; else if (ev.kind === "tool") tools.push(ev.tool + (ev.input ? " " + ev.input : "")); else if (ev.kind === "error") throw new Error(ev.text); on(answerHtml(answer, tools, ev.kind === "done" ? "" : L.thinking)); }); } });
const firstOptions = page => Object.fromEntries((page.params || []).map(p => [p.name, p.options[0].value]));

/** The buttons of the page's parameters (which station ...); a change shows the page again with the other signals. */
function paramButtons(box, page, params, change) {
  box.innerHTML = "";
  (page.params || []).forEach(p => {
    if (p.options.length > 6) {
      const s = document.createElement("select"); s.setAttribute("aria-label", p.label); s.style.width = "auto";
      p.options.forEach(o => s.add(new Option(o.label, o.value, false, params[p.name] === o.value))); s.onchange = () => change({ ...params, [p.name]:s.value }); box.append(s); return;
    }
    const g = document.createElement("div"); g.className = "examples"; g.setAttribute("role", "group"); g.setAttribute("aria-label", p.label);
    p.options.forEach(o => { const b = document.createElement("button"); b.type = "button"; b.className = "chipbtn"; b.textContent = o.label; b.setAttribute("aria-pressed", params[p.name] === o.value); b.onclick = () => change({ ...params, [p.name]:o.value }); g.append(b); });
    box.append(g);
  });
}

async function loadPages() { try { pages = await api("/api/pages?lang=" + langNow()); } catch { } drawNav(); }
function drawNav() {
  const now = location.pathname; $("navpages").innerHTML = "";
  pages.pages.forEach(p => { const a = document.createElement("a"); a.href = "/p/" + p.name; a.textContent = p.title; if (p.error) a.title = p.error; if (now === a.getAttribute("href")) a.setAttribute("aria-current", "page"); a.onclick = e => { e.preventDefault(); go(p.name); }; $("navpages").append(a); });
  if (now === "/") $("navhome").setAttribute("aria-current", "page"); else $("navhome").removeAttribute("aria-current");
  document.querySelectorAll(".edit").forEach(b => b.hidden = !pages.edit);
}
$("navhome").onclick = e => { e.preventDefault(); go(null); };

/** The address keeps what embeds the page (embed, look, lang) and the parameters of the page. */
function go(name, params) {
  const keep = new URLSearchParams(location.search), q = new URLSearchParams();
  ["embed", "look", "lang"].forEach(k => keep.has(k) && q.set(k, keep.get(k)));
  Object.entries(params || {}).forEach(([k, v]) => q.set(k, v));
  history.pushState(null, "", (name ? "/p/" + name : "/") + (q.size ? "?" + q : "")); route();
}
window.onpopstate = () => route();

let routing = 0;
async function route() {
  const mine = ++routing, m = /^\/p\/([a-z0-9-]+)$/.exec(location.pathname);
  if (shown) { shown.view.close(); shown = null; }
  $("home").hidden = !!m; $("page").hidden = !m; drawNav();
  if (!m) { document.title = "TcAgent Web Advisor"; if (!building) startStream(); return; }
  stopStream(); closePreview();
  $("ptitle").textContent = ""; $("pparams").innerHTML = ""; $("pagebox").innerHTML = ""; $("pdelete").textContent = L.del; $("pchange").hidden = $("pdelete").hidden = true;
  try {
    const r = await api("/api/page?name=" + m[1] + "&lang=" + langNow()); if (mine !== routing) return;
    const given = new URLSearchParams(location.search), params = firstOptions(r.page);
    (r.page.params || []).forEach(p => { if (p.options.some(o => o.value === given.get(p.name))) params[p.name] = given.get(p.name); });
    const title = Blocks.fill(r.page.title, params);
    $("ptitle").textContent = title; document.title = title;
    $("pchange").hidden = !pages.edit; $("pdelete").hidden = !pages.edit || r.builtIn;
    paramButtons($("pparams"), r.page, params, p => go(m[1], p));
    shown = { name:m[1], page:r.page, view:Blocks.mount($("pagebox"), r.page, params, context()) };
  } catch (e) { if (mine === routing) $("pagebox").innerHTML = `<p class="note bad">${esc(L.broken + e.message)}</p>`; }
}

// ------------------------------------------------------------------ a new page or a change: the chat proposes, the person saves
function setBuilding(on) {
  building = on; $("home").classList.toggle("building", on); $("mode").hidden = !on; $("side").hidden = on; $("draft").hidden = !on; $("q").placeholder = on ? L.phBuild : L.placeholder;
  if (on) { stopStream(); return; }
  draft = null; closePreview(); if (!$("home").hidden) startStream();
}
function closePreview() { if (preview) preview.close(); preview = null; }
$("newpage").onclick = () => { go(null); draft = null; setBuilding(true); showDraft(null); $("q").focus(); };
$("pchange").onclick = () => { const s = shown; if (!s) return; go(null); draft = { name:s.name, page:s.page }; setBuilding(true); showDraft(s.page); $("q").focus(); };
$("endbuild").onclick = $("pdrop").onclick = () => setBuilding(false);

let nameTouched = false;
$("pname").oninput = () => { nameTouched = true; armSave(false); };
function armSave(replace) { $("psave").textContent = replace ? L.overwrite : L.save; $("psave").dataset.replace = replace ? "1" : ""; }
const plain = t => String(t ?? "").replace(/\{[a-z][a-z0-9]*\}/g, "").replace(/\s+/g, " ").trim();
const slug = t => { const s = plain(t).toLowerCase().replace(/ä/g, "ae").replace(/ö/g, "oe").replace(/ü/g, "ue").replace(/ß/g, "ss").normalize("NFD").replace(/[\u0300-\u036f]/g, "").replace(/[^a-z0-9]+/g, "-").slice(0, 40).replace(/^-+|-+$/g, ""); return s || "page"; };
const listOf = (cls, head, items) => items && items.length ? `<div class="note ${cls}" style="margin-top:8px">${esc(head)}<ul>${items.slice(0, 12).map(x => `<li>${esc(x)}</li>`).join("")}</ul></div>` : "";

/** Shows a draft; check = what the server says about it (asked for when not given). A page with errors is never drawn. */
async function showDraft(page, check) {
  closePreview(); $("preview").innerHTML = ""; $("pmsg").innerHTML = ""; $("psave").disabled = true; armSave(false);
  if (!page) {
    if (check) { $("pmsg").innerHTML = listOf("bad", L.problems, check.errors); return; }
    nameTouched = false; $("pname").value = "";
    $("pjson").value = JSON.stringify({ format:"tcagent.page/1", title:L.newPage, blocks:[{ type:"plc", title:L.plc, w:6 }] }, null, 2);
    $("preview").innerHTML = `<p class="note info">${esc(health && health.chat ? L.emptyDraft + L.phBuild : L.emptyNoChat)}</p>`; return;
  }
  $("pjson").value = JSON.stringify(page, null, 2);
  try { check ||= await api("/api/page/check", { page }); } catch (e) { check = { errors:[e.message] }; }
  $("pmsg").innerHTML = listOf("bad", L.problems, check.errors) + listOf("warn", L.missing, check.missing);
  if (check.errors.length) return;
  draft = { ...draft, page };
  if (draft.name) $("pname").value = draft.name; else if (!nameTouched) $("pname").value = slug(page.title);
  $("psave").disabled = false; armSave(!!draft.name);
  const show = params => { closePreview(); const box = $("preview"); box.innerHTML = `<div class="bar"><h1></h1><div class="bar"></div></div><div></div>`; box.querySelector("h1").textContent = Blocks.fill(page.title, params);
    paramButtons(box.querySelector(".bar .bar"), page, params, show); preview = Blocks.mount(box.lastElementChild, page, params, { ...context(), open:null }); };
  show(firstOptions(page));
}
$("papply").onclick = () => { let p; try { p = JSON.parse($("pjson").value); } catch (e) { $("pmsg").innerHTML = listOf("bad", L.problems, [e.message]); return; } showDraft(p); };
$("psave").onclick = async () => {
  try {
    const r = await api("/api/page/save", { name:$("pname").value.trim(), page:draft.page, overwrite:$("psave").dataset.replace === "1" });
    if (r.exists) { $("pmsg").innerHTML = `<div class="note warn" style="margin-top:8px">${esc(L.existsMsg)}</div>`; armSave(true); return; }
    setBuilding(false); await loadPages(); go(r.saved);
  } catch (e) { $("pmsg").innerHTML = `<div class="note bad" style="margin-top:8px">${esc(e.message)}</div>`; }
};
$("pdelete").onclick = async () => {
  const b = $("pdelete"); if (b.textContent !== L.delSure) { b.textContent = L.delSure; setTimeout(() => { b.textContent = L.del; }, 4000); return; }
  try { await api("/api/page/delete", { name:shown.name }); await loadPages(); go(null); } catch (e) { $("pagebox").innerHTML = `<p class="note bad">${esc(e.message)}</p>`; }
};

// ------------------------------------------------------------------ start
{
  const q = new URLSearchParams(location.search), look = q.get("look");
  document.body.classList.toggle("embed", q.get("embed") === "1");
  setLook(look === "dark" || look === "light" ? look : store.get("tcagent-look", "light") === "dark" ? "dark" : "light");
}
applyLang();
refreshHealth().then(async () => { applyLang(); refreshHealth(); await loadPages(); route(); });
setInterval(refreshHealth, 5000);
