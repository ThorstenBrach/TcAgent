/* The page of the web Advisor: a tab with the chat and the tools next to it, a tab with the saved views (in the
   code: pages). The building blocks are in blocks.js. SPDX-License-Identifier: MIT */
"use strict";
let L = T.en, health = null, pages = { edit:false, pages:[] };
const $ = id => document.getElementById(id), esc = Blocks.esc;
/** The key by which the server knows the conversations of this phone again; on the PC it has no meaning. */
const device = (() => { let k = null; try { k = localStorage.getItem("tcagent-device"); } catch { } if (!/^[0-9a-f]{32}$/.test(k || "")) { k = [...crypto.getRandomValues(new Uint8Array(16))].map(x => x.toString(16).padStart(2, "0")).join(""); try { localStorage.setItem("tcagent-device", k); } catch { } } return { "X-TcAgent-Device":k }; })();
const api = async (path, body) => {
  const r = await fetch(path, body === undefined ? { headers:device } : { method:"POST", headers:{ "Content-Type":"application/json", "X-TcAgent-Request":"1", ...device }, body:JSON.stringify(body) });
  const j = await r.json().catch(() => ({ error:r.statusText }));
  if (!r.ok || j.error) throw new Error(j.error || r.statusText);
  return j;
};
const store = { get:(k, d) => { try { return localStorage.getItem(k) ?? d; } catch { return d; } }, set:(k, v) => { try { localStorage.setItem(k, v); } catch { } } };   // a framed page may have no storage

// ------------------------------------------------------------------ language, look, state of the machine
// the address (an HMI that embeds the page) before the choice on this device before the settings of the server
let lang = null;
{ const known = x => /^[a-z]{2,3}(-[a-z0-9]{2,8})?$/.test(x || "") ? x : null; lang = known(new URLSearchParams(location.search).get("lang")) || known(store.get("tcagent-lang", "")); }
const langsNow = () => (health && health.languages) || [];      // those of the settings, {code, name}
const langNow = () => lang && (!health || langsNow().some(l => l.code === lang)) ? lang : ((health && health.language) || "en");
const tip = (b, text) => { b.title = text; b.setAttribute("aria-label", text); };
const isDark = () => document.documentElement.dataset.theme === "dark", lookTip = () => tip($("lookbtn"), isDark() ? L.toLight : L.toDark);
function applyLang() {
  document.documentElement.lang = langNow();
  L = T[langNow()] || T.en;
  if (health && !T[langNow()]) fetchTexts(langNow());
  drawLangs(); lookTip();
  document.querySelectorAll("[data-t]").forEach(e => { e.textContent = L[e.dataset.t]; });
  document.querySelectorAll("[data-ta]").forEach(e => e.setAttribute("aria-label", L[e.dataset.ta]));
  tip($("aboutbtn"), L.about); drawAbout(); tip($("prename"), L.rename); setChanging(changing); drawExamples(); convTexts();
}
function drawExamples() {
  $("examples").innerHTML = "";
  [L.ex1, L.ex2, L.ex3, ...(pages.edit ? [L.ex4] : [])].forEach(x => { const b = document.createElement("button"); b.type = "button"; b.className = "chipbtn"; b.textContent = x; b.onclick = () => { setChanging(null); $("q").value = x; ask(); }; $("examples").appendChild(b); });
}
function setLook(name, keep) {
  document.documentElement.dataset.theme = name;
  if (keep) store.set("tcagent-look", name);
  lookTip();
}
$("lookbtn").onclick = () => setLook(isDark() ? "light" : "dark", true);

// two languages: the button switches; more: it opens a list; one: there is nothing to choose
function drawLangs() {
  const all = langsNow(), now = langNow(), next = all.find(l => l.code !== now), menu = all.length > 2, b = $("langbtn");
  b.hidden = all.length < 2; tip(b, menu || !next ? L.language : next.name);
  if (menu) { b.setAttribute("aria-haspopup", "menu"); b.setAttribute("aria-expanded", String(!$("langmenu").hidden)); } else { b.removeAttribute("aria-haspopup"); b.removeAttribute("aria-expanded"); showLangs(false); }
  $("langmenu").innerHTML = "";
  all.forEach(l => { const m = document.createElement("button"); m.type = "button"; m.lang = l.code; m.textContent = l.name; m.setAttribute("role", "menuitemradio"); m.setAttribute("aria-checked", String(l.code === now)); m.onclick = () => { showLangs(false); b.focus(); setLang(l.code); }; $("langmenu").appendChild(m); });
}
function showLangs(on) { $("langmenu").hidden = !on; if ($("langbtn").hasAttribute("aria-expanded")) $("langbtn").setAttribute("aria-expanded", String(on)); }
// The texts of a language somebody added in the settings come from the server; what is missing there is translated once.
let langMsgEnd = 0;
function langMsg(text, ms) { clearTimeout(langMsgEnd); $("langmsg").textContent = text; $("langmsg").hidden = !text; if (ms) langMsgEnd = setTimeout(() => { $("langmsg").hidden = true; }, ms); }
async function fetchTexts(code) {
  T[code] = T.en;                                                                     // asked once per visit, also when it fails
  const take = r => { T[code] = r.texts; if (langNow() === code) { applyLang(); refreshHealth(); if (location.pathname !== "/") route(); } };
  try {
    const r = await api("/api/language?lang=" + code); take(r);
    if (!r.missing) return;
    if (!r.chat) return langMsg(L.langNoChat, 8000);
    const own = langsNow().find(l => l.code === code);
    langMsg((own ? own.name + ": " : "") + L.langMaking);
    const done = await api("/api/language", { lang:code }); langMsg(""); take(done); loadPages();
  } catch (e) { langMsg(L.langFailed + e.message, 12000); }
}
async function setLang(code) {
  lang = code; store.set("tcagent-lang", lang);
  const q = new URLSearchParams(location.search); q.delete("lang"); history.replaceState(null, "", location.pathname + (q.size ? "?" + q : ""));
  applyLang(); refreshHealth(); await loadPages();
  if (location.pathname !== "/") route();
}
$("langbtn").onclick = () => {
  const all = langsNow();
  if (all.length > 2) { showLangs($("langmenu").hidden); if (!$("langmenu").hidden) ($("langmenu").querySelector("[aria-checked=true]") || $("langmenu").firstChild).focus(); }
  else { const next = all.find(l => l.code !== langNow()); if (next) setLang(next.code); }
};
$("langmenu").onkeydown = e => {
  if (e.key === "Escape") { showLangs(false); $("langbtn").focus(); }
  const step = { ArrowDown:"nextSibling", ArrowUp:"previousSibling" }[e.key]; if (step) { e.preventDefault(); const to = document.activeElement[step]; if (to) to.focus(); }
};
document.addEventListener("pointerdown", e => { if (!e.target.closest("#langmenu, #langbtn")) showLangs(false); });

async function refreshHealth() {
  try {
    health = await api("/api/health?s=" + session);
    const ok = s => s === "Run", part = (good, text) => `<span><span class="dot ${good ? "ok" : "bad"}"></span>${esc(text)}</span>`, code = health.code || "";
    $("status").innerHTML = `<span>${esc(L.target)} <b>${esc(health.target)}</b></span>` + part(ok(health.runtime), `${L.runtime} ${health.runtime}`) + ((health.plcs || []).length > 1 ? health.plcs.map(p => part(ok(p.state), `${p.name || L.plc + " " + p.port} ${p.state}`)).join("") : part(ok(health.plc), `${L.plc} ${health.plc}`)) +
      (health.project ? `<span>${esc(L.project)} <b>${esc(health.project)}</b></span>` : "") + (code.startsWith("CODE MAY NOT MATCH") ? part(false, L.mismatch) : code.startsWith("the project matches") ? part(true, L.matches) : "");
    $("status").title = code;
    $("tabdocs").hidden = !health.docs; $("mic").hidden = !(health.voice && !health.voice.off && health.chat); tip($("mic"), L.mic);
    showStyle(health.style);
    $("ver").textContent = "TcAgent " + health.version;
    drawAbout(); convLayout();
  } catch (e) { $("status").textContent = e instanceof TypeError ? L.serverGone : e.message; }      // a TypeError: nobody answered (IDE closed, update)
}

// the look of its own (/own.css): when the file changed it is loaded again, the old one stays until the new one is there
let style = null, styleNow = "";
function showStyle(s) {
  const stamp = s && s.stamp || "";
  style = s;
  if (s && s.error || stamp === styleNow) return;                        // gone or being written: keep the last look, the box About names the reason
  styleNow = stamp;
  document.querySelectorAll("link.next").forEach(x => x.remove());
  const old = $("own"), next = document.createElement("link");
  next.rel = "stylesheet"; next.className = "next"; next.href = "/own.css?" + encodeURIComponent(stamp);
  next.onload = () => { old.remove(); next.id = "own"; next.className = ""; };
  next.onerror = () => { next.remove(); styleNow = null; };       // being written: again in a second
  old.after(next);
}
const lookAtStyle = async () => { try { const s = await api("/api/style"); showStyle(s.file ? s : null); } catch { } };       // refreshHealth tells when the server is gone
lookAtStyle();
setInterval(() => { if (style && !document.hidden) lookAtStyle(); }, 1000);

/** The picture in the header opens it: which version this is and what it is connected to. */
function drawAbout() {
  if (!health) return;
  $("aboutver").textContent = L.version + " " + health.version;
  const code = health.code || "", plcs = (health.plcs || []).length ? health.plcs : [{ state:health.plc }];
  const rows = [[L.target, health.target], [L.runtime, health.runtime], ...plcs.map(p => [p.name || L.plc, (p.port ? L.port + " " + p.port + " · " : "") + p.state])];
  if (health.project) rows.push([L.project, health.project + (code.startsWith("CODE MAY NOT MATCH") ? " · " + L.mismatch : code.startsWith("the project matches") ? " · " + L.matches : "")]);
  rows.push([L.chat, health.chat ? L.chatOn : L.chatOff + (health.chatOff || "")], [L.savedViews, String(pages.pages.filter(p => !p.builtIn).length)]);
  if (health.voice) rows.push([L.voice, health.voice.off || L.voiceOn]);
  if (style) rows.push([L.ownLook, style.error || style.file]);
  $("aboutrows").innerHTML = rows.map(([k, v]) => `<tr><th scope="row">${esc(k)}</th><td>${esc(v)}</td></tr>`).join("");
}
$("aboutbtn").onclick = () => { drawAbout(); $("about").showModal(); lookAtPhones(); };
$("about").onclose = () => { phoneCode = null; phoneFault = ""; drawPhones({ open:false }); };

// ---- a phone gets in with a code that is shown here for two minutes; what it may do decides the server
let phoneFault = "", phoneCode = null;      // {url, until, before}: before = the phones that were there already
function drawPhones(p) {
  const left = phoneCode ? Math.ceil((phoneCode.until - Date.now()) / 1000) : 0, list = p.phones || [];
  if (phoneCode && (left <= 0 || !p.open || list.some(x => !phoneCode.before.includes(x.id)))) phoneCode = null;      // over, or used
  $("phone").hidden = !(health && health.phones);
  $("phsay").textContent = phoneFault ? phoneFault : phoneCode ? L.phScan.replace("{s}", left) : p.open ? L.phOpen.replace("{m}", p.minutes) : L.phOff;
  if ($("phqr").dataset.url !== (phoneCode ? phoneCode.url : "")) { $("phqr").dataset.url = phoneCode ? phoneCode.url : ""; $("phqr").innerHTML = phoneCode ? Qr.svg(phoneCode.url, L.phStart) : ""; }
  $("phaddress").textContent = phoneCode ? `${phoneCode.url.split("#")[0]} · ${L.phWarn} ${p.fingerprint}` : ""; $("phcode").textContent = p.open ? L.phNew : L.phStart; $("phend").hidden = !p.open;
  $("phhelp").hidden = $("phcert").hidden = !p.open; $("phfw").textContent = p.open ? `netsh advfirewall firewall add rule name="TcAgent Web Advisor phone" dir=in action=allow protocol=TCP localport=${p.port} remoteip=localsubnet` : "";
  $("phlist").innerHTML = ""; list.forEach(x => { const d = document.createElement("div"); d.innerHTML = `<span><b>${esc(x.name)}</b> ${esc(x.from)}<br><small>${esc(L.phSeen)} ${esc(new Date(x.seen).toLocaleTimeString(langNow()))}</small></span><button class="btn" type="button">${esc(L.phRemove)}</button>`; d.querySelector("button").onclick = () => phoneDo("/api/phone/remove", { id:x.id }); $("phlist").append(d); });
}
async function phoneDo(path, body) { try { drawPhones(await api(path, body)); } catch (e) { $("phsay").textContent = e.message; } }
function lookAtPhones() { if ($("about").open && health && health.phones) phoneDo("/api/phone"); }
setInterval(lookAtPhones, 1000);
$("phcode").onclick = async () => { phoneFault = ""; try { const before = ((await api("/api/phone")).phones || []).map(x => x.id), r = await api("/api/phone/code", {}); phoneCode = { url:r.url, until:Date.now() + r.seconds * 1000, before }; drawPhones(r); $("phqr").scrollIntoView({ block:"nearest" }); } catch (e) { phoneCode = null; phoneFault = e.message; lookAtPhones(); } };
$("phend").onclick = () => { phoneCode = null; phoneDo("/api/phone/end", {}); };
$("about").onclick = e => { if (e.target === $("about")) $("about").close(); };      // a click beside it

// ------------------------------------------------------------------ chat
let session = null, busy = false, changing = null;      // changing: {name, title} of the view that Change was pressed on
try { session = sessionStorage.getItem("tcagent-session"); } catch { }
function setSession(s) { session = s; try { sessionStorage.setItem("tcagent-session", s); } catch { } }
const newSession = () => setSession([...crypto.getRandomValues(new Uint32Array(4))].join("-").slice(0, 40));
if (!session) newSession();
let turns = 0;                            // questions of this conversation that this page shows
const toServer = (path, s, more) => fetch(path, { method:"POST", keepalive:true, headers:{ "Content-Type":"application/json", "X-TcAgent-Request":"1", ...device }, body:JSON.stringify({ session:s, ...more }) }).catch(() => { });
addEventListener("pagehide", () => toServer("/api/chat/bye", session));        // the chat ends with the page, unless it is loaded again
addEventListener("pageshow", e => { if (e.persisted) refreshHealth(); });
const clearChat = () => { [...$("msgs").children].slice(1).forEach(m => m.remove()); turns = 0; };
function newChat() {
  setChanging(null); toServer("/api/chat/stop", session, { end:true }); added = []; if (busy) { stopping = true; stopped = Promise.resolve({ goesOn:false }); }
  newSession(); clearChat(); showTitle(""); drawConvs(); drawer(false); $("q").focus();
}
$("newchat").onclick = $("cvnew").onclick = $("cvnew2").onclick = newChat;

/** The figure of the agent in front of its answers, the same drawing as in the chat of the IDE (vsbridge/ChatView.cs AgentIcon), with the thought bubbles that rise from
    its hat while it works (class working), and a cloud with the details for the mouse. */
const FIGURE = `<div class="figure"><svg viewBox="0 0 100 100" aria-hidden="true"><g fill="currentColor" opacity=".5"><path d="M16,98C18,86 26,79 36,75L42,86L50,81L58,86L64,75C74,79 82,86 84,98Z"/><path d="M35,44L35,58C35,69 42,76 50,76C58,76 65,69 65,58L65,44" fill="none" stroke="currentColor" stroke-width="3.5" stroke-linejoin="round"/><path d="M33,48.5L67,48.5L67,51.5L65,51.5L65,55C65,58 63.5,60 61,60L56.5,60C54,60 52.5,58 52.5,55L52.5,52.5L47.5,52.5L47.5,55C47.5,58 46,60 43.5,60L39,60C36.5,60 35,58 35,55L35,51.5L33,51.5Z"/><path d="M30,37C30,22 35,11 43,11C46,11 48,14 50,15C52,14 54,11 57,11C65,11 70,22 70,37Z"/></g><path d="M30,31L70,31L70,37L30,37Z" fill="#E0312B" opacity=".9"/><path d="M12,42C12,37.5 28,36 50,36C72,36 88,37.5 88,42C88,44.5 84,45 78,44C70,42.8 60,42.5 50,42.5C40,42.5 30,42.8 22,44C16,45 12,44.5 12,42Z" fill="currentColor" opacity=".5"/></svg><div class="thoughts" aria-hidden="true"><i></i><i></i><i><u></u><u></u><u></u></i></div><div class="cloud"><b>TcAgent</b><span></span></div></div>`;
const withFigure = msg => { msg.insertAdjacentHTML("beforeend", FIGURE); return msg; };
withFigure($("msgs").firstElementChild);

/** The icon in the lower right corner of a long message: back to its beginning. */
const longMessages = new ResizeObserver(all => { for (const { target:m } of all) { m.querySelector(".tostart").hidden = m.offsetHeight - m.querySelector(".foot").offsetHeight <= 180; } });
function withStart(m) {
  const b = document.createElement("button"); b.type = "button"; b.className = "tostart"; b.hidden = true; tip(b, L.toStart);
  b.innerHTML = `<svg viewBox="0 0 20 20" aria-hidden="true"><path d="M5 3h10v1.2H5zM10 6l4.6 4.6-.85.85L10.6 8.3V17H9.4V8.3l-3.15 3.15-.85-.85z"/></svg>`;
  b.onclick = () => { m.tabIndex = -1; m.focus({ preventScroll:true }); m.scrollIntoView({ block:"start" }); m.classList.remove("flash"); void m.offsetWidth; m.classList.add("flash"); };
  const foot = document.createElement("div"); foot.className = "foot"; foot.append(b); m.append(foot); longMessages.observe(m);
}
/** Follows a growing answer only while the end is in view: who reads further up or jumped to a beginning stays there. */
const atEnd = () => { const m = $("msgs"); return m.scrollHeight - m.scrollTop - m.clientHeight < 40; };

function bubble(cls, html) { const d = document.createElement("div"); d.className = "msg " + cls; d.innerHTML = html; withStart(d); if (cls === "bot") withFigure(d); $("msgs").appendChild(d); $("msgs").scrollTop = 1e9; return d; }

$("ask").onsubmit = e => { e.preventDefault(); ask(); };
// ---- earlier questions (arrow up) and saved ones ("/")
let asked = [], at = null, unsent = "", templates = [], offered = [], pick = 0;      // at = place in asked while going through it
try { asked = JSON.parse(store.get("tcagent-asked", "[]")); } catch { }
function remember(text) { asked = asked.filter(x => x !== text).concat(text).slice(-50); at = null; store.set("tcagent-asked", JSON.stringify(asked)); }
function put(text) {
  const q = $("q"); q.value = text; q.focus();
  const m = /\{[^{}]+\}/.exec(text); if (m) q.setSelectionRange(m.index, m.index + m[0].length); else q.setSelectionRange(text.length, text.length);      // {station}: the next key replaces it
}
/** Arrow up in the first line, arrow down in the last one: through the questions asked on this device. */
function earlier(up) {
  const q = $("q");
  if (q.selectionStart !== q.selectionEnd || (up ? q.value.slice(0, q.selectionStart) : q.value.slice(q.selectionStart)).includes("\n")) return false;
  if (up ? !asked.length || at === 0 : at === null) return false;
  if (at === null) { unsent = q.value; at = asked.length; }
  at += up ? -1 : 1;
  if (at >= asked.length) { at = null; put(unsent); } else put(asked[at]);
  return true;
}
async function loadTemplates() { try { templates = (await api("/api/prompts")).prompts; } catch { } }
function suggest() {
  const v = $("q").value, box = $("suggest"), open = v.startsWith("/") && !v.includes("\n");
  box.hidden = !open; if (!open) { offered = []; return; }
  const words = v.slice(1).toLowerCase().split(/\s+/).filter(Boolean);
  offered = templates.map(t => ({ ...t, own:true })).concat([L.ex1, L.ex2, L.ex3, ...(pages.edit ? [L.ex4] : [])].map(x => ({ name:x, text:x })))
    .filter(t => words.every(w => (t.name + " " + t.text).toLowerCase().includes(w)));
  pick = Math.min(pick, Math.max(0, offered.length - 1)); box.innerHTML = offered.length ? "" : `<p class="hint">${esc(L.noTemplates)}</p>`;
  offered.forEach((t, i) => {
    const row = document.createElement("div"); row.className = "sug"; row.id = "sug" + i; row.setAttribute("role", "option"); row.setAttribute("aria-selected", i === pick);
    row.innerHTML = `<span><b>${esc(t.name)}</b><small>${esc(t.own ? t.text : L.example)}</small></span>`; row.onmousedown = e => e.preventDefault(); row.onclick = () => take(i);
    if (t.own && pages.edit) { const x = document.createElement("button"); x.type = "button"; x.className = "iconbtn"; x.textContent = "×"; tip(x, L.del);
      x.onclick = async e => { e.stopPropagation(); try { templates = (await api("/api/prompt/delete", { name:t.name })).prompts; } catch { } suggest(); }; row.append(x); }
    box.append(row);
  });
  if (offered.length) { $("q").setAttribute("aria-activedescendant", "sug" + pick); $("sug" + pick).scrollIntoView({ block:"nearest" }); }
}
function take(i) { const t = offered[i]; if (!t) return; put(t.text); suggest(); }
$("q").oninput = () => { at = null; pick = 0; suggest(); };
$("q").onblur = () => { $("suggest").hidden = true; };
$("q").onfocus = suggest;
// the line above the input box changes its height; the messages keep some room
const inputHeight = Blocks.splitter($("qsplit"), { key:"tcagent-input", min:48, max:() => Math.min($("chat").clientHeight - 260, innerHeight * .6), up:true, get:() => $("q").offsetHeight, set:v => { $("q").style.height = v === null ? "" : v + "px"; } });
inputHeight(); addEventListener("resize", inputHeight);

/** The star on an own question: a name, and it is among the suggestions. */
function starOn(bubble, text) {
  const b = document.createElement("button"); b.type = "button"; b.className = "star"; tip(b, L.keep);
  b.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="m12 3.5 2.6 5.4 5.9.8-4.3 4.1 1 5.9-5.2-2.8-5.2 2.8 1-5.9L3.5 9.7l5.9-.8Z"/></svg>`;
  bubble.prepend(b);
  b.onclick = () => {
    if (bubble.querySelector("form")) return;
    const f = document.createElement("form"); f.className = "keep";
    f.innerHTML = `<input type="text" maxlength="60" aria-label="${esc(L.keepName)}"><button class="btn" type="submit">${esc(L.save)}</button><button class="btn" type="button">${esc(L.cancel)}</button><p role="status"></p>`;
    const i = f.querySelector("input"); i.value = text.replace(/\s+/g, " ").slice(0, 60); f.querySelectorAll("button")[1].onclick = () => f.remove(); i.onkeydown = e => { if (e.key === "Escape") f.remove(); };
    f.onsubmit = async e => { e.preventDefault(); try { templates = (await api("/api/prompt/save", { name:i.value, text })).prompts; f.innerHTML = `<p role="status">${esc(L.kept)}</p>`; b.classList.add("on"); setTimeout(() => f.remove(), 4000); } catch (x) { f.querySelector("p").textContent = x.message; } };
    bubble.append(f); i.focus(); i.select(); f.scrollIntoView({ block:"nearest" });
  };
}
$("q").onkeydown = e => {
  if (e.isComposing) return;
  if (offered.length && !$("suggest").hidden) {
    if (e.key === "ArrowDown" || e.key === "ArrowUp") { e.preventDefault(); pick = (pick + (e.key === "ArrowDown" ? 1 : offered.length - 1)) % offered.length; suggest(); return; }
    if (e.key === "Enter" && !e.shiftKey || e.key === "Tab") { e.preventDefault(); take(pick); return; }
  }
  if (e.key === "Escape") { $("suggest").hidden = true; return; }
  if ((e.key === "ArrowUp" || e.key === "ArrowDown") && !e.shiftKey && !e.ctrlKey && !e.altKey && earlier(e.key === "ArrowUp")) { e.preventDefault(); return; }
  if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); ask(); }
};

/** One question to the chat; every event of the answer goes to on(event). */
async function chatEvents(body, on) {
  if (health && !health.chat) throw new Error(L.chatOff + (health.chatOff || ""));
  const r = await fetch("/api/chat", { method:"POST", headers:{ "Content-Type":"application/json", "X-TcAgent-Request":"1", ...device }, body:JSON.stringify({ session, lang:langNow(), goesOn:turns > 0, ...body }) });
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
  tc_condition:"cond", tc_plc_state:"plant", tc_advisor:"plant", tc_status:"plant", tc_io_vars:"io", tc_docs:"docs" };

let stopping = false, stopped = null;      // stopped: the answer to "stop"; goesOn = the conversation is still there
$("stop").onclick = async () => {
  stopping = true; $("stop").disabled = true;
  stopped = api("/api/chat/stop", { session }).catch(() => ({ goesOn:false }));
};

// ---- messages while the answer is still running: Claude reads them after its current step (#681)
let added = [];         // {id, text, el, accepted}: not read yet
const messageId = () => { const b = crypto.getRandomValues(new Uint8Array(16)); b[6] = b[6] & 15 | 64; b[8] = b[8] & 63 | 128; return [...b].map((x, i) => ([4, 6, 8, 10].includes(i) ? "-" : "") + x.toString(16).padStart(2, "0")).join(""); };
const addedState = (m, t, read) => { const s = m.el.querySelector(".state"); s.textContent = t; s.classList.toggle("read", !!read); };
/** What is not read yet stays at the end, the answer grows above it. */
const unreadLast = () => added.forEach(m => $("msgs").append(m.el));
async function add() {
  const q = $("q"), text = q.value.trim(); if (!text || stopping) return;
  const m = { id:messageId(), text, el:bubble("me", esc(text) + '<span class="state" role="status"></span>'), accepted:false };
  addedState(m, "◌ " + L.addSent); starOn(m.el, text); added.push(m); q.value = ""; remember(text); $("msgs").scrollTop = 1e9;
  m.sent = api("/api/chat/add", { session, id:m.id, text }).then(r => { m.accepted = r.accepted; if (!r.accepted) addedState(m, "◌ " + L.addWaits); }, () => addedState(m, "◌ " + L.addWaits));
}
/** After an answer: what was not read comes next; after Stop it goes back into the input. */
async function addedNext() {
  await Promise.all(added.map(m => m.sent));
  if (busy || !added.length) return;
  const back = stopping || added.some(m => m.accepted) ? added.splice(0) : [];      // accepted and not read: the conversation has ended
  back.forEach(m => m.el.remove());
  if (back.length) { $("q").value = back.map(m => m.text).concat($("q").value.trim() || []).join("\n").slice(0, $("q").maxLength); return; }
  const m = added.shift(); m.el.remove(); ask(m.text);
}
function hints() {
  $("q").placeholder = busy ? L.phAdd : changing ? L.phChange : L.placeholder; $("qhint").textContent = busy ? L.keysAdd : L.keys;
}

/** The next question changes this view; null = the normal chat. */
function setChanging(view) {
  changing = view; $("mode").hidden = !view; $("modetext").textContent = view ? L.changing + " " + view.title : ""; hints();
}
$("endchange").onclick = () => setChanging(null);

/** Keeps the view the chat has described and puts the link to it below the answer. name = the saved view it replaces. */
async function keepView(cards, page, name, check) {
  const note = html => { cards.insertAdjacentHTML("beforeend", html); };
  if (!page || check.errors.length) { note(listOf("bad", L.problems, check.errors)); return; }
  try {
    const before = name && await api("/api/page?name=" + name + "&lang=" + langNow());
    const kept = (await api("/api/page/save", name ? { name, page, overwrite:true } : { page, fresh:true })).saved;
    lastView(kept); await loadPages();
    const a = document.createElement("a"); a.className = "viewlink"; a.href = "/p/" + kept; a.dataset.view = kept;
    a.innerHTML = `<span>${esc(name ? L.viewChanged : L.viewNew)} <b>${esc(plain(page.title))}</b></span><span aria-hidden="true">›</span>`;
    a.onclick = e => { e.preventDefault(); go(kept); }; cards.append(a);
    if (before) {
      const u = document.createElement("button"); u.type = "button"; u.className = "chipbtn"; u.textContent = L.undo; cards.append(u);
      u.onclick = async () => { u.disabled = true; try { await api(before.builtIn ? "/api/page/delete" : "/api/page/save", before.builtIn ? { name } : { name, page:before.page, overwrite:true }); u.textContent = L.undone; await loadPages(); } catch (e) { note(`<p class="x">${esc(e.message)}</p>`); } };
    }
    note(listOf("warn", L.missing, check.missing));
    setChanging(null);
  } catch (e) { note(`<p class="x">${esc(e.message)}</p>`); }
}

/** An order for the engineer below the answer. It is written only when the person presses the button. */
function orderCard(cards, a) {
  const c = document.createElement("div"); c.className = "ordercard";
  c.innerHTML = `<b>${esc(L.orderTitle)}</b><p>${esc(a.finding)}</p><details class="ev order"><summary>${esc(L.orderShow)}</summary><pre>${esc([a.order, a.proposal, (a.evidence || []).map(e => "- " + e).join("\n")].filter(Boolean).join("\n\n"))}</pre></details><div class="bar"><button class="btn primary" type="button">${esc(L.orderGive)}</button><button class="btn" type="button">${esc(L.copy)}</button></div><p role="status"></p>`;
  const [give, copy] = c.querySelectorAll("button"), say = t => { c.querySelector("[role=status]").textContent = t; c.scrollIntoView({ block:"nearest" }); };
  if (!(health && health.project) || health.orders === false) { give.hidden = true; say(L.orderCopyOnly); }
  give.onclick = async () => { give.disabled = true; try { const r = await api("/api/advice", a); say(L.orderGiven + " (" + r.id + ")"); } catch (e) { give.disabled = false; say(e.message); } };
  copy.onclick = () => { copy.textContent = Blocks.copyText(a.order) ? L.copied : L.notCopied; };
  cards.append(c);
}

const THUMB = { up:"M9.80692 3.05725C9.99774 2.26837 10.8793 1.75966 11.6653 2.10609L11.6663 2.10707C11.7751 2.14494 11.8792 2.19572 11.9798 2.2516C12.1526 2.34767 12.3794 2.4998 12.6058 2.7262C13.068 3.18866 13.5018 3.9388 13.5013 5.0797C13.5009 5.72162 13.3683 6.61569 13.2435 7.32187C13.1992 7.57202 13.1524 7.80394 13.1136 7.9996H13.9993C15.881 7.99976 17.2984 9.71267 16.9466 11.5611L16.3226 14.8374C15.8312 17.4174 13.2439 19.0304 10.7112 18.3355L5.15847 16.8111C4.24013 16.5589 3.54505 15.8069 3.3655 14.8716L3.04714 13.2134C2.80129 11.932 3.59011 10.7663 4.64968 10.2193C8.08614 8.44484 9.36751 4.87612 9.80692 3.05725ZM11.2786 3.02698C11.1087 2.94201 10.8383 3.04632 10.7786 3.29163C10.3201 5.18981 8.94346 9.12778 5.10867 11.108C4.3388 11.5054 3.88685 12.2834 4.02859 13.024L4.34695 14.6832C4.45467 15.2443 4.87212 15.6959 5.42312 15.8472L10.9759 17.3706C12.9457 17.9112 14.9578 16.6574 15.3401 14.6509L15.9642 11.3736C16.1985 10.1414 15.2536 8.99976 13.9993 8.9996H12.5013C12.3495 8.9996 12.2055 8.93056 12.1106 8.8121C12.0084 8.68436 11.9835 8.52327 12.0179 8.36679C12.0214 8.35086 12.0269 8.32696 12.0335 8.29648C12.0468 8.23455 12.0662 8.14368 12.0892 8.03183C12.1353 7.80733 12.1967 7.49544 12.2581 7.14805C12.383 6.44156 12.5009 5.62517 12.5013 5.0797C12.5017 4.22134 12.186 3.72069 11.8987 3.43323C11.7503 3.28478 11.6017 3.18677 11.4934 3.12659C11.4396 3.09668 11.3965 3.07665 11.3694 3.06507C11.3566 3.05959 11.3478 3.05517 11.3431 3.05335L11.3392 3.05237C11.3185 3.04524 11.2982 3.03676 11.2786 3.02698Z", down:"M9.8066 16.9403C9.99729 17.7293 10.8789 18.2379 11.665 17.8915L11.666 17.8905C11.699 17.8791 11.7316 17.8662 11.7636 17.8524C11.8186 17.8288 11.8929 17.7941 11.9794 17.746C12.1523 17.6499 12.3791 17.4978 12.6054 17.2714C13.0677 16.8089 13.5015 16.0589 13.5009 14.9179C13.5005 14.2759 13.368 13.3819 13.2431 12.6757C13.1989 12.4254 13.152 12.1937 13.1132 11.998H13.999C15.8808 11.998 17.2983 10.2851 16.9462 8.43649L16.3222 5.16016C15.8308 2.58019 13.2436 0.967127 10.7109 1.66215L5.15818 3.18655C4.23987 3.43871 3.54477 4.19074 3.36522 5.12598L3.04686 6.78417C2.80092 8.06564 3.58979 9.23122 4.6494 9.77828C8.08605 11.5527 9.36718 15.1214 9.8066 16.9403ZM11.2783 16.9706C11.1083 17.0555 10.8378 16.9514 10.7783 16.7059C10.3197 14.8077 8.94338 10.8698 5.10838 8.88961C4.33846 8.49212 3.88647 7.71422 4.0283 6.97362L4.34666 5.31445C4.45439 4.75332 4.87185 4.30171 5.42283 4.1504L10.9755 2.62698C12.9454 2.08635 14.9575 3.34013 15.3398 5.34668L15.9638 8.62399C16.1984 9.85633 15.2535 10.998 13.999 10.998H12.5009C12.3491 10.998 12.2052 11.067 12.1103 11.1855C12.0155 11.3039 11.9795 11.4593 12.0126 11.6074L12.0136 11.6122C12.0145 11.6162 12.0158 11.6229 12.0175 11.6308C12.021 11.6467 12.0266 11.6705 12.0332 11.7011C12.0465 11.763 12.0658 11.8537 12.0888 11.9658C12.135 12.1903 12.1963 12.502 12.2578 12.8495C12.3827 13.5561 12.5006 14.3723 12.5009 14.9179C12.5014 15.7764 12.1857 16.2769 11.8984 16.5643C11.75 16.7128 11.6014 16.8108 11.4931 16.871C11.4229 16.91 11.3492 16.9351 11.2783 16.9706Z" };
const REASONS = ["not correct", "incomplete", "question misunderstood", "hard to understand", "too long", "too slow", "other"];       // Ratings.OperatorReasons

/** The icon that copies the text of an answer, next to the thumbs. */
function copyIcon(box, text) {
  let bar = box.querySelector(".rate"); if (!bar) { bar = document.createElement("div"); bar.className = "rate"; bar.innerHTML = '<span role="status"></span>'; box.querySelector(".foot").prepend(bar); }
  const b = document.createElement("button"), said = bar.querySelector("[role=status]"); b.type = "button"; tip(b, L.copyAnswer);
  b.innerHTML = `<svg viewBox="0 0 20 20" aria-hidden="true"><path d="M7 7H5C3.89543 7 3 7.89543 3 9V15C3 16.1046 3.89543 17 5 17H9C10.1046 17 11 16.1046 11 15H12C12 16.6569 10.6569 18 9 18H5C3.34315 18 2 16.6569 2 15V9C2 7.34315 3.34315 6 5 6H7V7ZM15 2C16.6569 2 18 3.34315 18 5V11C18 12.6569 16.6569 14 15 14H11C9.34315 14 8 12.6569 8 11V5C8 3.34315 9.34315 2 11 2H15ZM11 3C9.89543 3 9 3.89543 9 5V11C9 12.1046 9.89543 13 11 13H15C16.1046 13 17 12.1046 17 11V5C17 3.89543 16.1046 3 15 3H11Z"/></svg>`; said.before(b);
  b.onclick = () => { const t = Blocks.plainOf(text), say = Blocks.copyText(t.plain, t.html) ? L.copied : L.notCopied; said.textContent = say; setTimeout(() => { if (said.textContent === say) said.textContent = ""; }, 2500); };
}

/** Thumb up / down below a finished answer. A thumb down counts at once; the reasons and a comment can follow. */
function rateBar(box, turn, before) {
  const bar = document.createElement("div"), foot = box.querySelector(".foot"), of = session; let now = before || null, form = null;
  bar.className = "rate"; bar.setAttribute("role", "group"); bar.setAttribute("aria-label", L.rate);
  const button = (value, name) => { const b = document.createElement("button"); b.type = "button"; b.innerHTML = `<svg viewBox="0 0 20 20" aria-hidden="true"><path d="${THUMB[value]}"/></svg>`; tip(b, name); b.setAttribute("aria-pressed", "false"); bar.append(b); return b; };
  const up = button("up", L.rateUp), down = button("down", L.rateDown), said = document.createElement("span"); said.setAttribute("role", "status"); bar.append(said); foot.prepend(bar);
  up.setAttribute("aria-pressed", now === "up"); down.setAttribute("aria-pressed", now === "down");
  const send = async (value, more) => {
    up.disabled = down.disabled = true;
    try { await api("/api/rate", { turn, session:of, value, ...more }); now = value === "clear" ? null : value; up.setAttribute("aria-pressed", now === "up"); down.setAttribute("aria-pressed", now === "down"); said.textContent = now ? L.rateThanks : ""; return true; }
    catch (e) { said.textContent = e.message; return false; }
    finally { up.disabled = down.disabled = false; }
  };
  const close = () => { if (form) form.remove(); form = null; };
  up.onclick = () => { close(); send(now === "up" ? "clear" : "up"); };
  down.onclick = async () => { if (now === "down") { close(); send("clear"); } else if (await send("down")) why(); };
  function why() {
    close(); said.textContent = ""; form = document.createElement("form"); form.className = "why";
    form.innerHTML = `<b>${esc(L.rateWhy)}</b><div class="examples">${REASONS.map((r, i) => `<button class="chipbtn" type="button" aria-pressed="false">${esc(L.rateReasons[i])}</button>`).join("")}</div>
      <label>${esc(L.rateBetter)}<textarea rows="2" maxlength="2000"></textarea></label><p class="hint">${esc(L.rateKept)}</p><div class="bar"><button class="btn primary">${esc(L.rateSend)}</button><button class="btn" type="button">${esc(L.rateSkip)}</button></div>`;
    const chips = [...form.querySelectorAll(".chipbtn")];
    chips.forEach(c => c.onclick = () => c.setAttribute("aria-pressed", c.getAttribute("aria-pressed") !== "true"));
    form.onsubmit = async e => { e.preventDefault(); if (await send("down", { reasons:REASONS.filter((r, i) => chips[i].getAttribute("aria-pressed") === "true"), comment:form.querySelector("textarea").value })) close(); };
    form.querySelector(".bar [type=button]").onclick = () => { close(); said.textContent = L.rateThanks; };
    foot.before(form); form.scrollIntoView({ block:"nearest" });
  }
}

async function ask(given) {
  if (busy) { if (!given) add(); return; }
  const text = given || $("q").value.trim();
  if (!text) return;
  busy = true; $("stop").hidden = false; $("stop").disabled = false; stopping = false; stopped = null; hints();
  const me = bubble("me", esc(text)), jobs = [], normal = !changing; let read = false, turn = null, box, body, cards;
  const answerBox = () => { box = bubble("bot", "<div></div>"); body = box.firstChild; cards = document.createElement("div"); cards.className = "cards"; body.after(cards); box.classList.add("working"); unreadLast(); };
  answerBox();
  let answer = "", tools = [], wait = L.thinking, lastLook = 0;       // lastLook: where the text after the last look-up begins
  const since = Date.now(), seconds = () => { const s = Math.round((Date.now() - since) / 1000); return s < 60 ? s + " s" : Math.floor(s / 60) + " min " + s % 60 + " s"; };
  const draw = () => { const follow = atEnd(), open = body.querySelector("details[open]"); body.innerHTML = answerHtml(answer, tools, wait && wait + " (" + seconds() + ")"); if (open) body.querySelector("details").open = true; cloud(); if (follow) $("msgs").scrollTop = 1e9; };
  const cloud = () => { box.querySelector(".cloud b").textContent = wait || "TcAgent"; box.querySelector(".cloud span").textContent = seconds() + " · " + L.lookups + ": " + tools.length; };
  const tick = setInterval(() => { cloud(); const h = box.querySelector(".hint.wait"); if (h && wait) h.textContent = wait + " (" + seconds() + ")"; }, 1000);
  draw(); if (!given) { $("q").value = ""; remember(text); } starOn(me, text); if (!title) showTitle(text); drawConvs(); $("msgs").scrollTop = 1e9; let listed = false;
  try {
    await chatEvents(changing ? { text, change:changing.name } : { text, view:lastView() }, ev => {
      if (!listed) { listed = true; loadConvs(); }
      if (ev.tool === "ads_read" || ev.tool === "tc_condition") read = true;
      if (ev.kind === "turn") turn = ev.id;
      else if (ev.kind === "text") { answer += (answer ? "\n\n" : "") + ev.text; draw(); }
      else if (ev.kind === "tool") { lastLook = answer.length; tools.push(ev.tool + (ev.input ? " " + ev.input : "")); wait = (L.step[STEP[ev.tool]] || L.thinking.replace(/ \.\.\.$/, "")) + " ..."; draw(); }
      else if (ev.kind === "read") {      // the answer goes on below the message Claude has just read
        const m = added.find(x => x.id === ev.id); if (!m) return;
        const now = wait, follow = atEnd(); wait = ""; if (answer || tools.length || cards.firstChild) draw(); else box.remove();
        box.classList.remove("working"); added.splice(added.indexOf(m), 1); $("msgs").append(m.el); addedState(m, "✓ " + L.addRead, true);
        answer = ""; tools = []; lastLook = 0; wait = now; answerBox(); draw(); if (follow) $("msgs").scrollTop = 1e9;
      }
      else if (ev.kind === "fresh") box.insertAdjacentHTML("beforebegin", `<p class="hint">${esc(L.fresh)}</p>`);
      else if (ev.kind === "building") { wait = L.making; draw(); }
      else if (ev.kind === "repair") { wait = L.repairing; draw(); }
      else if (ev.kind === "error") bubble("err", esc(ev.text));
      else if (ev.kind === "advice") orderCard(cards, ev.advice);
      else if (ev.kind === "page") jobs.push(keepView(cards, ev.page, ev.name, ev.check));
    });
    const follow = atEnd(), goesOn = !stopping || (await stopped).goesOn; turns = goesOn ? turns + 1 : 0;
    await Promise.all(jobs);
    if (read && normal && pages.edit && !stopping && !jobs.length && answer) {      // what the answer is based on, as a view with live values
      const b = document.createElement("button"); b.type = "button"; b.className = "chipbtn"; b.textContent = L.buildThis; cards.append(b);
      b.onclick = () => { if (busy) return; b.remove(); setChanging(null); ask(L.buildThisAsk.replace("{q}", () => text.slice(0, 500))); };
    }
    if (normal && pages.edit && health && health.docs && !stopping && !jobs.length && (answer.length > 200 || answer.includes("```tcagent-diagram"))) offerKeep(cards, text, finalPart(answer, lastLook));
    wait = ""; if (stopping) answer += (answer ? "\n\n" : "") + (goesOn ? L.stopped : L.stoppedEnd); if (answer || tools.length || cards.firstChild) draw(); else box.remove();
    if (turn && !stopping) rateBar(box, turn); if (answer) copyIcon(box, finalPart(answer, lastLook)); if (follow) $("msgs").scrollTop = 1e9;
  } catch (e) { box.remove(); me.remove(); if (!given) $("q").value = text; bubble("err", esc(e.message)); }
  finally { clearInterval(tick); wait = ""; cloud(); box.classList.remove("working"); busy = false; $("stop").hidden = true; hints(); $("q").focus(); addedNext(); loadConvs(); }
}

// ------------------------------------------------------------------ the conversations on the left (#697)
let convs = [], title = "", editing = null, working = null, drawerOpen = false;      // editing: {id, what: "name" or "delete"}; working: id being compacted
const narrow = matchMedia("(max-width:820px),(max-height:440px)"), convsOn = () => !health || health.chat;
const say = t => { $("cvsay").textContent = t || ""; };

/** Wide: the bar, or a strip with three icons. Narrow: a drawer over the chat that closes after a choice. */
function convLayout() {
  const on = convsOn(), small = narrow.matches, open = on && (small ? drawerOpen : store.get("tcagent-convs", innerWidth >= 1000 ? "1" : "0") === "1");
  $("convs").hidden = !open; $("cvsplit").hidden = !open || small; $("cvstrip").hidden = !on || open || small; $("cvopen").hidden = $("newchat").hidden = !on || !small; $("cvshade").hidden = !open || !small;
  $("home").classList.toggle("cvwide", open && !small); if (open && !small) convWidth(); else $("convs").style.width = "";
}
const convWidth = Blocks.splitter($("cvsplit"), { key:"tcagent-convs-width", min:200, max:() => Math.min(520, $("home").clientWidth - 420), get:() => $("convs").offsetWidth, set:v => { $("convs").style.width = v === null || narrow.matches ? "" : v + "px"; } });
function drawer(open) { if (!narrow.matches || drawerOpen === open) return; drawerOpen = open; convMenu(); convLayout(); if (open) loadConvs(); (open ? $("cvfold") : $("cvopen")).focus({ preventScroll:true }); }
function fold(open) { if (narrow.matches) { drawer(open); return; } store.set("tcagent-convs", open ? "1" : "0"); convMenu(); convLayout(); (open ? $("cvfold") : $("cvshow")).focus(); }
$("cvfold").onclick = () => fold(false); $("cvshow").onclick = $("cvopen").onclick = () => fold(true); $("cvshade").onclick = () => drawer(false);
$("cvfind").onclick = () => { fold(true); $("cvq").focus(); };
narrow.onchange = () => { drawerOpen = false; convMenu(); convLayout(); }; addEventListener("resize", convLayout);
$("convs").addEventListener("keydown", e => { if (e.key === "Escape" && !editing) drawer(false); });

function convTexts() {
  tip($("cvfold"), L.cvFold); tip($("cvshow"), L.cvShow); tip($("cvopen"), L.cvShow); tip($("cvnew2"), L.newChat); tip($("newchat"), L.newChat); tip($("cvfind"), L.cvSearch); tip($("ctrename"), L.rename);
  $("cvq").placeholder = L.cvSearchHint; showTitle(title); drawConvs();
}
/** The name of the open conversation above the chat; without one the page says what it is for. */
function showTitle(t) { title = t; $("ctitle").textContent = $("ctitle").title = t || L.askTitle; $("ctrename").hidden = !t || !convs.some(c => c.id === session); }

let asking = 0, typing;
async function loadConvs() {
  if (!convsOn()) return;
  const mine = ++asking, q = $("cvq").value.trim();
  try { const r = await api("/api/conversations" + (q ? "?q=" + encodeURIComponent(q) : "")); if (mine !== asking) return; convs = r.conversations; } catch { return; }
  const open = convs.find(c => c.id === session); if (open && !$("chat").querySelector(".cardhead form")) showTitle(open.title);
  if (!editing) drawConvs();
}
$("cvq").oninput = () => { clearTimeout(typing); typing = setTimeout(loadConvs, 250); };
addEventListener("focus", () => loadConvs());

const dayOf = d => new Date(d.getFullYear(), d.getMonth(), d.getDate());
function drawConvs() {
  const list = $("cvlist"), top = list.scrollTop, days = c => Math.round((dayOf(new Date()) - dayOf(new Date(c.used))) / 864e5); let group = "";
  list.innerHTML = convs.length ? "" : `<p class="hint">${esc($("cvq").value.trim() ? L.cvNoHit : L.cvNone)}</p>`;
  for (const c of convs) {
    const n = days(c), g = n <= 0 ? L.cvToday : n === 1 ? L.cvYesterday : n < 7 ? L.cvWeek : L.cvOlder, when = new Date(c.used);
    if (g !== group) { group = g; const h = document.createElement("h3"); h.textContent = g; list.append(h); }
    const row = document.createElement("div"); row.className = "cvrow"; row.dataset.id = c.id; if (c.id === session) row.setAttribute("aria-current", "true"); list.append(row);
    if (editing && editing.id === c.id) { row.append(editing.what === "name" ? nameForm(c.id, c.title) : deleteForm(c)); continue; }
    const time = n <= 1 ? when.toLocaleTimeString(langNow(), { hour:"2-digit", minute:"2-digit" }) : when.toLocaleDateString(langNow(), { day:"2-digit", month:"2-digit", ...(n > 300 ? { year:"numeric" } : {}) });
    row.innerHTML = `<button class="cvitem" type="button"><span>${esc(c.title)}</span><small>${esc(working === c.id ? L.cvCompacting : time)}</small></button><button class="iconbtn" type="button" aria-haspopup="menu"><svg class="fl" viewBox="0 0 20 20" aria-hidden="true"><path d="M5 8.6a1.4 1.4 0 1 1 0 2.8 1.4 1.4 0 0 1 0-2.8ZM10 8.6a1.4 1.4 0 1 1 0 2.8 1.4 1.4 0 0 1 0-2.8ZM15 8.6a1.4 1.4 0 1 1 0 2.8 1.4 1.4 0 0 1 0-2.8Z"/></svg></button>`;
    const [item, more] = row.children; item.title = c.title; tip(more, L.cvMore);
    item.onclick = () => openConv(c.id); more.onclick = e => { e.stopPropagation(); $("cvmenu").dataset.id === c.id ? convMenu() : convMenu(c, more); };
  }
  list.scrollTop = top; const i = list.querySelector("form :is(input,.danger)"); if (i) { i.focus(); if (i.select) i.select(); }
}
const edit = e => { editing = e; drawConvs(); };

/** "…" of an entry; without one it closes. */
function convMenu(c, by) {
  const m = $("cvmenu"); m.hidden = !c; m.innerHTML = ""; delete m.dataset.id; if (!c) return;
  m.dataset.id = c.id;
  const entry = (text, path, off, go) => { const b = document.createElement("button"); b.type = "button"; b.setAttribute("role", "menuitem"); b.disabled = off; b.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${path}"/></svg>`; b.append(text); b.onclick = () => { convMenu(); say(); go(); }; m.append(b); };
  const running = busy && c.id === session || working === c.id;
  entry(L.rename, "M4 20l1-4.5L16.5 4.5a2.1 2.1 0 0 1 3 3L8 19l-4 1ZM14.5 6.5l3 3", false, () => edit({ id:c.id, what:"name" }));
  entry(L.cvCompact, "M12 3v6M9 6.5 12 9.5 15 6.5M12 21v-6M9 17.5 12 14.5 15 17.5M4 12h16", running || !!working, () => compactConv(c.id));
  entry(L.del, "M5 7h14M10 7V4.5h4V7M7 7l.8 12.5h8.4L17 7M10.2 10.5v6M13.8 10.5v6", running, () => edit({ id:c.id, what:"delete" }));
  const r = by.getBoundingClientRect(); m.style.left = Math.max(8, Math.min(r.right - m.offsetWidth, innerWidth - m.offsetWidth - 8)) + "px"; m.style.top = (r.bottom + m.offsetHeight + 8 > innerHeight ? Math.max(8, r.top - m.offsetHeight) : r.bottom) + "px";
  m.querySelector("button").focus({ preventScroll:true });
}
addEventListener("pointerdown", e => { if (!$("cvmenu").hidden && !e.target.closest("#cvmenu,.cvrow .iconbtn")) convMenu(); });
$("cvlist").addEventListener("scroll", () => convMenu(), { passive:true });
$("cvmenu").onkeydown = e => {
  const all = [...$("cvmenu").querySelectorAll("button:enabled")], n = all.indexOf(document.activeElement);
  if (e.key === "Escape") { const id = $("cvmenu").dataset.id; convMenu(); const b = document.querySelector(`.cvrow[data-id="${id}"] .iconbtn`); if (b) b.focus(); e.stopPropagation(); }
  else if (e.key === "ArrowDown" || e.key === "ArrowUp") { e.preventDefault(); all[(n + (e.key === "ArrowDown" ? 1 : all.length - 1)) % all.length].focus(); }
};

function nameForm(id, name, done = () => edit(null)) {
  const f = document.createElement("form"); f.className = "cvform"; f.innerHTML = `<input type="text" maxlength="80" autocomplete="off" aria-label="${esc(L.cvName)}"><button class="btn primary" type="submit">${esc(L.save)}</button><button class="btn" type="button">${esc(L.cancel)}</button>`;
  const i = f.querySelector("input"); i.value = name;
  f.onsubmit = async e => { e.preventDefault(); if (!i.value.trim()) return; try { const r = await api("/api/conversation/rename", { id, title:i.value }); const c = convs.find(x => x.id === id); if (c) c.title = r.title; if (id === session) showTitle(r.title); say(); } catch (x) { say(x.message); } done(); };
  f.querySelector("[type=button]").onclick = done; i.onkeydown = e => { if (e.key === "Escape") { e.stopPropagation(); done(); } };
  return f;
}
$("ctrename").onclick = () => {
  const head = $("ctitle").parentElement; if (head.querySelector("form")) return;
  const f = nameForm(session, title, () => { f.remove(); $("ctitle").hidden = false; showTitle(title); drawConvs(); });
  $("ctitle").hidden = $("ctrename").hidden = true; $("ctitle").after(f); f.querySelector("input").select();
};
function deleteForm(c) {
  const f = document.createElement("form"); f.className = "cvform"; f.innerHTML = `<p><b>${esc(c.title)}</b><br>${esc(L.cvAsk)}</p><button class="btn danger" type="submit">${esc(L.del)}</button><button class="btn" type="button">${esc(L.cancel)}</button>`;
  f.onsubmit = async e => { e.preventDefault(); try { await api("/api/conversation/delete", { id:c.id }); convs = convs.filter(x => x.id !== c.id); if (c.id === session) { newSession(); clearChat(); showTitle(""); } say(); } catch (x) { say(x.message); } edit(null); };
  f.querySelector("[type=button]").onclick = () => edit(null); f.onkeydown = e => { if (e.key === "Escape") { e.stopPropagation(); edit(null); } };
  return f;
}
const compactLine = () => { $("msgs").insertAdjacentHTML("beforeend", `<p class="hint cvline">${esc(L.cvCompacted)}</p>`); $("msgs").scrollTop = 1e9; };
async function compactConv(id) {
  working = id; drawConvs();
  try { await api("/api/conversation/compact", { id, lang:langNow() }); if (id === session) compactLine(); } catch (e) { say(e.message); }
  working = null; loadConvs();
}

/** A saved question with its answer, as it was shown when it was given. */
function showItem(i) {
  if (i.compact) { compactLine(); return; }
  const tools = i.tools || [], views = i.views || [], advice = i.advice || [], answer = i.a || "", shown = answer + (i.stopped ? (answer ? "\n\n" : "") + L.cvStopped : "");
  starOn(bubble("me", esc(i.q || "")), i.q || "");
  if (shown || tools.length || views.length || advice.length) {
    const box = bubble("bot", "<div></div>"), cards = document.createElement("div"); cards.className = "cards"; box.firstChild.innerHTML = answerHtml(shown, tools, ""); box.firstChild.after(cards);
    advice.forEach(a => orderCard(cards, a));
    views.forEach(t => { const p = pages.pages.find(x => x.title === t || x.title === plain(t)); if (!p) return; const a = document.createElement("a"); a.className = "viewlink"; a.href = "/p/" + p.name; a.innerHTML = `<span>${esc(L.viewNew)} <b>${esc(plain(p.title))}</b></span><span aria-hidden="true">›</span>`; a.onclick = e => { e.preventDefault(); go(p.name); }; cards.append(a); });
    if (pages.edit && health && health.docs && !i.stopped && !views.length && (answer.length > 200 || answer.includes("```tcagent-diagram"))) offerKeep(cards, i.q, finalPart(answer, i.look || 0));
    if (i.turn && !i.stopped) rateBar(box, i.turn, i.rating); if (answer) copyIcon(box, finalPart(answer, i.look || 0));
  }
  if (i.error) bubble("err", esc(i.error));
}
/** Shows a saved conversation; the next question goes on with it. */
async function openConv(id, again) {
  if (busy) { say(L.cvBusy); return; }
  if (id === session && !again) { drawer(false); return; }
  let c; try { c = await api("/api/conversation?id=" + encodeURIComponent(id)); } catch (e) { say(e.message); return; }
  if (busy) return;
  say(); setChanging(null); if (id !== session) toServer("/api/chat/bye", session);
  setSession(id); clearChat(); c.items.forEach(showItem); turns = c.items.length; showTitle(c.title || ""); drawConvs(); drawer(false); $("msgs").scrollTop = 1e9;
  if (narrow.matches && c.items.length) $("msgs").lastElementChild.scrollIntoView({ block:"end" });
}

// ------------------------------------------------------------------ voice input: the browser records, TcAgent writes the text
let rec = null;            // {stop(), cancel()} while it records or gets ready
const voiceSays = (t, on) => { $("voice").hidden = !t; $("voice").classList.toggle("on", !!on); $("voicetext").textContent = t || ""; $("voicestop").hidden = false; };
const micProblem = e => e && e.name === "NotFoundError" ? L.micNone : e && e.name === "NotAllowedError" ? (framedOut() ? L.micFrame : L.micDenied) : e.message || String(e);
/** The page around this one decides whether the frame may use the microphone. */
const framedOut = () => { const p = document.permissionsPolicy || document.featurePolicy; return window !== window.top && !!p && !p.allowsFeature("microphone"); };

async function record() {
  if (rec) return;
  if (!window.isSecureContext || !navigator.mediaDevices || !window.MediaRecorder) { voiceSays(L.micInsecure); return; }
  const me = rec = { stop:() => { me.early = true; }, cancel:() => { me.gone = true; } };      // until the microphone is open
  let stream, sound, clock, limit;
  const end = () => { clearInterval(clock); clearTimeout(limit); if (stream) stream.getTracks().forEach(t => t.stop()); if (sound) sound.close().catch(() => { }); if (rec === me) rec = null; $("mic").setAttribute("aria-pressed", "false"); };
  try {
    stream = await navigator.mediaDevices.getUserMedia({ audio:{ channelCount:1, echoCancellation:true, noiseSuppression:true, autoGainControl:true } });
    if (me.gone || me.early) { end(); voiceSays(""); return; }
    api("/api/voice/load", {}).catch(() => { });                       // the model is ready when the person has spoken
    sound = new AudioContext(); const meter = sound.createAnalyser(), wave = new Float32Array(meter.fftSize); sound.createMediaStreamSource(stream).connect(meter);
    const r = new MediaRecorder(stream), parts = [], since = Date.now(); r.ondataavailable = e => parts.push(e.data);
    const done = new Promise(ok => { r.onstop = ok; }); r.start();
    me.stop = () => { if (r.state !== "inactive") r.stop(); }; me.cancel = () => { me.gone = true; me.stop(); };
    stream.getTracks()[0].onended = me.stop; limit = setTimeout(me.stop, (health.voice.maxSeconds || 120) * 1000);
    const show = () => { const s = Math.floor((Date.now() - since) / 1000); meter.getFloatTimeDomainData(wave); $("voicelevel").firstChild.style.width = Math.min(100, Math.max(0, 100 + 20 * Math.log10(Math.max(1e-5, Math.sqrt(wave.reduce((a, x) => a + x * x, 0) / wave.length))) * 1.8)) + "%";
      const t = `${Math.floor(s / 60)}:${String(s % 60).padStart(2, "0")} ${L.micOn}${health.voice && health.voice.leaves ? " " + L.micLeaves : ""}`; if ($("voicetext").textContent !== t) $("voicetext").textContent = t; };
    voiceSays(" ", true); show(); clock = setInterval(show, 100); $("mic").setAttribute("aria-pressed", "true");
    await done; const secs = (Date.now() - since) / 1000; end(); if (me.gone) { voiceSays(""); return; }
    if (secs < .4) { voiceSays(L.mic); return; }
    rec = me; me.stop = () => { }; me.cancel = () => { me.gone = true; voiceSays(""); if (rec === me) rec = null; }; voiceSays(L.micWait);
    const text = await recognised(new Blob(parts, { type:r.mimeType })); if (me.gone) return;
    voiceSays(text ? "" : L.micNothing); if (text) spoken(text);
  } catch (e) { end(); if (!me.gone) voiceSays(micProblem(e)); }
  finally { if (rec === me) rec = null; }
}
/** What the browser recorded, in its own format -> 16 kHz, one channel, 16 bit -> the text. */
async function recognised(blob) {
  const c = new AudioContext({ sampleRate:16000 }); let a; try { a = await c.decodeAudioData(await blob.arrayBuffer()); } finally { c.close().catch(() => { }); }
  const f = a.getChannelData(0), n = Math.min(f.length, 16000 * (health.voice.maxSeconds || 120)), pcm = new DataView(new ArrayBuffer(n * 2));
  for (let i = 0; i < n; i++) pcm.setInt16(i * 2, Math.max(-1, Math.min(1, f[i])) * 32767, true);
  const r = await fetch("/api/voice", { method:"POST", headers:{ "Content-Type":"application/octet-stream", "X-TcAgent-Request":"1" }, body:pcm.buffer }), j = await r.json().catch(() => ({}));
  if (!r.ok) throw new Error(j.error || r.statusText); return j.text;
}
/** The text goes to the cursor of the question; the person sends it, unless the settings say otherwise. */
function spoken(text) {
  const q = $("q"), a = q.selectionStart, before = q.value.slice(0, a), after = q.value.slice(q.selectionEnd);
  const left = before && !/\s$/.test(before) ? " " : "", right = after && !/^\s/.test(after) ? " " : "";
  q.value = (before + left + text + right + after).slice(0, q.maxLength); q.selectionStart = q.selectionEnd = (before + left + text).length; q.dispatchEvent(new Event("input", { bubbles:true }));
  if (health.voice && health.voice.autoSend) ask(); else if (!matchMedia("(pointer:coarse)").matches) q.focus();      // the keyboard of a panel stays away
}
{
  const HOLD = 600; let down = 0;            // pressed since; the release after a longer press ends the recording
  $("mic").onpointerdown = e => { if (e.button) return; e.preventDefault(); if (rec) { down = 0; rec.stop(); return; } down = Date.now(); try { $("mic").setPointerCapture(e.pointerId); } catch { } record(); };
  $("mic").onpointerup = () => { if (down && Date.now() - down > HOLD && $("mic").getAttribute("aria-pressed") === "true" && rec) rec.stop(); down = 0; };      // not while the browser still asks for the permission
  $("mic").onclick = e => { if (e.detail === 0) rec ? rec.stop() : record(); };      // the keyboard
  $("mic").oncontextmenu = e => e.preventDefault();
  $("voicestop").onclick = () => { if (rec) rec.cancel(); voiceSays(""); };
  document.addEventListener("keydown", e => { if (e.key === "Escape" && rec) { rec.cancel(); e.preventDefault(); } });
  addEventListener("pagehide", () => { if (rec) rec.cancel(); });
}

// ------------------------------------------------------------------ the tab Knowledge
const catName = c => c ? c.replaceAll("/", " / ") : L.docNoCat;       // a category is a folder and is called like it
let docList = [], docCat = null;       // the category that is shown, null = all
const when = t => new Date(t).toLocaleString(langNow(), { dateStyle:"short", timeStyle:"short" });
const aiMark = d => d.note ? `<span class="aimark${d.checked ? " done" : ""}">${esc(L.docAi)}, ${esc(d.checked ? L.docChecked : L.docUnchecked)}</span> <span class="hint">${esc(when(d.created))}</span>` : "";
const PEN = '<svg viewBox="0 0 24 24" aria-hidden="true"><path d="M4 20l1-4.5L16.5 4.5a2.1 2.1 0 0 1 3 3L8 19l-4 1ZM14.5 6.5l3 3"/></svg>';

/** The documents by category, or the pages with the words; a click opens one over the page. */
async function showDocs(q) {
  const box = $("dres"); box.innerHTML = `<p class="hint">${esc(q ? L.docReading : L.thinking)}</p>`; $("dcatbar").hidden = true;
  try {
    const r = await api("/api/docs" + (q ? "?q=" + encodeURIComponent(q) : ""));
    if (!q) { docList = r.hits; drawDocs(r.count); return; }
    box.innerHTML = r.hits.length ? "" : `<p>${esc(r.count ? L.docNone : L.docEmpty)}</p>`; r.hits.forEach(h => box.append(docRow(h)));
    if (r.note) box.insertAdjacentHTML("beforeend", `<p class="hint">${esc(r.note)}</p>`);
  } catch (e) { box.innerHTML = `<p class="x">${esc(e.message)}</p>`; }
}
function drawDocs(count) {
  const box = $("dres"), last = c => c === "" ? 1 : 0;
  const cats = [...new Set(docList.map(d => d.category))].sort((a, b) => last(a) - last(b) || a.localeCompare(b)); if (docCat !== null && !cats.includes(docCat)) docCat = null;
  box.innerHTML = docList.length ? "" : `<p>${esc(count ? L.docNone : L.docEmpty)}</p>`; $("dcats").innerHTML = ""; $("dcatbar").hidden = cats.length < 2;
  [null, ...cats].forEach(c => { const b = document.createElement("button"); b.type = "button"; b.className = "chipbtn"; b.textContent = (c === null ? L.docAllCat : catName(c)) + " (" + (c === null ? docList : docList.filter(d => d.category === c)).length + ")"; b.setAttribute("aria-pressed", c === docCat); b.onclick = () => { docCat = c; drawDocs(count); }; $("dcats").append(b); });
  cats.filter(c => docCat === null || c === docCat).forEach(c => { const h = document.createElement("h3"); h.className = "doccat"; h.textContent = catName(c); if (cats.length > 1 || c) box.append(h); docList.filter(d => d.category === c).forEach(d => box.append(docRow(d))); });
}
function docRow(d) {
  const row = document.createElement("div"); row.className = "find";
  row.innerHTML = `<div class="docrow"><div>${Blocks.docLink(encodeURIComponent(d.id), d.page, esc(d.name))} ${aiMark(d)}${d.text ? `<div class="hint">${esc(d.text)}</div>` : ""}</div>${pages.edit && d.note ? `<button type="button" class="iconbtn">${PEN}</button>` : ""}</div>`;
  if (d.note) row.querySelector("a").dataset.note = d.id;
  const b = row.querySelector(".iconbtn"); if (b) { tip(b, L.docEdit); b.onclick = () => { const f = row.querySelector(".keepdoc"); if (f) { f.remove(); return; } docForm(row, d, () => showDocs($("dq").value.trim())); }; }
  return row;
}
/** Name and category of a document. A new one has a text, one that is there has an id. */
function docForm(box, d, done) {
  const f = document.createElement("div"); f.className = "keepdoc"; f.setAttribute("role", "group"); f.setAttribute("aria-label", d.id ? L.docEdit : L.docSave);      // no form: the list lies in one
  const cats = [...new Set([...docList.map(x => x.category).filter(Boolean), ...(d.category ? [d.category] : [])])].sort((a, b) => a.localeCompare(b));
  f.innerHTML = `<label>${esc(L.docTitle)}<input type="text" maxlength="100"></label><label>${esc(L.docCat)}<select>${d.category === "" ? `<option value="">${esc(L.docNoCat)}</option>` : ""}${cats.map(c => `<option value="${esc(c)}">${esc(catName(c))}</option>`).join("")}<option value="*">${esc(L.docCatNew)}</option></select></label><label hidden>${esc(L.docCatName)}<input type="text" maxlength="40"></label>
    <button class="btn primary" type="button">${esc(L.save)}</button><button class="btn" type="button">${esc(L.cancel)}</button>${d.id ? `<button class="btn" type="button">${esc(L.del)}</button>` : ""}<p role="status"></p>`;
  const sel = f.querySelector("select"), fresh = f.querySelector("label[hidden]"), title = f.querySelector("input"), [save, no, del] = f.querySelectorAll("button");
  sel.value = d.category; title.value = d.name;
  sel.onchange = () => { fresh.hidden = sel.value !== "*"; if (!fresh.hidden) fresh.querySelector("input").focus(); };
  const run = async work => { save.disabled = true; try { done(await work(), f); } catch (e) { save.disabled = false; f.querySelector("[role=status]").textContent = e.message; } };
  save.onclick = () => run(() => {
    const category = sel.value === "*" ? fresh.querySelector("input").value.trim() : sel.value;
    return d.id ? api("/api/doc/change", { id:d.id, ...(title.value.trim() !== d.name ? { title:title.value } : {}), ...(category !== d.category ? { category } : {}) }) : api("/api/doc/save", { title:title.value, category, question:d.question, text:d.text });
  });
  no.onclick = () => f.remove();
  if (del) del.onclick = () => { if (del.textContent !== L.delSure) { del.textContent = L.delSure; setTimeout(() => { del.textContent = L.del; }, 4000); return; } run(() => api("/api/doc/delete", { id:d.id })); };
  f.onkeydown = e => { if (e.key === "Escape") f.remove(); else if (e.key === "Enter" && e.target.tagName === "INPUT") { e.preventDefault(); save.click(); } };
  box.append(f); if (!d.id) { title.focus(); title.select(); } f.scrollIntoView({ block:"nearest" });
}
/** What the agent said while it was still looking ("now I check ...") is no part of a document - unless it is the answer already. */
function finalPart(answer, from) {
  const before = answer.slice(0, from), rest = answer.slice(from).trim();
  return !rest || /```|^#{1,4}\s|^\s*\|/m.test(before) || before.length > rest.length ? answer : rest;
}
/** Below an answer: the person keeps it as a document, the agent writes nothing. */
function offerKeep(cards, question, answer) {
  const b = document.createElement("button"); b.type = "button"; b.className = "chipbtn"; b.textContent = L.docSave; cards.append(b);
  const head = /^#{1,4}\s+(.+)$/m.exec(answer), drawing = /```tcagent-diagram[^\n]*\n[\s\S]*?"title"\s*:\s*"([^"\\]+)"/.exec(answer);
  b.onclick = async () => {
    if (cards.querySelector(".keepdoc")) return;
    if (!docList.length) try { docList = (await api("/api/docs")).hits; } catch { }
    docForm(cards, { name:(head ? head[1].replace(/[*`]/g, "") : drawing ? drawing[1] : question).slice(0, 100), category:L.docCatFirst, question, text:answer }, (r, f) => {
      f.remove(); b.remove(); docList = []; $("dres").innerHTML = "";
      cards.insertAdjacentHTML("beforeend", `<a class="viewlink doclink" data-note="${esc(r.id)}" href="/doc/${esc(r.id)}"><span>${esc(L.docKept)} <b>${esc(r.name)}</b> (${esc(catName(r.category))})</span><span aria-hidden="true">›</span></a>`);
      cards.lastChild.scrollIntoView({ block:"nearest" });
    });
  };
}
const sameText = (a, b) => a.replace(/[*`#\s]+/g, " ").trim() === b.replace(/\s+/g, " ").trim();
/** The title is above it already: a first heading with the same words is left out. */
const noteBody = d => { const m = /^\s*#{1,4}\s+(.+)\n?/.exec(d.text); return m && sameText(m[1], d.name) ? d.text.slice(m[0].length) : d.text; };
const noteHtml = d => `<h1>${esc(d.name)}</h1><p>${aiMark(d)}</p>${d.question ? `<p class="hint">${esc(L.docQuestion)} ${esc(d.question)}</p>` : ""}${Blocks.md(noteBody(d))}`;
// ---- the size of a kept document: like paper, a bigger one is moved sideways. A PDF is drawn by pdf.js.
let docSize = Math.min(3, Math.max(.5, +store.get("tcagent-docsize", "1") || 1));
function fitDoc() {
  const box = document.querySelector("#docbox .docpage"), s = box && box.querySelector(".sheet"); if (!s) return;
  s.style.width = Math.min(900, box.clientWidth - 16) + "px"; s.style.zoom = docSize; const b = document.querySelector("#doczoom [data-size=full]"); if (b) b.textContent = Math.round(docSize * 100) + " %";
}
/** x, y: the point of the window that stays where it is. */
function sizeDoc(z, x, y) {
  if (pdf) { pdf.zoom(z, x, y); return; }
  const box = document.querySelector("#docbox .docpage"), s = box && box.querySelector(".sheet"); if (!s) return;
  const r = box.getBoundingClientRect(), old = docSize; x = x === undefined ? r.width / 2 : x - r.left; y = y === undefined ? 0 : y - r.top;
  const left = (box.scrollLeft + x) / old, top = (box.scrollTop + y) / old; docSize = Math.min(3, Math.max(.5, z)); fitDoc();
  box.scrollLeft = left * docSize - x; box.scrollTop = top * docSize - y; store.set("tcagent-docsize", String(docSize));
}
let pdf = null;      // the PDF in the dialog (pdf.js), it has a size of its own
const sizeNow = () => pdf ? pdf.size : docSize;
const stepDoc = up => sizeDoc(Math.round(sizeNow() * (up ? 1.2 : 1 / 1.2) * 20) / 20);
function docZoomButtons() {
  const q = L.seq; $("doczoom").innerHTML = [["out", q.zoomOut, "M5 12h14"], ["full", q.zoomFull], ["in", q.zoomIn, "M5 12h14M12 5v14"]].map(([k, l, p]) => `<button type="button" data-size="${k}" title="${esc(l)}" aria-label="${esc(l)}">${p ? `<svg viewBox="0 0 24 24" aria-hidden="true"><path d="${p}"/></svg>` : ""}</button>`).join("");
  $("doczoom").querySelectorAll("button").forEach(b => { b.onclick = () => b.dataset.size === "full" ? sizeDoc(1) : stepDoc(b.dataset.size === "in"); }); $("doczoom").hidden = false;
}
$("docbox").addEventListener("wheel", e => { if (!e.ctrlKey) return; e.preventDefault(); sizeDoc(sizeNow() * Math.exp(-e.deltaY * .0015), e.clientX, e.clientY); }, { passive:false });
{
  let pinch = null; const two = e => { const [a, c] = e.touches; return { d:Math.hypot(a.clientX - c.clientX, a.clientY - c.clientY) || 1, x:(a.clientX + c.clientX) / 2, y:(a.clientY + c.clientY) / 2 }; };
  $("docbox").addEventListener("touchstart", e => { pinch = e.touches.length === 2 ? { ...two(e), size:sizeNow() } : null; }, { passive:true });
  $("docbox").addEventListener("touchmove", e => { if (!pinch || e.touches.length !== 2) return; e.preventDefault(); const n = two(e); sizeDoc(pinch.size * n.d / pinch.d, n.x, n.y); }, { passive:false });
  ["touchend", "touchcancel"].forEach(k => $("docbox").addEventListener(k, () => { pinch = null; }));
}
window.addEventListener("resize", fitDoc);
let open = null;      // the kept document in the dialog
async function openNote(id) {
  const box = document.createElement("div"); box.className = "docpage"; box.tabIndex = 0; $("docbox").replaceChildren(box);
  try {
    open = await api("/api/doc?id=" + encodeURIComponent(id)); $("docname").textContent = open.name; box.innerHTML = `<div class="sheet">${noteHtml(open)}</div>`; docZoomButtons(); fitDoc();
    $("docpdf").hidden = false; $("docpdf").disabled = false; $("docpdf").textContent = L.docPdf; $("doccheck").hidden = !pages.edit; $("doccheck").textContent = open.checked ? L.docUncheck : L.docCheck;
  } catch (e) { box.innerHTML = `<p class="note bad">${esc(e.message)}</p>`; }
}
$("doccheck").onclick = async () => { const d = open; if (!d) return; try { await api("/api/doc/change", { id:d.id, checked:!d.checked }); await openNote(d.id); if (location.pathname === "/docs") showDocs($("dq").value.trim()); else $("dres").innerHTML = ""; } catch (e) { $("docbox").firstChild.insertAdjacentHTML("afterbegin", `<p class="note bad">${esc(e.message)}</p>`); } };
$("docpdf").onclick = async () => {
  const d = open, b = $("docpdf"); if (!d) return; b.disabled = true; b.textContent = L.docPdfWait;
  const address = "/pdf/" + encodeURIComponent(d.id) + "?lang=" + langNow();
  try {
    const r = await fetch(address); if (!r.ok) throw new Error((await r.json().catch(() => ({}))).error || r.statusText);
    if (open !== d) return;
    b.hidden = $("doccheck").hidden = true; await showFile(d.name + ".pdf", address);
  } catch (e) { b.disabled = false; b.textContent = L.docPdf; $("docbox").firstChild.insertAdjacentHTML("afterbegin", `<p class="note bad">${esc(e.message)}</p>`); }
};
function closePdf() { if (pdf) pdf.close(); pdf = null; $("docpages").hidden = $("docload").hidden = true; }
/** A PDF is drawn here, so two fingers zoom the document and not the HMI, and a phone can show it. All else, and a PDF in a browser that is too old: a frame. */
async function showFile(name, address) {
  $("doczoom").hidden = true; closePdf();
  if (/\.pdf\b/i.test(name)) {
    const box = document.createElement("div"), url = new URL(address, location.href), first = +(/page=(\d+)/.exec(url.hash) || [])[1] || 1; box.className = "docpage"; box.tabIndex = 0; box.innerHTML = `<p class="hint">${esc(L.thinking)}</p>`; $("docbox").replaceChildren(box); url.hash = "";
    try {
      const v = await PdfView.open(box, url.href, first, (n, all, size) => { if (document.activeElement !== $("docpage")) $("docpage").value = n; $("docpages").lastElementChild.textContent = "/ " + all; const b = document.querySelector("#doczoom [data-size=full]"); if (b) b.textContent = Math.round(size * 100) + " %"; });
      if (!box.isConnected) { v.close(); return; }
      pdf = v; docZoomButtons(); sizeDoc(1); if (first > 1) pdf.page(first); $("docload").href = url.href; $("docpages").hidden = $("docload").hidden = false; return;
    } catch (e) { console.warn("PDF: " + e.message); if (!box.isConnected) return; if (navigator.pdfViewerEnabled === false) { box.innerHTML = `<p class="note bad">${esc(e.message)}</p>`; $("docload").href = url.href; $("docload").hidden = false; return; } }
  }
  const f = document.createElement("iframe"); f.title = name; f.src = address; $("docbox").replaceChildren(f);
}
$("docpage").onchange = () => { if (pdf) { pdf.page(+$("docpage").value); $("docpage").blur(); } };
// a document opens over the page: a new window is lost behind an HMI. A Word file is a download, and without a PDF viewer the browser does what it can.
document.addEventListener("click", e => {
  const a = e.target.closest("a.doclink"); if (!a || e.ctrlKey || e.shiftKey || e.metaKey) return;
  const name = a.textContent, note = a.dataset.note || /\.md\b|^[^.]*$/i.test(name) && docList.some(d => d.note && a.pathname === "/doc/" + d.id) && a.pathname.slice(5); if (!note && /\.docx\b/i.test(name)) return;
  e.preventDefault(); open = null; closePdf(); $("doczoom").hidden = $("docpdf").hidden = $("doccheck").hidden = true; $("docname").textContent = note ? "" : name;
  if (note) openNote(note); else showFile(name, a.href);
  if (!$("docview").open) $("docview").showModal(); $("docclose").focus();
});
$("docclose").onclick = () => $("docview").close();
$("docview").onclose = () => { open = null; closePdf(); $("docbox").replaceChildren(); };
/** The PDF with the stickers of the I/Os (io.js). */
function showSheet(address, n) {
  open = null; closePdf(); $("doczoom").hidden = $("docpdf").hidden = $("doccheck").hidden = true; $("docname").textContent = L.ioSheetOf.replace("{n}", n);
  showFile("qr-codes.pdf", address); if (!$("docview").open) $("docview").showModal(); $("docclose").focus();
}
/** /print/<id>: only the document, as the browser of the server prints it. */
async function printPage(id) {
  document.body.classList.add("print"); setLook("light"); const box = document.createElement("div"); box.id = "printbox"; box.className = "docpage"; document.body.append(box);
  try { const d = await api("/api/doc?id=" + encodeURIComponent(id)); document.title = d.name; box.innerHTML = noteHtml(d); } catch (e) { box.textContent = e.message; }
}
$("docs").onsubmit = e => { e.preventDefault(); const q = $("dq").value.trim(); $("dall").hidden = !q; showDocs(q); };
$("dall").onclick = () => { $("dq").value = ""; $("dall").hidden = true; showDocs(""); };

// ------------------------------------------------------------------ the tab Views
let shown = null;       // {name, page, view}
const context = () => ({ t:L, api, health:() => health, open:go,
  ask:async (text, on, about) => { let answer = "", tools = []; await chatEvents({ text, about }, ev => { if (ev.kind === "text") answer += (answer ? "\n\n" : "") + ev.text; else if (ev.kind === "tool") tools.push(ev.tool + (ev.input ? " " + ev.input : "")); else if (ev.kind === "error") throw new Error(ev.text); on(answerHtml(answer, tools, ev.kind === "done" ? "" : L.thinking)); }); } });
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

async function loadPages() { try { pages = await api("/api/pages?lang=" + langNow()); } catch { } drawNav(); drawExamples(); }
const plain = t => String(t ?? "").replace(/\{[a-z][a-z0-9]*\}/g, "").replace(/\s+/g, " ").trim();
const listOf = (cls, head, items) => items && items.length ? `<div class="note ${cls}" style="margin-top:8px">${esc(head)}<ul>${items.slice(0, 12).map(x => `<li>${esc(x)}</li>`).join("")}</ul></div>` : "";
/** The view that was built or opened last: the tab Views opens it, and the chat means it when no other is named. */
const lastView = name => { if (name) store.set("tcagent-view", name); const l = store.get("tcagent-view", ""); return pages.pages.some(p => p.name === l) || name ? l : (pages.pages[0] || { name:"controller" }).name; };

function drawNav() {
  const now = location.pathname; $("navpages").innerHTML = "";
  pages.pages.forEach(p => { const a = document.createElement("a"); a.href = "/p/" + p.name; a.textContent = p.title; if (p.error) a.title = p.error; if (now === a.getAttribute("href")) a.setAttribute("aria-current", "page"); a.onclick = e => { e.preventDefault(); go(p.name); }; $("navpages").append(a); });
  { const a = document.querySelector("#navpages [aria-current]"), list = document.querySelector("aside"); if (a && list.scrollHeight > list.clientHeight + 1) { const r = a.getBoundingClientRect(), l = list.getBoundingClientRect(); if (r.top < l.top || r.bottom > l.bottom) list.scrollTop += r.top - l.top - l.height / 2; } }
  [["tabchat", now === "/"], ["tabdocs", now === "/docs"], ["tabviews", now.startsWith("/p/") || now === "/io"]].forEach(([id, on]) => on ? $(id).setAttribute("aria-current", "page") : $(id).removeAttribute("aria-current"));
  document.body.classList.toggle("noedit", !pages.edit);
  $("tabscan").hidden = !(health && health.io && health.phone);
  $("navio").hidden = !(health && health.io && health.phones && pages.edit); now === "/io" ? $("navio").setAttribute("aria-current", "page") : $("navio").removeAttribute("aria-current");
  $("newjson").hidden = !pages.edit || !health || health.chat;       // with the chat nobody needs it
}
$("tabchat").onclick = e => { e.preventDefault(); if (location.pathname !== "/") go(null); };
$("tabviews").onclick = e => { e.preventDefault(); if (!location.pathname.startsWith("/p/")) go(lastView()); };
$("tabscan").onclick = () => Io.scan();
$("navio").onclick = e => { e.preventDefault(); if (location.pathname !== "/io") go(null, null, "/io"); };
$("tabdocs").onclick = e => { e.preventDefault(); if (location.pathname !== "/docs") go("", null, "/docs"); };

/** The address keeps what embeds the page (embed, look, lang) and the parameters of the page. */
function go(name, params, path) {
  const keep = new URLSearchParams(location.search), q = new URLSearchParams();
  ["embed", "look", "lang"].forEach(k => keep.has(k) && q.set(k, keep.get(k)));
  Object.entries(params || {}).forEach(([k, v]) => q.set(k, v));
  history.pushState(null, "", (path || (name ? "/p/" + name : "/")) + (q.size ? "?" + q : "")); route();
}
window.onpopstate = () => route();

let routing = 0;
async function route() {
  const mine = ++routing, m = /^\/p\/([a-z0-9-]+)$/.exec(location.pathname);
  if (shown) { shown.view.close(); shown = null; }
  Io.close(); const docs = location.pathname === "/docs", io = location.pathname === "/io", key = location.pathname === "/signal" && new URLSearchParams(location.search).get("key"), sig = key ? [0, "@" + key] : /^\/s\/([SK]\d+)$/.exec(location.pathname);
  $("home").hidden = !!m || docs || io || !!sig; $("docs").hidden = !docs; $("views").hidden = !m && !io; $("page").hidden = io; $("iolist").hidden = !io; $("signal").hidden = !sig; drawNav();
  if (io) { document.title = L.ioTitle + " - TcAgent Web Advisor"; Io.show(); return; }
  if (sig) { Io.scanned(sig[1]); return; }
  if (docs) { document.title = L.tabDocs + " - TcAgent Web Advisor"; if (!$("dres").children.length) showDocs(""); return; }
  if (!m) { document.title = "TcAgent Web Advisor"; $("msgs").scrollTop = 1e9; return; }
  renaming(false); arranging(false); $("page").scrollTop = 0;
  ["ptitle", "pparams", "pagebox", "pmsg"].forEach(id => { $(id).innerHTML = ""; }); $("pdelete").textContent = L.del;
  document.querySelectorAll("#page .edit").forEach(b => { b.hidden = true; });
  try {
    const r = await api("/api/page?name=" + m[1] + "&lang=" + langNow()); if (mine !== routing) return;
    const given = new URLSearchParams(location.search), params = firstOptions(r.shown);
    (r.page.params || []).forEach(p => { if (p.options.some(o => o.value === given.get(p.name))) params[p.name] = given.get(p.name); });
    const title = Blocks.fill(r.shown.title, params);
    $("ptitle").textContent = title; document.title = title; if (!document.body.classList.contains("embed")) lastView(m[1]);
    $("pchange").hidden = !pages.edit || !(health && health.chat); $("prename").hidden = $("pdelete").hidden = $("parrange").hidden = !pages.edit || r.builtIn; $("pdesc").hidden = !pages.edit;
    $("pjson").value = JSON.stringify(r.page, null, 2);
    { const b = $("ptranslate"); b.hidden = !pages.edit || !r.translate || !(health && health.chat); b.disabled = false; b.textContent = L.translate; b.title = L.translateHint; }
    paramButtons($("pparams"), r.shown, params, p => go(m[1], p));
    shown = { name:m[1], page:r.page, title:r.shown.title, view:Blocks.mount($("pagebox"), r.shown, params, context()) };
  } catch (e) { if (mine === routing) { $("pagebox").innerHTML = `<p class="note bad">${esc(L.broken + e.message)}</p>`; $("pdelete").hidden = !pages.edit || !pages.pages.some(p => p.name === m[1] && !p.builtIn); } }
}

/** The name is the title. The address stays, so a link or an HMI page that shows the view still finds it. */
function renaming(on) { $("prenameform").hidden = !on; $("ptitle").hidden = $("prename").hidden = on; }
$("prename").onclick = () => { if (!shown) return; $("pname").value = shown.title; $("pname").title = /\{/.test(shown.title) ? L.renameHint : ""; renaming(true); $("pname").focus(); $("pname").select(); };
$("pcancel").onclick = () => renaming(false);
$("pname").onkeydown = e => { if (e.key === "Escape") renaming(false); };
$("prenameform").onsubmit = async e => {
  e.preventDefault(); const title = $("pname").value.trim(); if (!title || !shown) return;
  const { name, page } = shown, now = langNow(), other = page.texts && page.texts[now];      // the name in the language that is shown
  if (await saveShown(page.lang && page.lang !== now && other ? { ...page, texts:{ ...page.texts, [now]:{ ...other, [page.title]:title } } } : { ...page, title })) document.querySelectorAll(".viewlink").forEach(a => { if (a.dataset.view === name) a.querySelector("b").textContent = plain(title); });
};
// ---- the tiles of a view: moved and sized on the page, saved with it
let tiles = null;
function arranging(on) { if (!on) tiles = null; ["pauto", "pstop", "pdone"].forEach(id => { $(id).hidden = !on; }); $("page").classList.toggle("arranging", on); }
$("parrange").onclick = () => { if (!shown) return; tiles = shown.view.arrange(shown.page.blocks); if (!tiles) { $("pmsg").innerHTML = `<p class="note warn">${esc(L.arrangeWide)}</p>`; return; } arranging(true); $("pmsg").innerHTML = `<p class="note info">${esc(L.arrangeHint)}</p>`; };
$("ptranslate").onclick = async () => {
  const b = $("ptranslate"), name = shown && shown.name; if (!name) return; b.disabled = true; b.textContent = L.translating;
  try { await api("/api/page/translate", { name, lang:langNow() }); await loadPages(); if (shown && shown.name === name) await route(); }
  catch (e) { if (shown && shown.name === name) { b.disabled = false; b.textContent = L.translate; $("pmsg").innerHTML = `<p class="note bad">${esc(e.message)}</p>`; } }
};
$("pstop").onclick = () => route();
async function saveTiles(blocks) {
  const before = shown.page; if (!await saveShown({ ...before, blocks })) return;
  $("pmsg").innerHTML = `<p class="note info">${esc(L.arranged)} <button type="button" class="btn">${esc(L.undo)}</button></p>`; $("pmsg").querySelector("button").onclick = () => saveShown(before);
}
$("pdone").onclick = () => { if (tiles) saveTiles(tiles.blocks()); };
$("pauto").onclick = () => { if (shown) saveTiles(shown.page.blocks.map(({ x, y, h, ...b }) => b)); };
async function saveShown(page) {
  try {
    const check = await api("/api/page/check", { page });
    if (check.errors.length) { $("pmsg").innerHTML = listOf("bad", L.problems, check.errors); return false; }
    await api("/api/page/save", { name:shown.name, page, overwrite:true }); await loadPages(); await route();
    $("pmsg").innerHTML = listOf("warn", L.missing, check.missing); return true;
  } catch (e) { $("pmsg").innerHTML = `<p class="note bad">${esc(e.message)}</p>`; return false; }
}
$("papply").onclick = () => { let p; try { p = JSON.parse($("pjson").value); } catch (e) { $("pmsg").innerHTML = listOf("bad", L.problems, [e.message]); return; } saveShown(p); };
$("newjson").onclick = async () => {
  try { const r = await api("/api/page/save", { fresh:true, page:{ format:"tcagent.page/1", title:L.newView, blocks:[{ type:"plc", title:L.plc, w:6 }] } }); await loadPages(); go(r.saved); $("pdesc").open = true; }
  catch (e) { $("pmsg").innerHTML = `<p class="note bad">${esc(e.message)}</p>`; }
};
$("pchange").onclick = () => { const s = shown; if (!s) return; go(null); setChanging({ name:s.name, title:plain(s.title) }); $("q").focus(); };
$("pdelete").onclick = async () => {
  const b = $("pdelete"), name = location.pathname.slice(3); if (b.textContent !== L.delSure) { b.textContent = L.delSure; setTimeout(() => { b.textContent = L.del; }, 4000); return; }
  try { await api("/api/page/delete", { name }); if (changing && changing.name === name) setChanging(null); await loadPages(); go(lastView()); } catch (e) { $("pmsg").innerHTML = `<p class="note bad">${esc(e.message)}</p>`; }
};

// ------------------------------------------------------------------ start
{
  const q = new URLSearchParams(location.search), look = q.get("look");
  document.body.classList.toggle("embed", q.get("embed") === "1");
  setLook(look === "dark" || look === "light" ? look : store.get("tcagent-look", "light") === "dark" ? "dark" : "light");
}
if (location.pathname.startsWith("/print/")) { applyLang(); refreshHealth().then(() => { applyLang(); location.pathname === "/print/stickers" ? Io.print().catch(e => { document.body.textContent = e.message; }) : printPage(location.pathname.slice(7)); }); }
else {
applyLang();
refreshHealth().then(async () => { applyLang(); refreshHealth(); await Promise.all([loadPages(), loadTemplates()]); if (convsOn()) { await loadConvs(); if (convs.some(c => c.id === session)) await openConv(session, true); convLayout(); } if (location.pathname === "/" && health && !health.chat) go(lastView()); else route(); });
setInterval(refreshHealth, 5000);
}
