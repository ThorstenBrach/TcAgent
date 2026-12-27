/* The page of the web Advisor: a tab with the chat and the tools next to it, a tab with the saved views (in the
   code: pages). The building blocks are in blocks.js. SPDX-License-Identifier: MIT */
"use strict";
const T = {
  en: { connecting:"connecting ...", readonly:"READ-ONLY", askTitle:"Ask about the machine", newChat:"New conversation",
    welcome:"Ask in your own words what the machine does or why it does not start. I read the current values and the program, but I cannot change anything. I also build views with live values for you, just say what they should show.",
    question:"Question", placeholder:"Why does the station not start?", send:"Ask", tabWatch:"Live values", tabTrace:"Trace", tabCond:"Condition", tabAdvisor:"Advisor", tabDocs:"Documents", docLabel:"Search the wiring diagram and the manuals", docGo:"Search", docNone:"Nothing found. Try the device tag or the name on the drawing.", docEmpty:"No documents are registered yet (IDE: Knowledge window, tab Reference).", docReading:"searching - the first time takes longer ...",
    searchLabel:"Search signal (name or comment)", signal:"Signal", value:"Value", watchHint:"Search a signal and add it; the values update every half second.",
    traceVars:"Signals (separated by ;)", traceInterval:"Interval ms", traceSeconds:"Duration s", traceStart:"Start trace", traceStop:"Stop", edges:"Edges",
    condText:"Condition (as in the code)", condPou:"POU (optional)", condInst:"Instance (optional)", condGo:"Check", advGo:"Look now",
    roTitle:"Read-only.", roText:"This page cannot change code, values or the PLC state. Questions, traces and saved views are logged.",
    evidence:"What I looked at", thinking:"looking ...", step:{ search:"searching signals", read:"reading values", code:"reading the program", cond:"checking a condition", plant:"checking the plant state", io:"looking at the I/O", docs:"looking in the documents" }, stopAsk:"Stop", stopped:"Stopped. The next question starts a new conversation.", chatOff:"The chat is not available: ", remove:"Remove", runtime:"Runtime", plc:"PLC", project:"Project",
    matches:"project matches PLC", mismatch:"project may not match PLC", nothingWrong:"Nothing is wrong right now.", openFindings:"Open findings", orderShow:"Show the order", orderHint:"For the engineer: it is already in the tab Advisor of the Knowledge window in the IDE.", copy:"Copy", orderTitle:"Order for the engineer", orderGive:"Hand over to engineering", orderGiven:"Handed over. In the IDE: Knowledge window, tab Advisor.", orderCopyOnly:"No project is open here, so it can only be copied.",
    missingFor:"Missing:", and:"and", or:"or", condUnknown:"Unknown: a part cannot be read.", asList:"As a list with the values",
    copied:"copied", notCopied:"copying is not allowed here", result:"Result", blocks:"blocks", samples:"samples", gaps:"gaps", running:"recording ...",
    ex1:"Why does the machine not start?", ex2:"Which faults are active right now?", ex3:"What is the machine doing at the moment?", ex4:"Build a view with the most important values", target:"Target",
    ownLook:"Own look", inputHeight:"Height of the input box", arrange:"Arrange", arrangeDone:"Save", arrangeAuto:"Automatic", arrangeHint:"Drag a tile by its bar, change its size at the corner or choose one.", arrangeWide:"The page is too narrow to arrange the tiles.", arranged:"Saved.", tileMove:"Move", tileSize:"Size", tileSizes:["Small", "Tall", "Medium", "Wide", "Large"], fresh:"The earlier conversation was ended because it was not used. TcAgent does not know the questions above any more.", about:"About the web Advisor", aboutText:"Ask a running machine in plain language and see its values.", version:"Version", author:"Author", close:"Close", chat:"Chat", chatOn:"available", savedViews:"Saved views", templates:"Saved questions", keys:"/ saved questions · ↑ earlier questions · Shift+Enter new line", keep:"Save as a template", keepName:"Name of the template", kept:"saved, type / to get it back", noTemplates:"No saved question fits. The star on a question you have asked saves it.", example:"example",  port:"port", lookups:"Look-ups", tabs:"Areas", tabChat:"Chat", tabViews:"Views", newJson:"New from description (JSON)", newView:"New view", toLight:"Switch to light colours", toDark:"Switch to dark colours", toLang:"Auf Deutsch umschalten",
    changing:"You are changing the view:", phChange:"The pressure larger, and the oil temperature next to it", viewName:"Name of the view", rename:"Rename", renameHint:"The place in curly brackets is filled in with the choice", save:"Save", cancel:"Cancel", json:"Description (JSON)", apply:"Apply", change:"Change in the chat", del:"Delete", delSure:"Really delete?",
    viewNew:"Open the view:", viewChanged:"Changed, open the view:", undo:"Undo the change", undone:"undone", problems:"The view cannot be used yet:",
    missing:"Not found in the PLC (these places stay empty):", making:"building the view ...", repairing:"correcting the view ...", broken:"This view cannot be shown: ",
    seq:{ chain:"Step chain", zoomIn:"Zoom in", zoomOut:"Zoom out", zoomFit:"Fit the whole chain", zoomFull:"Original size", widthOf:"Width of the step details", jump:"goes to", wait:"Waits for", code:"Code", runs:"History", whole:"Show the whole chain", compact:"Compact", explainAll:"Explain the chain", explainStep:"Explain this step", end:"the end", reading:"reading ...", unknown:"state unknown", last:"last", then:"then",
      activeSince:"active for", waitsSince:"waiting for", waitsFor:"Waits for:", goesOn:"Everything is there, it goes on.", several:"one of several conditions, see below", usual:"This step usually takes about {u}, now it is {n}.", usualIs:"Usually", notActive:"This step is not active. The values are those of now.",
      next:"On to", when:" when", back:"jump", met:"fulfilled", notMet:"not yet", noWay:"No transition behind this step.", noneActive:"No step is active.", derived:"Taken from the code of the step; the transition only checks", call:"A part is a call of a function block. Its answer cannot be read, so it is shown as open as long as the step does not go on.",
      action:"Action", entry:"Entry action", exit:"Exit action", actionWhen:"runs in every cycle", entryWhen:"once at the beginning", exitWhen:"once at the end", notText:"Not written as text (ST), see it in the IDE.", noCode:"This step has no action of its own.", codeOff:"The code is switched off in the TcAgent settings, page Web Advisor.", variable:"Variable", meaning:"Meaning",
      noRuns:"Not seen yet since the page began to watch.", runsNote:"Seen since this page watches the chain, read 20 times a second.", mismatch:"The PLC is in step {s}, which the project does not have. Project and PLC do not match.",
      noFlag:"The PLC does not show which step is active. Switch on the flag SFCCurrentStep (declare and use) in the SFC settings of the function block in the IDE and load the program.",
      askAll:"Explain the step chain {c} to me: what does the machine do from start to end, and where is it now?", askStep:"Explain the step {s} to me: what does it do, and when does it go on?", askNow:"Explain the step {s} to me: what does it do, and what is it waiting for right now?" },
    lv_ok:"in range", lv_warn:"outside the range", lv_alarm:"critical", lim_lolo:"critical below", lim_lo:"min", lim_hi:"max", lim_hihi:"critical above", unreadable:"not readable", notInPlc:"not found in the PLC", noBit:"no bit set", last:"last", since:"for",
    more:"More members are not shown.", came:"Came", gone:"Gone", message:"Message", active:"active", evAll:"All", evActive:"Active", evErrors:"Faults", evWarnings:"Warnings", ev_error:"Fault", ev_warning:"Warning", ev_info:"Info",
    noEvents:"No messages.", watching:"Watched since", cycle:"Cycle time", exec:"Execution time", record:"Record", tooMany:"too many signals in this view", lost:"No connection to the PLC, the values are old.", serverLost:"No connection to the web Advisor, the values are old." },
  de: { connecting:"verbinde ...", readonly:"NUR LESEN", askTitle:"Frage zur Maschine", newChat:"Neues Gespräch",
    welcome:"Fragen Sie in Ihren eigenen Worten, was die Maschine tut oder warum sie nicht startet. Ich lese die aktuellen Werte und das Programm, kann aber nichts ändern. Ich baue Ihnen auch Ansichten mit Live-Werten, sagen Sie einfach, was sie zeigen sollen.",
    question:"Frage", placeholder:"Warum startet die Station nicht?", send:"Fragen", tabWatch:"Live-Werte", tabTrace:"Trace", tabCond:"Bedingung", tabAdvisor:"Advisor", tabDocs:"Dokumente", docLabel:"Im Stromlaufplan und in den Handbüchern suchen", docGo:"Suchen", docNone:"Nichts gefunden. Versuche es mit dem Betriebsmittelkennzeichen oder dem Namen auf der Zeichnung.", docEmpty:"Es sind noch keine Dokumente eingetragen (IDE: Knowledge-Fenster, Tab Reference).", docReading:"suche - beim ersten Mal dauert es länger ...",
    searchLabel:"Signal suchen (Name oder Kommentar)", signal:"Signal", value:"Wert", watchHint:"Signal suchen und hinzufügen; die Werte werden jede halbe Sekunde aktualisiert.",
    traceVars:"Signale (getrennt mit ;)", traceInterval:"Intervall ms", traceSeconds:"Dauer s", traceStart:"Trace starten", traceStop:"Stopp", edges:"Flanken",
    condText:"Bedingung (wie im Code)", condPou:"POU (optional)", condInst:"Instanz (optional)", condGo:"Prüfen", advGo:"Jetzt prüfen",
    roTitle:"Nur lesen.", roText:"Diese Seite kann weder Code noch Werte noch den SPS-Zustand ändern. Fragen, Traces und gespeicherte Ansichten werden protokolliert.",
    evidence:"Was ich angesehen habe", thinking:"sehe nach ...", step:{ search:"suche Signale", read:"lese Werte", code:"lese das Programm", cond:"prüfe eine Bedingung", plant:"prüfe den Anlagenzustand", io:"sehe die E/A an", docs:"sehe in den Dokumenten nach" }, stopAsk:"Stopp", stopped:"Gestoppt. Die nächste Frage beginnt ein neues Gespräch.", chatOff:"Der Chat ist nicht verfügbar: ", remove:"Entfernen", runtime:"Runtime", plc:"SPS", project:"Projekt",
    matches:"Projekt passt zur SPS", mismatch:"Projekt passt evtl. nicht zur SPS", nothingWrong:"Gerade ist nichts auffällig.", openFindings:"Offene Befunde", orderShow:"Auftrag anzeigen", orderHint:"Für das Engineering: Er steht in der IDE schon im Knowledge-Fenster, Tab Advisor.", copy:"Kopieren", orderTitle:"Auftrag fürs Engineering", orderGive:"An Engineering geben", orderGiven:"Übergeben. In der IDE: Knowledge-Fenster, Tab Advisor.", orderCopyOnly:"Hier ist kein Projekt offen, deshalb lässt er sich nur kopieren.",
    missingFor:"Es fehlt:", and:"und", or:"oder", condUnknown:"Unbekannt: Ein Teil ist nicht lesbar.", asList:"Als Liste mit den Werten",
    copied:"kopiert", notCopied:"Kopieren ist hier nicht erlaubt", result:"Ergebnis", blocks:"blockiert", samples:"Werte", gaps:"Lücken", running:"zeichne auf ...",
    ex1:"Warum startet die Maschine nicht?", ex2:"Welche Störungen sind gerade aktiv?", ex3:"Was macht die Maschine gerade?", ex4:"Baue eine Ansicht mit den wichtigsten Werten", target:"Ziel",
    ownLook:"Eigenes Aussehen", inputHeight:"Höhe des Eingabefelds", arrange:"Anordnen", arrangeDone:"Speichern", arrangeAuto:"Automatisch", arrangeHint:"Kachel an ihrer Leiste ziehen, die Größe an der Ecke ändern oder auswählen.", arrangeWide:"Die Seite ist zu schmal, um Kacheln anzuordnen.", arranged:"Gespeichert.", tileMove:"Verschieben", tileSize:"Größe", tileSizes:["Klein", "Hoch", "Mittel", "Breit", "Groß"], fresh:"Das frühere Gespräch wurde beendet, weil es nicht mehr benutzt wurde. TcAgent kennt die Fragen darüber nicht mehr.", about:"Über den Web Advisor", aboutText:"Eine laufende Maschine in eigenen Worten fragen und ihre Werte sehen.", version:"Version", author:"Autor", close:"Schließen", chat:"Chat", chatOn:"verfügbar", savedViews:"Gespeicherte Ansichten", templates:"Vorlagen", keys:"/ Vorlagen · ↑ frühere Fragen · Umschalt+Enter neue Zeile", keep:"Als Vorlage speichern", keepName:"Name der Vorlage", kept:"gespeichert, mit / wieder abrufen", noTemplates:"Keine passende Vorlage. Der Stern an einer gestellten Frage speichert sie.", example:"Beispiel",  port:"Port", lookups:"Nachgesehen", tabs:"Bereiche", tabChat:"Chat", tabViews:"Ansichten", newJson:"Neu aus Beschreibung (JSON)", newView:"Neue Ansicht", toLight:"Auf helle Farben umschalten", toDark:"Auf dunkle Farben umschalten", toLang:"Switch to English",
    changing:"Sie ändern die Ansicht:", phChange:"Den Druck größer und daneben die Öltemperatur", viewName:"Name der Ansicht", rename:"Umbenennen", renameHint:"Die Stelle in geschweiften Klammern wird mit der Auswahl gefüllt", save:"Speichern", cancel:"Abbrechen", json:"Beschreibung (JSON)", apply:"Übernehmen", change:"Im Chat ändern", del:"Löschen", delSure:"Wirklich löschen?",
    viewNew:"Ansicht öffnen:", viewChanged:"Geändert, Ansicht öffnen:", undo:"Änderung zurücknehmen", undone:"zurückgenommen", problems:"Die Ansicht ist so noch nicht verwendbar:",
    missing:"In der SPS nicht gefunden (diese Stellen bleiben leer):", making:"baue die Ansicht ...", repairing:"korrigiere die Ansicht ...", broken:"Diese Ansicht kann nicht angezeigt werden: ",
    seq:{ chain:"Schrittkette", zoomIn:"Vergrößern", zoomOut:"Verkleinern", zoomFit:"Ganze Kette einpassen", zoomFull:"Originalgröße", widthOf:"Breite der Schrittdetails", jump:"springt zu", wait:"Wartet auf", code:"Code", runs:"Verlauf", whole:"Ganze Kette zeigen", compact:"Kompakt", explainAll:"Kette erklären lassen", explainStep:"Schritt erklären lassen", end:"das Ende", reading:"lese ...", unknown:"Zustand unbekannt", last:"zuletzt", then:"danach",
      activeSince:"aktiv seit", waitsSince:"wartet seit", waitsFor:"Wartet auf:", goesOn:"Alles ist da, es geht weiter.", several:"eine von mehreren Bedingungen, siehe unten", usual:"Dieser Schritt dauert sonst etwa {u}, jetzt sind es {n}.", usualIs:"Sonst etwa", notActive:"Dieser Schritt ist gerade nicht aktiv. Die Werte sind die von jetzt.",
      next:"Weiter zu", when:", wenn", back:"Sprung", met:"erfüllt", notMet:"noch nicht", noWay:"Hinter diesem Schritt steht keine Transition.", noneActive:"Kein Schritt ist aktiv.", derived:"Aus dem Code des Schritts; die Transition prüft nur", call:"Ein Teil ist der Aufruf eines Bausteins. Seine Antwort ist nicht lesbar, deshalb steht er als offen da, solange der Schritt nicht weitergeht.",
      action:"Aktion", entry:"Eingangsaktion", exit:"Ausgangsaktion", actionWhen:"läuft in jedem Zyklus", entryWhen:"einmal am Anfang", exitWhen:"einmal am Ende", notText:"Nicht als Text (ST) geschrieben, bitte in der IDE ansehen.", noCode:"Dieser Schritt hat keine eigene Aktion.", codeOff:"Der Code ist in den TcAgent Settings, Seite Web Advisor, ausgeschaltet.", variable:"Variable", meaning:"Bedeutung",
      noRuns:"Noch nicht gesehen, seit die Seite zusieht.", runsNote:"Gesehen, seit diese Seite die Kette beobachtet, 20-mal pro Sekunde gelesen.", mismatch:"Die SPS ist im Schritt {s}, den das Projekt nicht hat. Projekt und SPS passen nicht zusammen.",
      noFlag:"Die SPS zeigt nicht, welcher Schritt aktiv ist. Schalte in der IDE in den SFC-Einstellungen des Bausteins das Flag SFCCurrentStep ein (deklarieren und verwenden) und lade das Programm.",
      askAll:"Erkläre mir die Schrittkette {c}: Was macht die Maschine vom Anfang bis zum Ende, und wo steht sie jetzt?", askStep:"Erkläre mir den Schritt {s}: Was macht er, und wann geht es weiter?", askNow:"Erkläre mir den Schritt {s}: Was macht er, und worauf wartet er gerade?" },
    lv_ok:"im Bereich", lv_warn:"außerhalb des Bereichs", lv_alarm:"kritisch", lim_lolo:"kritisch unter", lim_lo:"min.", lim_hi:"max.", lim_hihi:"kritisch über", unreadable:"nicht lesbar", notInPlc:"in der SPS nicht gefunden", noBit:"kein Bit gesetzt", last:"letzte", since:"seit",
    more:"Weitere Elemente werden nicht gezeigt.", came:"Gekommen", gone:"Gegangen", message:"Meldung", active:"aktiv", evAll:"Alle", evActive:"Aktiv", evErrors:"Störungen", evWarnings:"Warnungen", ev_error:"Störung", ev_warning:"Warnung", ev_info:"Info",
    noEvents:"Keine Meldungen.", watching:"Beobachtet seit", cycle:"Zykluszeit", exec:"Rechenzeit", record:"Aufzeichnen", tooMany:"zu viele Signale in dieser Ansicht", lost:"Keine Verbindung zur SPS, die Werte sind alt.", serverLost:"Keine Verbindung zum Web Advisor, die Werte sind alt." }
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
  tip($("aboutbtn"), L.about); drawAbout(); tip($("prename"), L.rename); setChanging(changing); drawExamples();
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

$("langbtn").onclick = async () => {
  lang = langNow() === "de" ? "en" : "de"; store.set("tcagent-lang", lang);
  const q = new URLSearchParams(location.search); q.delete("lang"); history.replaceState(null, "", location.pathname + (q.size ? "?" + q : ""));
  applyLang(); refreshHealth(); await loadPages();
  if (location.pathname !== "/") route();
};

async function refreshHealth() {
  try {
    health = await api("/api/health?s=" + session);
    const ok = s => s === "Run", part = (good, text) => `<span><span class="dot ${good ? "ok" : "bad"}"></span>${esc(text)}</span>`, code = health.code || "";
    $("status").innerHTML = `<span>${esc(L.target)} <b>${esc(health.target)}</b></span>` + part(ok(health.runtime), `${L.runtime} ${health.runtime}`) + ((health.plcs || []).length > 1 ? health.plcs.map(p => part(ok(p.state), `${p.name || L.plc + " " + p.port} ${p.state}`)).join("") : part(ok(health.plc), `${L.plc} ${health.plc}`)) +
      (health.project ? `<span>${esc(L.project)} <b>${esc(health.project)}</b></span>` : "") + (code.startsWith("CODE MAY NOT MATCH") ? part(false, L.mismatch) : code.startsWith("the project matches") ? part(true, L.matches) : "");
    $("status").title = code;
    $("tabdocs").hidden = !health.docs;
    showStyle(health.style);
    $("ver").textContent = "TcAgent " + health.version;
    drawAbout();
  } catch (e) { $("status").textContent = e.message; }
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
  if (style) rows.push([L.ownLook, style.error || style.file]);
  $("aboutrows").innerHTML = rows.map(([k, v]) => `<tr><th scope="row">${esc(k)}</th><td>${esc(v)}</td></tr>`).join("");
}
$("aboutbtn").onclick = () => { drawAbout(); $("about").showModal(); };
$("about").onclick = e => { if (e.target === $("about")) $("about").close(); };      // a click beside it

// ------------------------------------------------------------------ chat
let session = null, changing = null;      // changing: {name, title} of the view that Change was pressed on
try { session = sessionStorage.getItem("tcagent-session"); } catch { }
function newSession() { const s = [...crypto.getRandomValues(new Uint32Array(4))].join("-").slice(0, 40); try { sessionStorage.setItem("tcagent-session", s); } catch { } return s; }
session ||= newSession();
let turns = 0;                            // questions of this conversation that this page shows
const toServer = (path, s) => fetch(path, { method:"POST", keepalive:true, headers:{ "Content-Type":"application/json", "X-TcAgent-Request":"1" }, body:JSON.stringify({ session:s }) }).catch(() => { });
addEventListener("pagehide", () => toServer("/api/chat/bye", session));        // the chat ends with the page, unless it is loaded again
addEventListener("pageshow", e => { if (e.persisted) refreshHealth(); });
$("newchat").onclick = () => { setChanging(null); toServer("/api/chat/stop", session); turns = 0; session = newSession(); $("msgs").querySelectorAll(".msg:not(:first-child)").forEach(m => m.remove()); };

/** The figure of the agent in front of its answers, the same drawing as in the chat of the IDE (vsbridge/ChatView.cs AgentIcon), with the thought bubbles that rise from
    its hat while it works (class working), and a cloud with the details for the mouse. */
const FIGURE = `<div class="figure"><svg viewBox="0 0 100 100" aria-hidden="true"><g fill="currentColor" opacity=".5"><path d="M16,98C18,86 26,79 36,75L42,86L50,81L58,86L64,75C74,79 82,86 84,98Z"/><path d="M35,44L35,58C35,69 42,76 50,76C58,76 65,69 65,58L65,44" fill="none" stroke="currentColor" stroke-width="3.5" stroke-linejoin="round"/><path d="M33,48.5L67,48.5L67,51.5L65,51.5L65,55C65,58 63.5,60 61,60L56.5,60C54,60 52.5,58 52.5,55L52.5,52.5L47.5,52.5L47.5,55C47.5,58 46,60 43.5,60L39,60C36.5,60 35,58 35,55L35,51.5L33,51.5Z"/><path d="M30,37C30,22 35,11 43,11C46,11 48,14 50,15C52,14 54,11 57,11C65,11 70,22 70,37Z"/></g><path d="M30,31L70,31L70,37L30,37Z" fill="#E0312B" opacity=".9"/><path d="M12,42C12,37.5 28,36 50,36C72,36 88,37.5 88,42C88,44.5 84,45 78,44C70,42.8 60,42.5 50,42.5C40,42.5 30,42.8 22,44C16,45 12,44.5 12,42Z" fill="currentColor" opacity=".5"/></svg><div class="thoughts" aria-hidden="true"><i></i><i></i><i><u></u><u></u><u></u></i></div><div class="cloud"><b>TcAgent</b><span></span></div></div>`;
const withFigure = msg => { msg.insertAdjacentHTML("beforeend", FIGURE); return msg; };
withFigure($("msgs").firstElementChild);

function bubble(cls, html) { const d = document.createElement("div"); d.className = "msg " + cls; d.innerHTML = html; if (cls === "bot") withFigure(d); $("msgs").appendChild(d); $("msgs").scrollTop = 1e9; return d; }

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
  const r = await fetch("/api/chat", { method:"POST", headers:{ "Content-Type":"application/json", "X-TcAgent-Request":"1" }, body:JSON.stringify({ session, lang:langNow(), goesOn:turns > 0, ...body }) });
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

let stopping = false;
$("stop").onclick = async () => {
  stopping = true; $("stop").disabled = true;
  turns = 0; try { await api("/api/chat/stop", { session }); } catch { }
};

/** The next question changes this view; null = the normal chat. */
function setChanging(view) {
  changing = view; $("mode").hidden = !view; $("modetext").textContent = view ? L.changing + " " + view.title : ""; $("q").placeholder = view ? L.phChange : L.placeholder;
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
  if (!(health && health.project)) { give.hidden = true; say(L.orderCopyOnly); }
  give.onclick = async () => { give.disabled = true; try { const r = await api("/api/advice", a); say(L.orderGiven + " (" + r.id + ")"); } catch (e) { give.disabled = false; say(e.message); } };
  copy.onclick = async () => { try { await navigator.clipboard.writeText(a.order); copy.textContent = L.copied; } catch { copy.textContent = L.notCopied; } };
  cards.append(c);
}

async function ask() {
  const text = $("q").value.trim();
  if (!text || $("send").disabled) return;
  $("send").disabled = true; $("send").hidden = true; $("stop").hidden = false; $("stop").disabled = false; stopping = false;
  const me = bubble("me", esc(text)), box = bubble("bot", "<div></div>"), body = box.firstChild, cards = document.createElement("div"), jobs = [];
  cards.className = "cards"; body.after(cards); box.classList.add("working");
  let answer = "", tools = [], wait = L.thinking;
  const since = Date.now(), seconds = () => { const s = Math.round((Date.now() - since) / 1000); return s < 60 ? s + " s" : Math.floor(s / 60) + " min " + s % 60 + " s"; };
  const draw = () => { const open = body.querySelector("details[open]"); body.innerHTML = answerHtml(answer, tools, wait && wait + " (" + seconds() + ")"); if (open) body.querySelector("details").open = true; cloud(); $("msgs").scrollTop = 1e9; };
  const cloud = () => { box.querySelector(".cloud b").textContent = wait || "TcAgent"; box.querySelector(".cloud span").textContent = seconds() + " · " + L.lookups + ": " + tools.length; };
  const tick = setInterval(() => { cloud(); const h = box.querySelector(".hint.wait"); if (h && wait) h.textContent = wait + " (" + seconds() + ")"; }, 1000);
  draw(); $("q").value = ""; remember(text); starOn(me, text);
  try {
    await chatEvents(changing ? { text, change:changing.name } : { text, view:lastView() }, ev => {
      if (ev.kind === "text") { answer += (answer ? "\n\n" : "") + ev.text; draw(); }
      else if (ev.kind === "tool") { tools.push(ev.tool + (ev.input ? " " + ev.input : "")); wait = (L.step[STEP[ev.tool]] || L.thinking.replace(/ \.\.\.$/, "")) + " ..."; draw(); }
      else if (ev.kind === "fresh") box.insertAdjacentHTML("beforebegin", `<p class="hint">${esc(L.fresh)}</p>`);
      else if (ev.kind === "building") { wait = L.making; draw(); }
      else if (ev.kind === "repair") { wait = L.repairing; draw(); }
      else if (ev.kind === "error") bubble("err", esc(ev.text));
      else if (ev.kind === "advice") orderCard(cards, ev.advice);
      else if (ev.kind === "page") jobs.push(keepView(cards, ev.page, ev.name, ev.check));
    });
    if (!stopping) turns++;
    await Promise.all(jobs); wait = ""; if (stopping) answer += (answer ? "\n\n" : "") + L.stopped; if (answer || tools.length || cards.firstChild) draw(); else box.remove();
  } catch (e) { box.remove(); me.remove(); $("q").value = text; bubble("err", esc(e.message)); }
  finally { clearInterval(tick); wait = ""; cloud(); box.classList.remove("working"); $("send").disabled = false; $("send").hidden = false; $("stop").hidden = true; $("q").focus(); }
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
    $("cres").innerHTML = Blocks.gatesHtml(r, L, $("cres").clientWidth) + `<details class="ev"><summary>${esc(L.asList)}</summary>` + Blocks.conditionHtml(r, L) + (ops ? `<table style="margin-top:10px"><tbody>${ops}</tbody></table>` : "") + "</details>";
  } catch (e) { $("cres").textContent = e.message; }
};
$("ago").onclick = async () => {
  $("ares").innerHTML = `<p class="hint">${esc(L.thinking)}</p>`;
  try { Blocks.advisorInto($("ares"), await api("/api/advisor"), L); } catch (e) { $("ares").textContent = e.message; }
};

/** The reference documents: all of them, or the pages with the words; a click opens the page in the browser. */
async function showDocs(q) {
  const box = $("dres"); box.innerHTML = `<p class="hint">${esc(q ? L.docReading : L.thinking)}</p>`;
  try {
    const r = await api("/api/docs" + (q ? "?q=" + encodeURIComponent(q) : ""));
    box.innerHTML = (r.hits.length ? r.hits.map(h => `<div class="find">${Blocks.docLink(encodeURIComponent(h.id), h.page, esc(h.name))}${h.text ? `<div class="hint">${esc(h.text)}</div>` : ""}</div>`).join("") : `<p>${esc(r.count ? L.docNone : L.docEmpty)}</p>`) + (r.note ? `<p class="hint">${esc(r.note)}</p>` : "");
  } catch (e) { box.innerHTML = `<p class="x">${esc(e.message)}</p>`; }
}
$("p-docs").onsubmit = e => { e.preventDefault(); showDocs($("dq").value.trim()); };
$("tabdocs").addEventListener("click", () => { if (!$("dres").children.length) showDocs(""); });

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
  [["tabchat", now === "/"], ["tabviews", now !== "/"]].forEach(([id, on]) => on ? $(id).setAttribute("aria-current", "page") : $(id).removeAttribute("aria-current"));
  document.body.classList.toggle("noedit", !pages.edit);
  $("newjson").hidden = !pages.edit || !health || health.chat;       // with the chat nobody needs it
}
$("tabchat").onclick = e => { e.preventDefault(); if (location.pathname !== "/") go(null); };
$("tabviews").onclick = e => { e.preventDefault(); if (location.pathname === "/") go(lastView()); };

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
  $("home").hidden = !!m; $("views").hidden = !m; drawNav();
  if (!m) { document.title = "TcAgent Web Advisor"; startStream(); $("msgs").scrollTop = 1e9; return; }
  stopStream(); renaming(false); arranging(false); $("page").scrollTop = 0;
  ["ptitle", "pparams", "pagebox", "pmsg"].forEach(id => { $(id).innerHTML = ""; }); $("pdelete").textContent = L.del;
  document.querySelectorAll("#page .edit").forEach(b => { b.hidden = true; });
  try {
    const r = await api("/api/page?name=" + m[1] + "&lang=" + langNow()); if (mine !== routing) return;
    const given = new URLSearchParams(location.search), params = firstOptions(r.page);
    (r.page.params || []).forEach(p => { if (p.options.some(o => o.value === given.get(p.name))) params[p.name] = given.get(p.name); });
    const title = Blocks.fill(r.page.title, params);
    $("ptitle").textContent = title; document.title = title; if (!document.body.classList.contains("embed")) lastView(m[1]);
    $("pchange").hidden = !pages.edit || !(health && health.chat); $("prename").hidden = $("pdelete").hidden = $("parrange").hidden = !pages.edit || r.builtIn; $("pdesc").hidden = !pages.edit;
    $("pjson").value = JSON.stringify(r.page, null, 2);
    paramButtons($("pparams"), r.page, params, p => go(m[1], p));
    shown = { name:m[1], page:r.page, view:Blocks.mount($("pagebox"), r.page, params, context()) };
  } catch (e) { if (mine === routing) { $("pagebox").innerHTML = `<p class="note bad">${esc(L.broken + e.message)}</p>`; $("pdelete").hidden = !pages.edit || !pages.pages.some(p => p.name === m[1] && !p.builtIn); } }
}

/** The name is the title. The address stays, so a link or an HMI page that shows the view still finds it. */
function renaming(on) { $("prenameform").hidden = !on; $("ptitle").hidden = $("prename").hidden = on; }
$("prename").onclick = () => { if (!shown) return; $("pname").value = shown.page.title; $("pname").title = /\{/.test(shown.page.title) ? L.renameHint : ""; renaming(true); $("pname").focus(); $("pname").select(); };
$("pcancel").onclick = () => renaming(false);
$("pname").onkeydown = e => { if (e.key === "Escape") renaming(false); };
$("prenameform").onsubmit = async e => {
  e.preventDefault(); const title = $("pname").value.trim(); if (!title || !shown) return;
  const name = shown.name;
  if (await saveShown({ ...shown.page, title })) document.querySelectorAll(".viewlink").forEach(a => { if (a.dataset.view === name) a.querySelector("b").textContent = plain(title); });
};
// ---- the tiles of a view: moved and sized on the page, saved with it
let tiles = null;
function arranging(on) { if (!on) tiles = null; ["pauto", "pstop", "pdone"].forEach(id => { $(id).hidden = !on; }); $("page").classList.toggle("arranging", on); }
$("parrange").onclick = () => { if (!shown) return; tiles = shown.view.arrange(); if (!tiles) { $("pmsg").innerHTML = `<p class="note warn">${esc(L.arrangeWide)}</p>`; return; } arranging(true); $("pmsg").innerHTML = `<p class="note info">${esc(L.arrangeHint)}</p>`; };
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
$("pchange").onclick = () => { const s = shown; if (!s) return; go(null); setChanging({ name:s.name, title:plain(s.page.title) }); $("q").focus(); };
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
applyLang();
refreshHealth().then(async () => { applyLang(); refreshHealth(); await Promise.all([loadPages(), loadTemplates()]); route(); });
setInterval(refreshHealth, 5000);
