// The settings of TcAgent in one place: every TCAGENT_ variable a person may set, with its page in the settings window, type,
// values, default and a text in English and German. The settings window (vsbridge/SettingsWindow.cs) is built from it, the
// command line (TcAgent.exe settings) reads and writes with it, and a test checks that every variable the code reads is here -
// so a new setting cannot be forgotten in the window or the documentation.
//
// Where a value comes from: default · settings.json "env" (%LOCALAPPDATA%\TcAgent, written by the window) · the environment of
// Windows or an MCP configuration (wins over settings.json; the window shows it and cannot change it).
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public sealed record Setting(string Key, string Page, string Type, string Default, string[] Values,
                             string Label, string LabelDe, string Description, string DescriptionDe, bool Restart = false)
{
    /// <summary>Plain words for the values (en, de), same order as Values.</summary>
    public (string En, string De)[] ValueLabels { get; init; }

    /// <summary>Read only from settings.json and the Windows environment variables - an MCP configuration (which a project can
    /// bring along) does not count, so it is neither shown as "set from outside" nor copied into the clients' configurations.</summary>
    public bool UserOnly { get; init; }
}

public static class SettingsSchema
{
    /// <summary>Pages of the window, in order: id, English, German.</summary>
    public static readonly (string Id, string En, string De)[] Pages =
    {
        ("general", "General and mode", "Allgemein und Modus"),
        ("targets", "Target systems", "Zielsysteme"),
        ("gates", "Gates and confirmations", "Gates und Bestätigungen"),
        ("coding", "Code style", "Codestil"),
        ("knowledge", "Knowledge and levels", "Wissen und Ebenen"),
        ("search", "Web search", "Websuche"),
        ("localmodel", "Local model", "Lokales Modell"),
        ("webadvisor", "Web Advisor", "Web Advisor"),
        ("proxy", "Proxy", "Proxy"),
        ("advanced", "Advanced", "Erweitert"),
    };

    // on/off switches: "0" switches off, nothing (or anything else) is on
    static readonly string[] OnOff = { "1", "0" };
    static readonly (string, string)[] OnOffLabels = { ("on", "an"), ("off", "aus") };

    public static readonly Setting[] All =
    {
        // ---------------------------------------------------------------- general
        new("TCAGENT_MODE", "general", "choice", "agent", new[] { "agent", "propose", "ask" },
            "What the agent may do", "Was der Agent darf",
            "agent: change the project and, on allowed targets, the runtime · propose: code changes only as a diff, nothing is changed · ask: read only",
            "agent: Projekt ändern und auf freigegebenen Zielen die Runtime · propose: Code-Änderungen nur als Diff, nichts wird geändert · ask: nur lesen")
        { ValueLabels = new[] { ("change (agent)", "ändern (Agent)"), ("propose only", "nur vorschlagen"), ("read only", "nur lesen") } },
        new("TCAGENT_READONLY", "general", "choice", "", new[] { "", "1" },
            "Read only (older spelling)", "Nur lesen (alte Schreibweise)",
            "1 = the same as mode 'read only'. Kept for older configurations - use the mode above.",
            "1 = wie Modus „nur lesen“. Für ältere Konfigurationen - besser den Modus oben verwenden.")
        { ValueLabels = new[] { ("not set", "nicht gesetzt"), ("read only", "nur lesen") } },
        new("TCAGENT_AUDIT", "general", "path", @"%LOCALAPPDATA%\TcAgent\audit.jsonl", null,
            "Audit log", "Audit-Log",
            "File of the audit log: one line per changing call.", "Datei des Audit-Logs: eine Zeile pro ändernden Aufruf.", Restart: true),
        new("TCAGENT_JOB_WAIT", "general", "number", "45", null,
            "Wait for decisions (s)", "Auf Entscheidungen warten (s)",
            "Seconds tc_refactor apply/result waits for your decisions before it returns the progress.",
            "Sekunden, die tc_refactor apply/result auf deine Entscheidungen wartet, bevor es den Fortschritt meldet."),
        new("TCAGENT_ASK_WAIT", "general", "number", "0", null,
            "Questions valid for (s)", "Fragen gültig für (s)",
            "Seconds you have to answer a question card; the countdown is in its lower right corner, a click on it starts the time again. In that time the answer always counts, even if the agent has already ended its turn. 0 = questions never expire and show no countdown.",
            "Sekunden, die du für die Antwort auf eine Fragekarte hast; der Countdown steht unten rechts auf der Karte, ein Klick darauf startet die Zeit neu. In dieser Zeit zählt die Antwort immer, auch wenn der Agent seinen Auftrag schon beendet hat. 0 = Fragen laufen nie ab und zeigen keinen Countdown."),
        new("TCAGENT_PATHS", "general", "choice", "readable", new[] { "readable", "raw" },
            "Tree paths shown as", "Baumpfade anzeigen als",
            "How the TcAgent Chat shows TwinCAT tree paths: readable 'PLC › Machine › POUs › ConveyorFB' (cards with a clickable breadcrumb) or raw 'TIPC^Machine^Machine Project^POUs^ConveyorFB'. Tools, logs and Copy always keep the raw path.",
            "Wie der TcAgent Chat TwinCAT-Baumpfade zeigt: lesbar „PLC › Machine › POUs › ConveyorFB“ (Karten mit klickbarer Breadcrumb) oder roh „TIPC^Machine^Machine Project^POUs^ConveyorFB“. Tools, Logs und Kopieren behalten immer den rohen Pfad.")
        { ValueLabels = new[] { ("readable", "lesbar"), ("raw (^)", "roh (^)") }, UserOnly = true },

        // ---------------------------------------------------------------- targets
        new("TCAGENT_ALLOW_TARGETS", "targets", "text", "local", null,
            "Allowed by configuration", "Freigabe per Konfiguration",
            "AMS Net IDs the agent may always write to (separated by comma or semicolon; local = this PC). For pipelines and MCP configurations - in the window, release targets in the list above instead.",
            "AMS Net IDs, auf die der Agent immer schreiben darf (mit Komma oder Semikolon getrennt; local = dieser PC). Für Pipelines und MCP-Konfigurationen - im Fenster besser oben in der Liste freigeben."),

        // ---------------------------------------------------------------- gates
        new("TCAGENT_CONFIRM", "gates", "choice", "runtime", new[] { "runtime", "all", "off" },
            "Ask before", "Nachfragen vor",
            "runtime: before runtime actions (activate, PLC start/stop, ADS write) · all: also before project changes · off: never (pipelines, unattended agents only)",
            "runtime: vor Laufzeit-Aktionen (aktivieren, PLC starten/stoppen, ADS schreiben) · all: auch vor Projektänderungen · off: nie (nur Pipelines, unbeaufsichtigte Agenten)")
        { ValueLabels = new[] { ("runtime actions", "Laufzeit-Aktionen"), ("every change", "jeder Änderung"), ("never", "nie") } },
        new("TCAGENT_CONFIRM_WAIT", "gates", "number", "900", null,
            "Confirmations valid for (s)", "Bestätigungen gültig für (s)",
            "Seconds you have to answer a confirmation card (runtime actions, refactoring proposals); a click on the countdown starts the time again. Expired = not executed. At most 1500 s (25 minutes) in total, also with 0: an action must not run long after it was asked for. Also for the permission cards of the agent (expired = not allowed); these have no maximum, 0 = they never expire.",
            "Sekunden, die du für eine Bestätigungskarte hast (Laufzeit-Aktionen, Refactoring-Vorschläge); ein Klick auf den Countdown startet die Zeit neu. Abgelaufen = nicht ausgeführt. Insgesamt höchstens 1500 s (25 Minuten), auch bei 0: Eine Aktion darf nicht lange nach der Anfrage noch laufen. Gilt auch für die Permission-Karten des Agenten (abgelaufen = nicht erlaubt); diese haben keine Obergrenze, 0 = sie laufen nie ab."),
        new("TCAGENT_MANUAL", "gates", "choice", "1", OnOff,
            "Manual test steps", "Manuelle Testschritte",
            "Manual steps of TcUnit tests (PLC library TcAgent: ManualCheckFB, UserInputFB) are shown in Visual Studio for a person to answer. Off: they end at once as 'manual' (JUnit skipped), e.g. for a PC without an operator. Also off with TCAGENT_CONFIRM=off.",
            "Manuelle Schritte von TcUnit-Tests (PLC-Bibliothek TcAgent: ManualCheckFB, UserInputFB) erscheinen in Visual Studio, ein Mensch beantwortet sie. Aus: sie enden sofort als „manual“ (JUnit skipped), z. B. auf einem PC ohne Bediener. Auch aus mit TCAGENT_CONFIRM=off.")
        { ValueLabels = OnOffLabels },
        new("TCAGENT_ACTIVATE_GATE", "gates", "onoff", "1", OnOff,
            "Activate only after a clean build", "Aktivieren nur nach fehlerfreiem Build",
            "Before activating, TcAgent builds; with errors it refuses to activate.",
            "Vor dem Aktivieren baut TcAgent; bei Fehlern wird nicht aktiviert.") { ValueLabels = OnOffLabels },
        new("TCAGENT_SPEC_GATE", "gates", "onoff", "1", OnOff,
            "Ask before new code without a specification", "Vor neuem Code ohne Spezifikation fragen",
            "Before the agent creates a new FB, program, function or method outside a workflow, you are asked once per session.",
            "Bevor der Agent außerhalb eines Workflows einen neuen FB, ein Programm, eine Funktion oder Methode anlegt, wirst du einmal pro Sitzung gefragt.") { ValueLabels = OnOffLabels },
        new("TCAGENT_RULES_GATE", "gates", "onoff", "1", OnOff,
            "Read the coding rules before writing", "Codierregeln vor dem Schreiben lesen",
            "The first write is refused once until the agent read the coding rules.",
            "Der erste Schreibversuch wird einmal abgelehnt, bis der Agent die Codierregeln gelesen hat.") { ValueLabels = OnOffLabels },
        new("TCAGENT_TCPKG_ALLOW_USER_WRITABLE", "gates", "onoff", "0", OnOff,
            "Start tcpkg although users may write to its folder", "tcpkg starten, obwohl Benutzer in seinen Ordner schreiben dürfen",
            "RISK: tc_packages_change starts %ProgramData%\\Beckhoff\\TcPkg\\tcpkg.exe with administrator rights although normal users may create files in that folder (the default of TcPkg) - any normal user could place a file there that the elevated tcpkg loads. The exe itself, its owner and its signature are still checked; you see a warning each time. Only from your own settings or the Windows environment, never from a project. Safer: as administrator remove the write right of Users on the folder.",
            "RISIKO: tc_packages_change startet %ProgramData%\\Beckhoff\\TcPkg\\tcpkg.exe mit Administratorrechten, obwohl normale Benutzer in diesem Ordner Dateien anlegen dürfen (Standard von TcPkg) - jeder normale Benutzer könnte dort eine Datei ablegen, die das erhöhte tcpkg lädt. Die exe selbst, ihr Besitzer und ihre Signatur werden weiter geprüft; du siehst jedes Mal eine Warnung. Nur aus deinen eigenen Einstellungen oder der Windows-Umgebung, nie aus einem Projekt. Sicherer: als Administrator das Schreibrecht der Benutzer auf den Ordner entfernen.")
        { ValueLabels = OnOffLabels, UserOnly = true },
        new("TCAGENT_LESSONS_RECALL", "gates", "onoff", "1", OnOff,
            "Recall lessons on errors", "Bei Fehlern an Lessons erinnern",
            "On an error, TcAgent adds matching lessons to the answer.", "Bei einem Fehler hängt TcAgent passende Lessons an die Antwort.") { ValueLabels = OnOffLabels },
        new("TCAGENT_CHANGES", "gates", "onoff", "1", OnOff,
            "Change log for the review window", "Änderungslog für das Review-Fenster",
            "TcAgent records every code change of an agent (before/after) in <solution>\\.tcagent\\changes, so you can keep or revert it per block in the window TcAgent Changes.",
            "TcAgent merkt sich jede Code-Änderung eines Agents (vorher/nachher) in <Solution>\\.tcagent\\changes, damit du sie im Fenster TcAgent Changes pro Block behalten oder zurücknehmen kannst.") { ValueLabels = OnOffLabels },
        new("TCAGENT_CHANGES_OVERLAY", "gates", "onoff", "1", OnOff,
            "Agent changes in the ST editor", "Agent-Änderungen im ST-Editor",
            "The ST editor tints the lines an agent changed in green and puts a small bar at each block: New | Old (shows the old lines in place), Compare, Accept, Reject. Off: review in the window TcAgent Changes.",
            "Der ST-Editor färbt die Zeilen, die ein Agent geändert hat, grün und zeigt an jedem Block eine kleine Leiste: Neu | Alt (zeigt die alten Zeilen an Ort und Stelle), Vergleichen, Übernehmen, Ablehnen. Aus: Review im Fenster TcAgent Changes.", Restart: true) { ValueLabels = OnOffLabels },
        new("TCAGENT_CHANGES_WINDOW", "gates", "onoff", "1", OnOff,
            "Open the changes overview by itself", "Änderungsübersicht selbst öffnen",
            "The window TcAgent Changes (every object an agent changed, with Accept all / Reject all) opens without taking the focus when an agent changes another object.",
            "Das Fenster TcAgent Changes (alle Objekte, die ein Agent geändert hat, mit Alle übernehmen / Alle ablehnen) öffnet sich ohne Fokus, sobald ein Agent ein weiteres Objekt ändert.", Restart: true) { ValueLabels = OnOffLabels },
        new("TCAGENT_CHANGES_CHECKPOINT", "gates", "onoff", "1", OnOff,
            "Checkpoint before the first change", "Checkpoint vor der ersten Änderung",
            "Before the first change of an agent session, the whole PLC project is exported (PLCopen XML) as a safety net; the last 10 per solution are kept. Takes a few seconds in large projects.",
            "Vor der ersten Änderung einer Agent-Session wird das ganze PLC-Projekt exportiert (PLCopen-XML) - als Sicherheitsnetz; die letzten 10 pro Solution bleiben. Dauert bei großen Projekten einige Sekunden.") { ValueLabels = OnOffLabels },

        // ---------------------------------------------------------------- code style (NamingStyle.cs, internal#594)
        new("TCAGENT_NAMING_STYLE", "coding", "choice", "auto", new[] { "auto", "plain", "prefixed" },
            "Naming style (prefixes)", "Namensstil (Präfixe)",
            "Whether the agent gives new names type prefixes (Hungarian notation). As in the project: TcAgent counts the existing names and follows the majority; with a mixed or empty project the agent asks once and stores the answer in the project. Without prefixes: MotorFB, AxisStateEnum, Speed, Ready. With prefixes: FB_Motor, E_AxisState, fSpeed, bReady. Existing names are never renamed. A project can set its own style in .tcagent\\config.json \"namingStyle\" - it wins over this setting. Takes effect with the next tc_coding_rules call.",
            "Ob der Agent neuen Namen Typ-Präfixe gibt (ungarische Notation). Wie im Projekt: TcAgent zählt die vorhandenen Namen und folgt der Mehrheit; bei gemischtem oder leerem Projekt fragt der Agent einmal und speichert die Antwort im Projekt. Ohne Präfixe: MotorFB, AxisStateEnum, Speed, Ready. Mit Präfixen: FB_Motor, E_AxisState, fSpeed, bReady. Vorhandene Namen werden nie umbenannt. Ein Projekt kann in .tcagent\\config.json „namingStyle“ einen eigenen Stil setzen - der gilt vor dieser Einstellung. Wirkt ab dem nächsten tc_coding_rules-Aufruf.")
        { ValueLabels = new[] { ("as in the project (detect)", "wie im Projekt (erkennen)"), ("without prefixes", "ohne Präfixe"), ("with prefixes (Beckhoff style)", "mit Präfixen (Beckhoff-Stil)") } },

        // ---------------------------------------------------------------- knowledge
        new("TCAGENT_COMPANY", "knowledge", "path", "", null,
            "Company level", "Firmen-Ebene",
            "Folder or Git repository of the company level (coding rules, risk rules, platforms ...).",
            "Ordner oder Git-Repository der Firmen-Ebene (Codierregeln, Risikoregeln, Plattformen …)."),
        new("TCAGENT_TEAM", "knowledge", "paths", "", null,
            "Team levels", "Team-Ebenen",
            "Shared folder or Git repository per team, ';'-separated - between your user level and the platform.",
            "Gemeinsamer Ordner oder Git-Repository je Team, mit ';' getrennt - zwischen deiner Benutzer-Ebene und der Plattform."),
        new("TCAGENT_PLATFORMS", "knowledge", "paths", "", null,
            "Platform repositories", "Plattform-Repositories",
            "Further roots of platforms (an automation framework in a repository of its own), ';'-separated.",
            "Weitere Ablagen von Plattformen (ein Automatisierungs-Framework in einem eigenen Repository), mit ';' getrennt."),
        new("TCAGENT_RULES", "knowledge", "paths", "", null,
            "Additional coding rules", "Zusätzliche Codierregeln",
            "Files or folders with coding rules, ';'-separated (count as company level).",
            "Dateien oder Ordner mit Codierregeln, mit ';' getrennt (zählen als Firmen-Ebene)."),
        new("TCAGENT_RISK_RULES", "knowledge", "paths", "", null,
            "Additional risk rules", "Zusätzliche Risikoregeln",
            "Files or folders with risk rules, ';'-separated.", "Dateien oder Ordner mit Risikoregeln, mit ';' getrennt."),
        new("TCAGENT_UPDATE_FOLDER", "general", "path", "", null,
            "Folder with test builds", "Ordner mit Testbuilds",
            "TcAgent-<version>.vsix and TcAgent-XaeShell-<version>.zip there are offered for installing when they are newer or the same version built again (e.g. bin\\ of the TcAgent source).",
            "TcAgent-<Version>.vsix und TcAgent-XaeShell-<Version>.zip dort werden zur Installation angeboten, wenn sie neuer sind oder dieselbe Version neu gebaut (z. B. bin\\ der TcAgent-Quellen)."),
        new("TCAGENT_BUILTIN", "knowledge", "choice", "", new[] { "", "package" },
            "Built-in knowledge", "Mitgeliefertes Wissen",
            "package: always the built-in knowledge of the package, never a newer version taken over from the knowledge repository (pipelines do this anyway).",
            "package: immer das mitgelieferte Wissen des Pakets, nie eine übernommene neuere Version aus dem Wissens-Repository (Pipelines tun das ohnehin).")
        { ValueLabels = new[] { ("newer version when taken over", "neuere Version, wenn übernommen"), ("always the package", "immer das Paket") } },
        new("TCAGENT_KNOWLEDGE", "knowledge", "paths", "", null,
            "Additional knowledge sources", "Zusätzliche Wissensquellen",
            "URLs or folders the agent may look things up in, ';'-separated.", "URLs oder Ordner, in denen der Agent nachschlagen darf, mit ';' getrennt."),
        new("TCAGENT_LESSONS", "knowledge", "path", "", null,
            "Team lessons (older)", "Team-Lessons (alt)",
            "A team file or folder for lessons. Newer: the lessons folder of the team level.",
            "Eine Team-Datei oder ein Ordner für Lessons. Neuer: der Ordner lessons der Team-Ebene."),
        new("TCAGENT_DOC_TEMPLATES", "knowledge", "paths", "", null,
            "Manual templates", "Vorlagen für Anleitungen",
            "Example manuals for tc_userdoc, ';'-separated files or folders.", "Beispiel-Anleitungen für tc_userdoc, mit ';' getrennte Dateien oder Ordner."),
        new("TCAGENT_SEARCH", "search", "text", "", null,
            "Web search service", "Websuche",
            "Web search service for tc_docs: user-defined (a service you describe in search-services.json) or the id of another own service. Empty: the AI client searches the web itself.",
            "Suchdienst für tc_docs: user-defined (ein Dienst, den du in search-services.json beschreibst) oder die Kennung eines weiteren eigenen Dienstes. Leer: Der KI-Client sucht selbst im Web."),
        new("TCAGENT_FEEDBACK", "knowledge", "path", "", null,
            "Feedback store", "Feedback-Ablage",
            "Where tc_feedback stores reports: a .jsonl file or a (shared) folder. Empty: the TcAgent folder.",
            "Wo tc_feedback Berichte ablegt: eine .jsonl-Datei oder ein (gemeinsamer) Ordner. Leer: der TcAgent-Ordner."),

        // ---------------------------------------------------------------- web Advisor (DiagOptions.cs, docs/WEB_ADVISOR.md)
        new("TCAGENT_WEB", "webadvisor", "onoff", "0", OnOff,
            "Allow the web Advisor", "Web Advisor erlauben",
            "On: the IDE starts the web Advisor with the open project - a page for the browser that only reads (chat, live values, trace, own views) - and ends it with the project. Only this PC can open it. Off: it does not start, not from the command line either.",
            "An: Die IDE startet den Web Advisor mit dem offenen Projekt - eine Seite für den Browser, die nur liest (Chat, Live-Werte, Trace, eigene Ansichten) - und beendet ihn mit dem Projekt. Nur dieser PC kann sie öffnen. Aus: Er startet nicht, auch nicht über die Kommandozeile.")
        { ValueLabels = OnOffLabels, UserOnly = true },
        new("TCAGENT_WEB_PORT", "webadvisor", "number", "8851", null,
            "Port of the page", "Port der Seite",
            "The page is at http://localhost:<port>/. Another number when a program uses this port already.",
            "Die Seite liegt auf http://localhost:<Port>/. Eine andere Zahl, wenn ein Programm diesen Port schon benutzt.") { UserOnly = true },
        new("TCAGENT_WEB_LANGUAGES", "webadvisor", "text", "de, en", null,
            "Languages to choose from", "Sprachen zur Auswahl",
            "The languages the page can be switched to. Any language can be added: the agent translates the texts of the page once, when somebody switches to it for the first time. A view of yours is translated with a button on it. With only one language the switch is gone. As a text: codes separated by commas, a minus in front switches one off (de, en, -pl).",
            "Die Sprachen, auf die sich die Seite umschalten lässt. Jede Sprache lässt sich hinzufügen: Der Agent übersetzt die Texte der Seite einmalig, sobald jemand zum ersten Mal auf sie umschaltet. Eine eigene Ansicht wird mit einem Knopf auf der Ansicht übersetzt. Bei nur einer Sprache entfällt die Umschaltung. Als Text: Codes mit Komma getrennt, ein Minus davor schaltet eine Sprache aus (de, en, -pl).") { UserOnly = true },
        new("TCAGENT_WEB_LANGUAGE", "webadvisor", "text", "", null,
            "Language of the page", "Sprache der Seite",
            "The language the page starts with, also for the answers of its chat. Everyone can switch it on the page; the browser keeps that choice.",
            "Die Sprache, mit der die Seite startet, auch für die Antworten im Chat. Auf der Seite kann jeder umschalten; der Browser merkt sich diese Wahl.")
        { UserOnly = true },
        new("TCAGENT_WEB_CHAT", "webadvisor", "onoff", "1", OnOff,
            "Chat on the page", "Chat auf der Seite",
            "Questions in plain language, answered by Claude Code with the login of this PC. Off: only the parts without AI.",
            "Fragen in normaler Sprache, beantwortet von Claude Code mit der Anmeldung dieses PCs. Aus: nur die Teile ohne KI.") { ValueLabels = OnOffLabels, UserOnly = true },
        new("TCAGENT_WEB_DOCS", "webadvisor", "onoff", "0", OnOff,
            "Reference documents", "Referenzdokumente",
            "On: the page and its chat search the documents of the tab Reference (wiring diagram, manuals) and open them, a PDF on the page of the hit. Everyone who can open the page can read all of these documents, and the text the chat reads goes to its AI. Web addresses and the folders shared with the TcAgent Chat are left out.",
            "An: Die Seite und ihr Chat durchsuchen die Dokumente des Tabs Reference (Stromlaufplan, Handbücher) und öffnen sie, ein PDF auf der Fundseite. Wer die Seite öffnen kann, kann alle diese Dokumente lesen, und der Text, den der Chat liest, geht an dessen KI. Webadressen und die Ordner, die mit dem TcAgent Chat geteilt sind, bleiben außen vor.") { ValueLabels = OnOffLabels, UserOnly = true },
        new("TCAGENT_WEB_DOC_FOLDER", "webadvisor", "text", "", null,
            "Where documents are kept", "Ablage der Dokumente",
            "An explanation of the chat can be kept as a document, sorted into folders; the folders are the categories of the page. Empty: a folder of TcAgent per project, below %LOCALAPPDATA%\\TcAgent\\web-advisor\\documents. project: with the PLC project, in .tcagent\\knowledge, so it goes into the version control with it. Or a folder of your own, also a network drive. The tab Knowledge of the page and the tab Reference show them; the setting Reference documents must be on.",
            "Eine Erklärung aus dem Chat lässt sich als Dokument behalten, in Ordnern sortiert; die Ordner sind die Kategorien der Seite. Leer: ein Ordner von TcAgent je Projekt, unter %LOCALAPPDATA%\\TcAgent\\web-advisor\\documents. project: beim SPS-Projekt, in .tcagent\\knowledge, so wandert es mit in die Versionsverwaltung. Oder ein eigener Ordner, auch ein Netzlaufwerk. Der Tab Wissen der Seite und der Tab Reference zeigen sie; die Einstellung Referenzdokumente muss an sein.") { UserOnly = true },
        new("TCAGENT_WEB_VOICE", "webadvisor", "onoff", "0", OnOff,
            "Voice input", "Spracheingabe",
            "On: the chat of the page has a microphone button. The browser records after a press on it, TcAgent turns the sound into text with what is chosen on the page Voice input: Whisper on this PC, or a service - then the sound goes there. Not with Windows voice typing. The HMI must allow the page the microphone.",
            "An: Der Chat der Seite hat einen Mikrofon-Knopf. Der Browser nimmt nach einem Druck darauf auf, TcAgent erkennt den Text mit dem, was auf der Seite Spracheingabe gewählt ist: Whisper auf diesem PC oder ein Dienst - dann geht die Aufnahme dorthin. Nicht mit der Windows-Spracheingabe. Die HMI muss der Seite das Mikrofon erlauben.") { ValueLabels = OnOffLabels, UserOnly = true },
        new("TCAGENT_WEB_PHONE", "webadvisor", "choice", "0", new[] { "0", "view", "chat" },
            "Connect a phone (trial)", "Handy verbinden (Test)",
            "The About window of the page then has the button Connect a phone: it opens an encrypted access from the network for one hour and shows a QR code that is good for one phone. A phone only reads. For trying it in your own network, not for a plant in production yet.",
            "Das About-Fenster der Seite hat dann den Knopf Handy verbinden: Er öffnet für eine Stunde einen verschlüsselten Zugang aus dem Netz und zeigt einen QR-Code, der für ein Handy gilt. Ein Handy liest nur. Zum Ausprobieren im eigenen Netz, noch nicht für eine Anlage in Produktion.")
        { ValueLabels = new[] { ("off", "aus"), ("views only", "nur Ansichten"), ("views, chat and documents", "Ansichten, Chat und Dokumente") }, UserOnly = true },
        new("TCAGENT_WEB_PHONE_ADDRESS", "webadvisor", "text", "", null,
            "Network address for phones", "Netzwerkadresse für Handys",
            "The address of this PC in the network the phone is in, e.g. 192.168.1.20. Empty: the network with the way to the internet. Never all networks of the PC.",
            "Die Adresse dieses PCs in dem Netz, in dem das Handy ist, z. B. 192.168.1.20. Leer: das Netz mit dem Weg ins Internet. Nie alle Netze des PCs.") { UserOnly = true },
        new("TCAGENT_WEB_PHONE_PORT", "webadvisor", "number", "8852", null,
            "Port for phones", "Port für Handys",
            "The Windows firewall must let it through; the About window shows the command.",
            "Die Windows-Firewall muss ihn durchlassen; das About-Fenster zeigt den Befehl.") { UserOnly = true },
        new("TCAGENT_WEB_CODE", "webadvisor", "onoff", "1", OnOff,
            "Code of a step chain", "Code einer Schrittkette",
            "On: a click on a step of a step chain also shows its program code with the live values. Off: only what the step waits for, for a machine whose operators should not see the program.",
            "An: Ein Klick auf einen Schritt einer Schrittkette zeigt auch seinen Programmcode mit den Live-Werten. Aus: nur worauf der Schritt wartet, für eine Maschine, deren Bediener das Programm nicht sehen sollen.") { ValueLabels = OnOffLabels, UserOnly = true },
        new("TCAGENT_WEB_CSS", "webadvisor", "path", "", null,
            "Look of its own (CSS)", "Eigenes Aussehen (CSS)",
            "A CSS file of your own, loaded after the built-in style: colours, font, corners, to fit your HMI. Edit creates one to start with and opens it in the IDE. Save it there and an open page shows it within a second. Empty: the built-in look.",
            "Eine eigene CSS-Datei, geladen nach dem eingebauten Stil: Farben, Schrift, Ecken, passend zu deiner HMI. Bearbeiten legt eine Vorlage an und öffnet sie in der IDE. Beim Speichern dort zeigt eine offene Seite die Änderung innerhalb einer Sekunde. Leer: das eingebaute Aussehen.") { UserOnly = true },
        new("TCAGENT_WEB_PAGE_EDIT", "webadvisor", "onoff", "1", OnOff,
            "Own views can be changed", "Eigene Ansichten änderbar",
            "Off: saved views and templates can be opened but not created, changed or deleted - for a panel at the machine.",
            "Aus: Gespeicherte Ansichten und Vorlagen lassen sich öffnen, aber nicht anlegen, ändern oder löschen - für ein Panel an der Maschine.") { ValueLabels = OnOffLabels, UserOnly = true },
        new("TCAGENT_WEB_TARGET", "webadvisor", "text", "local", null,
            "PLC to read from", "SPS, aus der gelesen wird",
            "local or an AMS Net ID (a remote PLC needs an ADS route).",
            "local oder eine AMS Net ID (eine entfernte SPS braucht eine ADS-Route).") { UserOnly = true },
        new("TCAGENT_WEB_PLC_PORT", "webadvisor", "number", "851", null,
            "ADS port of the main PLC", "ADS-Port der Haupt-SPS",
            "851 for the first PLC project, 852 for the second. The other PLCs on 851 to 858 are read as well; their signals have the port in front (852:MAIN.nStep).",
            "851 für das erste SPS-Projekt, 852 für das zweite. Die anderen SPSen auf 851 bis 858 werden auch gelesen; vor ihren Signalen steht der Port (852:MAIN.nStep).") { UserOnly = true },
        new("TCAGENT_WEB_FRAME_ANCESTORS", "webadvisor", "text", "", null,
            "HMI pages that may show it", "HMI-Seiten, die ihn zeigen dürfen",
            "Addresses of an HMI that shows the page in a frame, comma-separated, e.g. https://hmi:2020. An HMI on localhost is always allowed.",
            "Adressen einer HMI, die die Seite in einem Rahmen zeigt, durch Komma getrennt, z. B. https://hmi:2020. Eine HMI auf localhost darf es immer.") { UserOnly = true },

        // ---------------------------------------------------------------- local model of the TcAgent Chat (vsbridge/ChatLocal.cs, docs/OFFLINE.md)
        new("TCAGENT_PROXY", "proxy", "text", "", null,
            "Proxy for the chat's AI clients", "Proxy für die KI-Clients des Chats",
            "Proxy the command-line clients get that the TcAgent Chat starts (Copilot, Claude Code, Gemini, Codex, OpenCode) - they read HTTPS_PROXY/HTTP_PROXY, not the Windows proxy. Empty: inherit the IDE's environment (as before) · system: the Windows proxy (also a PAC script) · none: no proxy · an address, e.g. http://proxy.example.com:8080. Only the started client gets it; nothing on the PC changes. Test checks the connection to api.github.com. Takes effect with the next New chat.",
            "Proxy, den die Kommandozeilen-Clients bekommen, die der TcAgent Chat startet (Copilot, Claude Code, Gemini, Codex, OpenCode) - sie lesen HTTPS_PROXY/HTTP_PROXY, nicht den Windows-Proxy. Leer: Umgebung der IDE übernehmen (wie bisher) · system: der Windows-Proxy (auch PAC-Skript) · none: kein Proxy · eine Adresse, z. B. http://proxy.example.com:8080. Nur der gestartete Client bekommt ihn; am PC ändert sich nichts. Testen prüft die Verbindung zu api.github.com. Wirkt ab dem nächsten New chat.")
        { UserOnly = true },
        new("TCAGENT_NO_PROXY", "proxy", "text", "localhost,127.0.0.1,::1", null,
            "Proxy: without proxy for", "Proxy: ohne Proxy für",
            "Hosts the chat's AI clients reach without the proxy (NO_PROXY), comma-separated. Only used when the proxy above is system or an address. Keep localhost for local model servers.",
            "Hosts, die die KI-Clients des Chats ohne Proxy erreichen (NO_PROXY), durch Komma getrennt. Nur wenn oben system oder eine Adresse steht. localhost für lokale Modellserver drin lassen.")
        { UserOnly = true },
        new("TCAGENT_LOCAL_LLM_URL", "localmodel", "text", "", null,
            "Local model: server address", "Lokales Modell: Serveradresse",
            "OpenAI-compatible server for the chat backend 'Local model': Ollama http://127.0.0.1:11434/v1, LM Studio http://127.0.0.1:1234/v1, another PC http://<name>:1234/v1. Empty: OpenCode's own configuration.",
            "OpenAI-kompatibler Server für das Chat-Backend „Local model“: Ollama http://127.0.0.1:11434/v1, LM Studio http://127.0.0.1:1234/v1, anderer PC http://<Name>:1234/v1. Leer: die eigene Konfiguration von OpenCode.")
        { UserOnly = true },
        new("TCAGENT_LOCAL_LLM_MODEL", "localmodel", "text", "", null,
            "Local model: model", "Lokales Modell: Modell",
            "The model id as the server names it (e.g. qwen3-8b in LM Studio, qwen3:8b in Ollama). It becomes the default in the chat's model drop-down.",
            "Die Modell-ID, wie der Server sie nennt (z. B. qwen3-8b in LM Studio, qwen3:8b in Ollama). Sie wird die Vorgabe im Modell-Auswahlfeld des Chats.")
        { UserOnly = true },
        new("TCAGENT_LOCAL_LLM_KEY_VAR", "localmodel", "text", "", null,
            "Local model: key variable", "Lokales Modell: Schlüssel-Variable",
            "Only for a server that needs a key: the name of a Windows environment variable that holds it. The key itself is never stored by TcAgent.",
            "Nur für einen Server mit Schlüssel: der Name einer Windows-Umgebungsvariablen, die ihn enthält. Den Schlüssel selbst speichert TcAgent nie.")
        { UserOnly = true },

        // ---------------------------------------------------------------- advanced
        new("TCAGENT_PLUGINS", "advanced", "onoff", "1", OnOff,
            "Load plugins", "Plugins laden",
            "Off: TcAgent loads no plugins (to find a problem).", "Aus: TcAgent lädt keine Plugins (zur Fehlersuche).") { ValueLabels = OnOffLabels },
        new("TCAGENT_SKILL_MIRROR", "advanced", "onoff", "1", OnOff,
            "Copy skills to the agent CLIs", "Skills in die Agenten-CLIs kopieren",
            "Keeps the skills that apply everywhere current in the skill folders of Claude Code, Copilot and others.",
            "Hält die überall geltenden Skills in den Skill-Ordnern von Claude Code, Copilot und anderen aktuell.") { ValueLabels = OnOffLabels },
        new("TCAGENT_PACKAGE_MERGE", "advanced", "onoff", "1", OnOff,
            "Merge files of desktop app packages", "Dateien aus Desktop-App-Paketen übernehmen",
            "Takes over what TcAgent wrote into a desktop app's private copy (%LOCALAPPDATA%\\Packages\\<app>\\LocalCache\\Local\\TcAgent): nothing is deleted, see logs\\package-merge.log.",
            "Übernimmt, was TcAgent in die private Kopie einer Desktop-App geschrieben hat (%LOCALAPPDATA%\\Packages\\<App>\\LocalCache\\Local\\TcAgent): nichts wird gelöscht, siehe logs\\package-merge.log.") { ValueLabels = OnOffLabels },
        new("TCAGENT_SOLUTION", "advanced", "text", "", null,
            "Pin a solution", "Solution festlegen",
            "Part of the solution path that picks one IDE instance. Normally not needed.",
            "Teil des Solution-Pfads, der eine IDE-Instanz auswählt. Normalerweise nicht nötig.", Restart: true),
        new("TCAGENT_IDE_ASSEMBLIES", "advanced", "paths", "", null,
            "IDE assemblies", "IDE-Assemblies",
            "Folders searched first for EnvDTE and the TwinCAT interop, ';'-separated.",
            "Ordner, in denen zuerst nach EnvDTE und dem TwinCAT-Interop gesucht wird, mit ';' getrennt.", Restart: true),
        new("TCAGENT_FORMAT_DEBUG", "advanced", "path", "", null,
            "Formatter debug folder", "Formatter-Debug-Ordner",
            "A folder: the formatter writes the first and second run of every format there (to find a problem).",
            "Ein Ordner: der Formatter legt dort den ersten und zweiten Durchlauf jeder Formatierung ab (zur Fehlersuche)."),
    };

    /// <summary>Set by TcAgent itself for the processes it starts - not shown, not to be set by hand.</summary>
    public static readonly string[] Internal = { "TCAGENT_CLIENT", "TCAGENT_VS_PID", "TCAGENT_ADVISOR", "TCAGENT_ROLE", "TCAGENT_QUESTION_FILE",
                                                 "TCAGENT_FORMAT_SURVEY_DETAIL" };   // a switch for format --survey while developing the formatter

    public static Setting Find(string key) => All.FirstOrDefault(s => s.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    /// <summary>A value is fine for the setting? null = yes, otherwise the reason.</summary>
    public static string Check(Setting s, string value)
    {
        value = (value ?? "").Trim();
        if (value.Length == 0) return null;                               // empty = back to the default
        switch (s.Type)
        {
            case "choice":
            case "onoff":
                if (s.Key == "TCAGENT_MODE" && value is "vorschlag" or "fragen" or "read") return null;
                return s.Values.Contains(value, StringComparer.OrdinalIgnoreCase) ? null : $"one of: {string.Join(", ", s.Values.Where(v => v.Length > 0))}";
            case "number":
                return int.TryParse(value, out var n) && n >= 0 ? null : "a whole number, 0 or more";
            default:
                return value.Contains('"') ? "no quotes" : null;
        }
    }

    /// <summary>The schema and the effective values as JSON for the settings window.</summary>
    public static JsonObject Show(string settingsFile, IEnumerable<string> mcpConfigs)
    {
        JsonObject env = null;
        try { if (File.Exists(settingsFile)) env = JsonNode.Parse(File.ReadAllText(settingsFile))?["env"] as JsonObject; } catch { }
        env ??= new JsonObject();
        // what an MCP configuration of TcAgent sets (the chat's own configurations)
        var fromMcp = new Dictionary<string, (string Value, string File)>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in mcpConfigs ?? Enumerable.Empty<string>())
            try
            {
                if (File.Exists(f) && JsonNode.Parse(File.ReadAllText(f))?["mcpServers"]?["tcagent"]?["env"] is JsonObject e)
                    foreach (var (k, v) in e) if (v != null && v.ToString().Length > 0) fromMcp[k] = (v.ToString(), Path.GetFileName(f));
            }
            catch { }
        var arr = new JsonArray();
        foreach (var s in All)
        {
            var o = new JsonObject
            {
                ["key"] = s.Key, ["page"] = s.Page, ["type"] = s.Type, ["default"] = s.Default,
                ["label"] = s.Label, ["labelDe"] = s.LabelDe, ["description"] = s.Description, ["descriptionDe"] = s.DescriptionDe,
                ["restart"] = s.Restart
            };
            if (s.Values != null) o["values"] = new JsonArray(s.Values.Select(v => (JsonNode)v).ToArray());
            if (s.ValueLabels != null) o["valueLabels"] = new JsonArray(s.ValueLabels.Select(v => (JsonNode)new JsonObject { ["en"] = v.En, ["de"] = v.De }).ToArray());
            var saved = env[s.Key]?.ToString();
            if (saved != null) o["saved"] = saved;
            // outside: Windows (user or machine variable) or an MCP configuration - wins over settings.json
            var win = Environment.GetEnvironmentVariable(s.Key, EnvironmentVariableTarget.User) ?? Environment.GetEnvironmentVariable(s.Key, EnvironmentVariableTarget.Machine);
            // a user-only setting ignores MCP configurations (TcpkgTrust.AllowUserWritable reads it the same way)
            if (!s.UserOnly && fromMcp.TryGetValue(s.Key, out var m)) { o["outside"] = m.Value; o["outsideFrom"] = "MCP configuration " + m.File; }
            else if (!string.IsNullOrEmpty(win)) { o["outside"] = win; o["outsideFrom"] = "Windows environment variable"; }
            o["effective"] = o["outside"]?.ToString() ?? saved ?? s.Default;
            o["from"] = o["outside"] != null ? "outside" : saved != null ? "saved" : "default";
            arr.Add(o);
        }
        return new JsonObject
        {
            ["pages"] = new JsonArray(Pages.Select(p => (JsonNode)new JsonObject { ["id"] = p.Id, ["en"] = p.En, ["de"] = p.De }).ToArray()),
            ["settings"] = arr,
            ["file"] = settingsFile
        };
    }
}
