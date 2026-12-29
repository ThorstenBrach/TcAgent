# Changelog

All notable changes to TcAgent (MCP server `TcAgent.exe` and the Visual Studio extension TcAgentBridge).
The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/); versions follow
[Semantic Versioning](https://semver.org/); server and extension share one version number.

## [Unreleased]

## [0.66.0] – 2026-12-30

The new **Web Advisor** is a read-only page for the person at the running machine, in the browser or inside an HMI: questions in plain language, views with live values, step chains and documents ([docs/WEB_ADVISOR.md](docs/WEB_ADVISOR.md)). The TcAgent Chat lists its conversations at the left edge and takes messages while the agent still works, the agent reads call stacks, core dumps and watch lists, and the windows of TcAgent share one look.

### Added

- **Web Advisor** (experimental): `TcAgent.exe serve --solution <sln>` opens a page on `http://localhost:8851/` for the person at a running machine - in a browser or inside an HMI page. The operator asks in plain language and the chat answers with the signals named by what they mean and the evidence below. It only reads: the chat runs Claude Code without built-in tools and with TcAgent in the new diagnosis role (`TCAGENT_ROLE=diagnosis`), which lists and runs only an allow list of reading tools. Only this PC can open it; a phone is a trial. [docs/WEB_ADVISOR.md](docs/WEB_ADVISOR.md) (TcAgent-internal#647)
- **Web Advisor in the settings:** the new page **Web Advisor** allows it (default off) and sets port, language, chat, pages, PLC and HMI addresses. When it is allowed, the IDE starts it with the open project and ends it with it; **Tools > Web Advisor (TcAgent)** opens the page. Colours (light, dark) and language (German, English) are switched with icons in the header of the page, also for the answers of the chat. With several PLC projects in one solution it reads all PLCs on the ports 851 to 858. A click on the TcAgent picture opens About. The chat has the figure of the agent with its thought bubbles, like the chat of the IDE. (TcAgent-internal#651, #654, #657)
- **Web Advisor, views of your own:** say in the chat what you want to see - "station 3 with air pressure, step and faults" - and the answer has a link to the new view with the real signals, in the tab **Views**. Changes are asked for in the same chat and can be undone; a view is renamed and deleted in its tab. Views are made of fixed building blocks (values, lamps, gauges, trends, state timeline, error word, tables, messages, condition, questions, tabs ...) without HTML or scripts, and no block can write. A selector shows the same view for several stations, `/p/<name>?embed=1` puts one view into an HMI, light and dark look. The view Controller works without any setup. `--pages`, `--no-page-edit`. (TcAgent-internal#651)
- **Web Advisor, conversations:** a bar on the left of the chat lists the saved conversations by name. A click goes on with one; search, rename, compact and delete, a splitter for the width, foldable into a strip of icons, a drawer on a phone. The name of the open conversation is above the chat, and loading the page again keeps its answers. All pages of a PC share one list, each phone has its own. (TcAgent-internal#697)
- **Web Advisor, copy an answer:** an icon next to the thumbs copies the text of an answer, with its formatting for Word or an e-mail. Copying also works inside the frame of an HMI. (TcAgent-internal#678)
- **Web Advisor, rating of answers:** thumb up or down below each answer, with reasons and a comment after a thumb down. The Ratings tab of the Knowledge window lists them as **Web Advisor**, shows the question and the answer, and lets the agent check a bad one and propose a lesson. (TcAgent-internal#677)
- **Web Advisor, QR codes for the I/Os** (trial): **Scan** on a connected phone reads the sticker on a sensor or terminal and opens its state, a YT graph of the last ten minutes, and the way over terminal and couplers to the EtherCAT master with the bus state; several codes together on one page. The codes hold only the mark of the plant and a fixed ID, no address, so the PC, wiring, terminals and variables may change without new stickers. Right click on the EtherCAT master in the project tree selects the whole bus. Signals and terminals are named by the reference designation of the electrical drawing, and each linked signal opens its diagnosis from the list, too. Stickers as PDF for A4 sheets, label printers and cable flags or in a format of your own, and as Excel, CSV, SVG and PNG for other programs and lasers. New building block `io`. (TcAgent-internal#652)
- **Web Advisor, reference documents:** the chat and the tab **Knowledge** search the documents of the tab Reference, e.g. the wiring diagram, and open them over the page, a PDF on the page of the hit. Off until allowed in the settings. (TcAgent-internal#660, #668)
- **Web Advisor, explanations as documents:** the chat draws a diagram when it makes an explanation clearer, and a button below the answer keeps it as a document, marked as written by the AI until somebody has checked it, also as a PDF. The settings say where the documents are kept, and the tab **Knowledge** sorts all documents by their folders. (TcAgent-internal#669, #670)
- **Web Advisor, tiles in full size:** each tile of a view can have the whole window, and two fingers change the size of what it shows. (TcAgent-internal#673)
- **Web Advisor, PDF viewer:** PDF documents have their own zoom with buttons and two fingers, also in an HMI and on a phone. (TcAgent-internal#674)
- **Web Advisor, a phone (trial):** the About window of the page can show a QR code that connects a phone in the same network, encrypted, for one hour, reading only. The settings say whether phones may connect, whether they get the chat, and at which address and port. The certificate is kept, and can be installed on the phone so that it never warns. Off by default. (TcAgent-internal#653, #675)
- **Web Advisor, voice input:** a microphone button in the chat. The browser records, and TcAgent turns the sound into text with the built-in Whisper or the service set for the TcAgent Chat. Off until allowed in the settings; the HMI must give the page the microphone. (TcAgent-internal#671)
- **Web Advisor, step chains:** a chain written in SFC is drawn as a chart with the active step, the way it took and the times. A click on a step shows in plain words and as logic gates what it waits for, its code with the live values, and its last runs; buttons let the chat explain the step or the whole chain. The code can be switched off in the settings. (TcAgent-internal#662)
- **Web Advisor, languages:** the settings have a list of the languages the page can be switched to; any language can be added and switched on or off. The texts of the page are translated into an added language once and kept in a file you can correct. Your own views switch their language, too: new ones get their texts in all languages, a button translates the others. (TcAgent-internal#666)
- **Web Advisor, from an answer to a view:** a button below an answer builds a view with the values and conditions it is based on. Live values, traces, conditions and the findings of the Advisor are blocks of a view as well. (TcAgent-internal#667)
- **Web Advisor, tiles:** **Arrange** in a view lets you move its blocks on a grid and change their size, with mouse, finger or arrow keys; there are standard sizes, and the last change can be undone. Header, tabs and the list of the views stay in place, and each part scrolls on its own, also inside an HMI page. (TcAgent-internal#665)
- **Web Advisor, sizes:** a line above the input box of the chat changes its height, a line between a step chain and the details of a step their widths, and the chain has zoom buttons. A reference to a structure no longer shows `System.Byte[]` as its value. (TcAgent-internal#664)
- **Web Advisor, a look of its own:** a CSS file of yours sets colours, font and corners to fit your HMI. The settings page creates one to start with and opens it in the IDE; an open page shows each saved change within a second. (TcAgent-internal#649)
- **Web Advisor, end of a conversation:** its processes end with the page, and a new conversation takes the place of an unused one; the saved conversation stays. (TcAgent-internal#661)
- **Web Advisor, logic gates:** a condition is drawn as logic gates with live values, as a block of your own views - the part that keeps it FALSE is marked and named in plain words. (TcAgent-internal#659)
- **Web Advisor, templates:** arrow up brings back earlier questions; the star on a question saves it as a template, and "/" in the input box offers the templates. (TcAgent-internal#650)
- **Web Advisor, orders for the engineer:** when something has to be changed, the chat shows the order as a card; **Hand over to engineering** puts it into the tab **Advisor** of the Knowledge window, with a tile and a filter of its own. The agent itself still writes nothing. (TcAgent-internal#656)
- **Watch lists:** the agent shows and changes the watch lists of the IDE with the new tool `tc_watch`: it reads the entries of Watch 1 to 4 with their values, adds, removes or replaces variables and opens the window. Without a number it uses Watch 4, so your own lists stay as they are. (TcAgent-internal#688)
- **Usage and cost, tab Tools:** every tool call of the TcAgent Chat with calls, failures, time to the result and result size per tool, project, model or period, with chart, table and CSV export; calls and sizes of saved conversations are taken over. Only measured values, no cost per tool (the backends report cost per answer). (TcAgent-internal#687)
- **Conversations beside the chat:** a bar at the left edge of the TcAgent Chat lists the saved conversations of the solution with the fill of their context window, their tokens and cost. A click goes on with one; **New chat**, search, rename, read as text, token details, usage and cost of the one conversation, compact, open folder and delete are there, too. It collapses to a narrow strip, and in a narrow chat it opens over the conversation. The **New chat** button of the top bar moved there, and the head of the chat shows the name of the conversation next to the client picker. (TcAgent-internal#570)
- **Names, tokens and cost of earlier conversations:** **⋯ > Earlier conversations** gives a conversation a name of your own (**Rename**, F2 or right-click), and each entry shows the tokens and the cost of the whole conversation. `tc_chat_history` lists and finds the names. (TcAgent-internal#570)
- **Messages while the agent works:** you no longer have to wait for the end of an answer, in the TcAgent Chat and in the Web Advisor. With Claude Code, Enter puts the message into the running answer: it is read after the current step, the bubble says when, and the answer goes on below it. Other clients take no messages in between; there it waits above the input, can be changed or removed, and goes out after the answer. Stop sends nothing more by itself: a message that was not read yet comes back. (TcAgent-internal#681)
- **Call stack and core dumps:** after a PLC exception or at a breakpoint the agent reads the call stack itself with the new tool `tc_callstack` - object, line, code and instance of every call - and no longer asks for a screenshot. It also lists the core dumps of this PC and of a remote target, reads them from there over ADS, and shows the call stack of a dump without a PLC, with several PLC projects in the one the dump comes from. When the code has changed since, the call stack is read from the dump file and the compile info saved with it, with line and code from the project saved next to the dump. `tc_status` names the active PLC project. It only reads. Reading the dumps of a remote target is new and not confirmed on a real controller yet. (TcAgent-internal#397, #692, #694, #695, #696, #704, #705)
- **Cards with a countdown:** confirmation and permission cards, and question cards with a time in the settings, show in their lower right corner how long they are valid; a click starts the time again, and so does typing or choosing on a question. An expired card says so, cannot be clicked and no longer counts as waiting. Settings: **Questions valid for (s)** (`TCAGENT_ASK_WAIT`, default 0 = never) and **Confirmations valid for (s)** (`TCAGENT_CONFIRM_WAIT`, default 900, at most 1500). An expired confirmation is not executed, an expired permission not allowed; permission cards have no maximum, there 0 = never. (TcAgent-internal#680, TcAgent-internal#685)
- **Several ADS writes with one confirmation:** `ads_write` takes a list of variables with `writes`. The question shows all of them with their values, and nothing is written when one of them cannot be. (TcAgent-internal#679)
- **To the beginning of a message:** long answers, questions and cards have an icon in their lower right corner that jumps to their beginning, in the TcAgent Chat and in the Web Advisor. (TcAgent-internal#676)
- A single file can be registered as a reference source, not only a folder; the text of a PDF has spaces between the words of a table or a drawing. (TcAgent-internal#660)

### Changed

- **One look for the windows of TcAgent:** the settings window, its pages Sounds, Voice input and Inline completion, the formatter settings, the keyboard shortcuts, the condition window, the dialogs, the windows **TcUnit Tests**, **Knowledge** and **TcAgent Changes** and the notices above the chat (updates, sources, test builds) have rounded buttons and fields, slim scroll bars, more space and settings grouped in cards. The fields of a settings page are all equally wide, and **TcUnit Tests** shows the results as colored pills. The colors come from the theme of the IDE, light and dark; with high contrast the look of Windows stays. The chat follows. (TcAgent-internal#686)
- **Refactoring card and details of a tool call:** the card that asks before a refactoring shows the old and the new name, the reason, the affected objects and the warning set apart, and the change as a colored comparison with line numbers per object. The details of a tool call list the parameters one below the other, show the old and the new text as a colored comparison and the result below. The result is laid out too: labels and values, tree paths and files as links, code in color with a horizontal scroll bar for long lines; copying gives the text as it was. The name of an object on the card opens it at the changed line. All cards of the chat have the buttons, fields and scroll bars of the other windows, and colored icons that stay sharp at every scaling. (TcAgent-internal#698, #699, #701, #703)
- **Icons in the menus:** the ⋯ menu of the Knowledge window, the menu of a conversation, the context menus of the lists in Knowledge, of **TcAgent Changes**, **TcUnit Tests**, paths and @ references have icons, and the same command has the same icon everywhere. (TcAgent-internal#691)
- **Token and usage charts:** the bars in the token details of the chat and in **Usage and cost** are higher and blue, with an axis, labels and a slim scroll bar. A switch **Normal | Heatmap** colors them by the cost of an answer. A few very large values are drawn cut off and no longer press all others flat; a click on a bar marks its row in **Usage and cost**, too. (TcAgent-internal#684)
- **Splitters around the charts:** in the token details of the chat and in **Usage and cost** the areas above and below the chart can be resized with the mouse; the bars use the height, the table fills the window. The heights are remembered, a double-click on a splitter brings the default back. (TcAgent-internal#690)
- **Usage and cost**, grouped by day: the weekday stands behind the date (`2026-12-04 Fri`), in the table, the tooltips, the CSV export and `stats usage`. (TcAgent-internal#693)
- **Knowledge window, readable previews:** the tabs Files (skills, workflows, rules and all other Markdown files), Advisor and Feedback show formatted text in the font of the chat instead of raw Markdown in a code font. Backups lists the contents by folder, a skill or workflow with its files in one line. Feedback has a switch **Preview | Edit**; what is copied and shared stays the same. Code, diffs and the output of actions keep the code font. (TcAgent-internal#683)
- The web Advisor started by the IDE uses the proxy of the settings. (TcAgent-internal#671)
- `ads_symbols` shows the first 500 matches and says how many there are (`max` for more); in a large project one call returned 16 MB. (TcAgent-internal#647)
- `tc_boot_project` counts as a runtime action when it changes something: allowed targets only, with confirmation. `dryRun` and the call without parameters still only show. (TcAgent-internal#708)
- The permission card of the TcAgent Chat shows the input of the call, for example the command, next to the description. (TcAgent-internal#710)
- `tc_xml_set` only changes the project. Online commands and routes go through `tc_plc_online`, `tc_boot_project` and `tc_route_add`. (TcAgent-internal#708)
- **Documentation, diagrams:** redrawn in the style of TcAgent, in light and dark by the theme of the reader, and checked against the current state. (TcAgent-internal#712)

### Fixed

- **New menu entries after an update:** entries added by a newer version, like **QR codes for the I/Os** in the context menu of an EtherCAT master, could stay invisible in the IDE. (TcAgent-internal#706)
- **Status line after a card:** once you have answered a card in the chat, the line below the input box shows again what the agent does, no longer "Waiting for your answer". The answers of the agent end at the same right edge as its cards, so only your own messages reach the right side. (TcAgent-internal#702)
- **Update from the chat:** a failed installation in Visual Studio no longer goes unnoticed - the installer opens its window, which names what blocks it, and a message says when the old version stays. (TcAgent-internal#663)
- **Values of properties:** a PLC property is code, not memory, and reading it over ADS gave a wrong value, such as TRUE or a large number. `ads_read`, conditions, the Inline-Scope and the Web Advisor now say so instead of showing it, and `ads_write` no longer writes to one. `tc_watch` reads the value of the IDE, which is right for properties, too, or says why the IDE has none. (TcAgent-internal#689)
- **Resizing the IDE with a long chat:** moving a splitter or docking a window next to the TcAgent Chat no longer blocks the IDE for seconds. Only the messages in the view follow the new width at once, the others while the IDE is idle. (TcAgent-internal#682)
- **A late answer to a question counts:** the agent waits only for a while for the answer to a question card. An answer that came later was lost and had to be typed again; now the TcAgent Chat sends it to the agent as the next message. Not after Stop or New chat, and confirmations are not affected. (TcAgent-internal#680)
- TcAgent Chat, confirmation card (`tc_delete`, activation ...): Enter and Space no longer press **Don't execute**. The button had the focus, so confirming with Enter - as on the permission card - rejected the action, and the agent reported "Rejected by the user". The card now says that it needs a mouse click; Esc still cancels. `bridge.log` names what answered the card, and a card that went away because the chat was stopped is reported as not answered. (TcAgent-internal#637)
- Confirmations in clients with their own question dialog (e.g. Claude Code): the user now picks **Yes, execute** or **No, do not execute**. Before, the form had a checkbox that was off by default, and accepting it without the tick came back as "Rejected by the user". A question that nobody answered in time, or that was closed, is reported as not answered, no longer as a rejection; the time to answer is 15 minutes, as in the TcAgent Chat. (TcAgent-internal#637)
- `tc_boot_project` names the target system the autostart belongs to and says that TwinCAT keeps the setting there and not in the project - so it reads differently after a change of the target or an activation in the IDE, and saving does not store it. `tc_activate` warns when the autostart was on before the activation and is off afterwards. (TcAgent-internal#638)
- `ads_read`, `ads_write` and `tc_backup` read values through a variable handle; a whole `ARRAY OF STRING` could show old values. (TcAgent-internal#5)
- An IDE that ends with exit code 255 is reported as a crash, no longer as an ordinary end, and the report names the crash dump when Windows wrote one. One exit is no longer listed again and again in `ide-exits.jsonl`. (TcAgent-internal#480)

### Security

Update recommended for everybody: these points also exist in earlier versions.

- **Confirmations:** a runtime action asks in every case, and the question shows all values that decide what happens. (TcAgent-internal#708)
- **Knowledge sources of a solution:** the entries of `sources.json` and `skills.lock.json` are checked before Git gets them. The daily check does not fetch network shares named by a project. (TcAgent-internal#709)
- **Programs** such as Git are started with their full path. (TcAgent-internal#709)
- **Links to files in the chat** never start a program; its folder is shown instead. (TcAgent-internal#710)
- **Limits:** core dumps, project archives and very deeply nested conditions have an upper limit, a restored knowledge backup stays inside its level, and the sticker files of the Web Advisor are refused to other web pages. (TcAgent-internal#710)
- **Web Advisor:** the operator chat starts without any built-in tool of Claude Code and reads only the target of the settings. Requests from other web pages get no data and cost no PLC load, open live views are limited, and an order for the engineer is shown in full, without invisible characters and with its origin. (TcAgent-internal#658)
- `tc_lib_signatures` refuses a library name or version with path characters. (TcAgent-internal#658)

## [0.65.0] – 2026-12-24

Agents change single passages of a POU with `tc_plc_write` `edits` instead of sending the whole code. The TcAgent Chat shows usage and cost per period, project, model and question, the chat with ChatGPT (Codex CLI) runs the tools of TcAgent and shows its answer live, and the window TcAgent Changes no longer blocks the IDE. The built-in knowledge is the one of 0.64.0.

### Added

- `tc_docs`: configurable web search service. TcAgent brings none along: on the settings page Web search you describe the one you use in JSON (address, fields), so a changed or another service needs no new TcAgent. The API key is stored encrypted, **Test** makes a real search, and TcAgent counts its searches per month; `TcAgent.exe search`. (TcAgent-internal#592)
- TcAgent Chat: **Usage and cost** (⋯ menu, right-click on the context ring, token details) - tokens and cost of all chat answers over a period, per project, per model and reasoning effort, per question (= changeset), conversation, backend or workflow, with cost per answer, cache hit rate, 👍 rate, the month so far with a forecast, a chart and CSV export, and in a tab of its own the web searches of `tc_docs` (filter by period, project and search service, grouped by time, project, search service or client, with chart, CSV export and this month against the free searches of a plan). One record per answer is kept locally in `%LOCALAPPDATA%\TcAgent\usage` and stays when conversations are removed; saved conversations are taken over once. `TcAgent.exe stats usage` shows the same on the command line (`--period`, `--since`/`--until`, `--by`, `--project`, `--model`, `--format table|csv|answers-csv|json`). (TcAgent-internal#620)
- TcAgent Chat: the figure keeps its word. After its sarcastic quip about the chat window (mouse back for the third time within 10 seconds) it leaves 💩💩💩 in the input box, behind a question that is being typed; nothing is sent by itself. Own quips can do the same with `"chat"` in `sounds.json`. (TcAgent-internal#635)
- `tc_plc_write`: single passages of the code can be changed with `edits` (part, old text, new text) instead of sending the complete declaration or implementation. The old text must occur exactly once, several edits apply all or not at all, the rest of the code stays untouched; `dryRun`, `expectSolution` and the diff in the TcAgent Chat work as before. ([#13](https://github.com/ThorstenBrach/TcAgent/issues/13))
- **TcAgent Changes**, tab Actions: the newest decision of a changeset shows its cost and tokens, so they stay visible after the review; one decision over several changesets shows the sum. The cost now also appears by itself as soon as the answer is finished; before, only after the next change. (TcAgent-internal#642)

### Changed

- `tc_sfc action=renumber`: the targets of jumps keep a prefix of their own (`J020` among `N000`, `N010`, `N030`); `jumpPrefix` sets it. Before, every step got the same prefix. (TcAgent-internal#554)
- `tc_test_run` and the TcUnit Tests window say at once when no PLC task calls the program with `TcUnit.RUN`, and how to add the call; before, the run waited until its timeout with every test "not run". (TcAgent-internal#636)
- `ads_symbols` lists an array with more than 100 elements as one symbol and reads its elements only when the filter names one (`MAIN.aUnits[3]`); one very large array no longer makes the call take minutes. (TcAgent-internal#5)
- TcAgent Chat with Claude Code: a missing or expired login is shown as an error with a **Sign in** button (opens a terminal with `claude auth login`); the next question continues the conversation. Other errors of Claude Code (limit reached, server error) are error lines too, no longer an answer to rate. ([#12](https://github.com/ThorstenBrach/TcAgent/issues/12))
- docs/OFFLINE.md: the status of the local model names what was tested instead of saying that no setup was tested.
- README and docs/USER_GUIDE.md: the ChatGPT desktop app can start local MCP servers according to the OpenAI documentation; the old text said it connects by URL only.

### Removed

- `tc_docs`: the search service `google:` of `TCAGENT_SEARCH`. Google ends its Custom Search JSON API on 2027-01-01; with the old setting the tool says so. Without a search service the AI client searches the web itself, as before. (TcAgent-internal#592)

### Fixed

- TcAgent Chat with ChatGPT (Codex CLI): the answer appears as soon as it is finished; before, only after the Codex process had shut down, which could take minutes. Its texts and tool calls are now shown while it works. (TcAgent-internal#644)
- TcAgent Chat: the segments of a path can be clicked also when the agent left out its middle (`TIPC^…^FB^Method`); the object is looked up in the open solution. (TcAgent-internal#643)
- **TcAgent Changes** no longer blocks the IDE for seconds after every write of an agent when many objects are changed (Visual Studio then showed its yellow bars about a slow extension): only objects that changed are drawn again, only the part in view is drawn, and several writes in a row become one refresh. (TcAgent-internal#641)
- TcAgent Chat: the cost of a question is no longer too high when the agent continues an earlier session (a reopened conversation, or a session that went on in another conversation): Claude Code's session total then still contains the earlier cost, which went to the first new answer. Costs saved before are corrected when they are shown and in **Usage and cost**; amounts always have two decimals. (TcAgent-internal#620)
- TcAgent settings, Target systems: the list has its column headers again (Status, Name, AMS Net ID, May, Until, From). (TcAgent-internal#639)
- Review of agent changes: code an agent writes with `tc_plaintext` import now shows in TcAgent Changes (every object the import changes or creates); before, only the checkpoint covered it. The checkpoint export no longer fails on the project's `.tmc` file. (TcAgent-internal#629)
- `tc_plc_create` kind `interface_property` creates the Get and Set accessors again (interface properties use their own accessor subtypes); the same for GET/SET and for new methods of an existing interface in a `tc_plaintext` import. The text of such an accessor is never read or written any more, because that could hang and end the IDE (also before a refused write, for the change log). (TcAgent-internal#630, TcAgent-internal#631)
- `tc_hmi_symbol` map: STRING(n) and WSTRING(n) with a length other than 80 get the schema `String`, which the HMI client resolves (bindings to such symbols were silently ignored). (TcAgent-internal#632)
- TcAgent Chat with ChatGPT (Codex CLI): tool calls such as `tc_activate` were cancelled with "interactive approval is unavailable in exec mode" before TcAgent was called. The chat now approves the tools of TcAgent for its own Codex runs; TcAgent's own confirmation before runtime actions stays. TcAgent now also learns which IDE and which chat question a call of Codex belongs to. ([#10](https://github.com/ThorstenBrach/TcAgent/issues/10))
- TcAgent's confirmation reaches the IDE of the chat also when the first call of an answer names its target system and TcAgent is not connected to an IDE yet (for example "switch TwinCAT to Config mode" in the chat with ChatGPT). Before, with more than one IDE open, the action was refused because the confirmation could not be shown. ([#10](https://github.com/ThorstenBrach/TcAgent/issues/10))
- The agent guide for GitHub Copilot, Gemini CLI and Codex CLI (`agents/TCAGENT_GUIDE.md`) has the same content as the skill for Claude Code again: single passages with `edits` in `tc_plc_write`, embedded step actions, ST pitfalls, waiting for an open question. docs/TOOLS.md: TcAgent Changes also records `tc_plaintext` import. (TcAgent-internal#646)

## [0.64.0] – 2026-12-20

The built-in knowledge in this version is TcAgent_Knowledge 1.2.0 plus the skills `plc-st-semantics` and `plc-sfc-step-chain` and examples without type prefixes. Agent changes are reviewed like in VS Code: the ST editor shows what an agent changed and the new window TcAgent Changes lists every change per chat question, with accept, reject and undo. The TcAgent Chat gets voice input, @ references to the Solution Explorer and a keyboard shortcut overview; the ST editor gets AI inline completion; a naming style setting decides about type prefixes.

### Added

- Change log for the review of agent changes: every change of an agent with `tc_plc_write`, `tc_plc_create`, `tc_delete`, `tc_sfc` and `tc_xml_set` is recorded per object (state before the first change of the agent session and after the latest one) in `<solution>\.tcagent\changes`, excluded from Git. New tool `tc_changes` (list, diff, keep, revert, undo, checkpoints): ST text is reverted per block and only while its lines still read as the agent left them - lines edited afterwards are a conflict and are never overwritten; added objects are deleted again with a backup, deleted ones come back from their backup, SFC chains and configuration go back as a whole. Before the first change of an agent session the whole PLC project is exported as a checkpoint (the last 10 kept). The agent learns about reverts with its next tool result. Settings `TCAGENT_CHANGES`, `TCAGENT_CHANGES_CHECKPOINT`. (TcAgent-internal#434)
- New window **TcAgent Changes** (View > Other Windows, the **Agent changes** icon in the chat's status row): a tree of the changed objects in the project structure with the Solution Explorer icons and the open changes per object and folder (methods below their function block; ✓ / ✕ on the row under the mouse or selected; right-click a folder to accept or reject it as a whole; the object in view is marked while scrolling, without selecting it) and the changes in two views: **Side by side** (old code left, new code right, rows aligned, ✓ / ✕ per change in the middle, long unchanged parts folded) or **Below each other** (diff blocks, old lines red, new lines green, with context lines), in the ST colours of the editor. **Accept** / **Reject** per line (✓ / ✕ over the line number, or the line's context menu), per change, per object and **Accept all** / **Reject all**; the object and block buttons stay at the visible right edge. Rejected changes can be applied again (**Show reviewed**); the object name opens it in the editor; **Compare** shows the whole object before the agent and now side by side in the compare window of the IDE. `tc_changes` keep/revert/undo without `path` act on all open objects, `line` decides one line. While changes are open, a bar above the chat input shows **N objects changed** with an **Overview** pill, **Accept all** / **Reject all**; the window opens by itself (without the focus) when an agent changes another object (`TCAGENT_CHANGES_WINDOW`). The tab **Actions** beside **Structure** lists every accept and reject in order (line, block, object, folder, changeset, all - also from the editor and the chat bar); ↶ takes one back, ↶ in the toolbar the newest one. Undoing a reject puts the agent's code back; it is refused when the code or the change was edited since, and later actions on the same objects go back with it after asking. `tc_changes action=back`, `TcAgent.exe changes back`. Rejects and undos no longer run `tc_check` each (seconds per click): the window runs one `tc_check` once every change is decided (`tc_changes action=check`, `changes check`). A third tab **Git** (*Coming soon*) says what it is going to do. (TcAgent-internal#434, TcAgent-internal#627)
- TcAgent Changes: every question in the TcAgent chat is its own **changeset**. Two tasks run one after the other without accepting in between show up as two nodes at the top of the tree (the number of the question in the chat - a new chat starts at 1 again -, the time, the object count, ✓ / ✕ for the whole changeset, and the question below in up to two lines), each with its project structure below; the second one shows only what the second question changed. Rejecting an earlier changeset while a later one changed the same objects rejects the later one first, after asking. The tab **Actions** marks every row with the badge of its changeset (grey for earlier chats); selecting a changeset in the tree fades the rows of the others. Other clients (Claude Desktop, Claude Code in a terminal, Copilot) keep one changeset per session, without a number. (TcAgent-internal#625)
- ST editor: the lines an agent changed are tinted green directly in the TwinCAT editor (also in DUT, GVL and action editors); each block has a bar **New | Old | ⇆ | ✓ | ✕** - **Old** shows the code before the agent in place, in red (display only; greyed out when there was nothing before), ⇆ opens the side-by-side view in **TcAgent Changes**, ✓ accepts (the code stays, marked reviewed) and ✕ rejects (the old lines come back) - like agent edits in VS Code. Lines edited after the agent are orange and cannot be rejected. `TCAGENT_CHANGES_OVERLAY=0` switches it off. (TcAgent-internal#434)
- TcAgent Chat: **voice input** – dictate a question into the input box. A microphone button in the input row (click starts and stops, hold = push-to-talk, Esc cancels), *Tools > Dictate into the TcAgent Chat* with **Ctrl+Shift+Alt+M** (command `Tools.TcAgentDictation`), a red dot with the time and a level meter while recording. The text goes into the input box at the cursor (optionally sent right away). Off by default; switched on and set up in **Settings > Voice input** (or right click on the microphone): built-in **Whisper** (offline, on the CPU, in `TcAgent.exe stt` - not inside the IDE). The speech recognition (whisper.cpp) is not in the package: switching on installs it with the chosen model (`base`/`small`/`large-v3-turbo-q5_0`) into `%LOCALAPPDATA%\TcAgent\voice`, from nuget.org / whisper.cpp's model repository through the TcAgent proxy or from an offline folder, checked against fixed checksums; *Remove* deletes it again. A `voice.json` on the company or team level can switch voice input off, allow only the built-in Whisper or name the offline folder or an **external service** with the OpenAI-compatible `/v1/audio/transcriptions` (whisper.cpp server, Speaches, LocalAI or a cloud service; the key only as the name of an environment variable; addresses outside the PC are marked). Language like the answer language, microphone choice, the names of the open project as a hint for the recognition, a 5-second test. The audio stays in memory and is never written to disk. New third-party component: Whisper.net (MIT); whisper.cpp (MIT) is downloaded only when voice input is switched on. New command `TcAgent.exe stt status|install|download|remove|serve`. (TcAgent-internal#573)
- ST editor: **inline completion** – AI suggestions while typing, shown in green at the cursor (blocks with code below them in a box right of the code, in the editor's syntax colours); Tab or a click takes them, Ctrl+Right one word, Esc drops them, **Alt+.** asks for one or for another one, blocks of 3+ lines have buttons ✓ / ↻ / ✕. Suggestions follow the formatter rule for THEN and the naming style; lines that assign to undeclared names are left out. Off by default; **Settings > Inline completion**: built-in model server (llama.cpp `llama-server` and a Qwen2.5-Coder base model `0.5b`/`1.5b`/`3b`/`7b`, not in the package - installed on switching on into `%LOCALAPPDATA%\TcAgent\completion` from github.com / huggingface.co through the TcAgent proxy or from an offline folder, checked against fixed checksums; *Uninstall* deletes them; graphics card via Vulkan or CPU; ends after N minutes without a suggestion and with the IDE) or an own OpenAI-compatible server (`/v1/completions` with prompt + suffix); typing pause or hotkey only. A `completion.json` on the company or team level can switch it off or on, forbid the own server or name the offline folder. Context: the project's types the object uses (structures with their sub-structures, function block interfaces, enums, global variables) from the saved object files; a suggestion with a member its type does not have is dropped (switchable). New command `TcAgent.exe complete status|install|download|remove`. (TcAgent-internal#587, #611, #612)
- TcAgent Chat: **@ references to the project tree** – type **@** in the input (or click the new **@** button) and click an element in the **Solution Explorer**: `@Name` goes into the input and the cursor back into the chat. Typing after the @ searches the TwinCAT tree by name (PLC, Motion, tasks, TcCOM, C++, I/O devices down to the terminals); arrow keys, Enter/Tab and Esc work as in the prompt list; the first entry is the element selected now, and a click on the already selected element takes it as well. Every `@Name` shows as a **pill** in the input and in the sent question: click = show in the Solution Explorer, Ctrl+click = open, right-click = copy raw path / remove; Backspace removes the whole `@Name`. The Solution Explorer context menu has **Mention in TcAgent Chat (@)** next to *Copy Path*. On Send, every `@Name` in the question goes to the agent with its raw tree path (`TIPC^…`), even with *Send editor context* off. Project elements the answer names as code (`MotorFB`) are pills too (show / open), libraries under *References* included. (TcAgent-internal#619)
- **Naming style** for new names: with or without type prefixes (Hungarian notation). Tools > TcAgent settings, new page **Code style** (`TCAGENT_NAMING_STYLE`): *as in the project* (default – TcAgent counts the existing names of POUs, DUTs, GVLs and variables and follows the majority; with a mixed or empty project the agent asks once and saves the answer in the project), *without prefixes* (`MotorFB`, `Speed`) or *with prefixes* (`FB_Motor`, `fSpeed`). Per project in `.tcagent\config.json` `"namingStyle"`, which wins. `tc_coding_rules` starts with the effective style and where it comes from; `tc_coding_rules_add namingStyle=…` saves it. Existing names are never renamed. (TcAgent-internal#594)

- TcAgent Chat: a **keyboard symbol** at the right end of the status line (next to Knowledge and Settings) opens **Keyboard shortcuts**, a list of every TcAgent function with its key, grouped (code editor, inline completion, whole IDE, chat input, @ references, prepared prompts, popups and cards, paths in the chat, TcAgent windows). It shows the keys in effect now: the hotkeys from `chat-backends.json` (marked *off* when switched off), the hotkey of the inline completion and the key Visual Studio has bound to `Tools.TcAgentDictation`; the tooltip says where a key is changed. Search (Ctrl+F), double-click or ▶ runs a function that has a command, *Copy as text*. (TcAgent-internal#618)

### Changed

- TcAgent Chat: the buttons of the input row wrap into columns when the chat is narrow, instead of being cut off. (TcAgent-internal#624)
- TcAgent Chat: **Attach** and the attachment chips use a line icon that follows the theme instead of the paper clip emoji. (TcAgent-internal#626)
- TcAgent Chat: the suggestions of inline completion use the green of the agent-change diff. (TcAgent-internal#587)
- TcAgent settings: **Sounds** and **Voice input** are pages of the settings window instead of entries that opened a dialog of their own. A page that does not fit scrolls; the window's **Save** and **Discard** take them along with the other settings, their changes stay while switching pages, and closing or Reload asks first. The chat opens the settings window on that page instead of a dialog of its own (⋯ > Sounds > Sound settings …, right click on the speaker or the microphone). The Formatter settings keep their own window. Voice input: the microphone sits right next to Send; a right click lists the microphones to choose from (the same setting as in the settings) besides *Voice input settings …*; **Uninstall …** next to *Install*; when the chosen Whisper model is missing (download not finished) the dictation uses an installed one instead of opening the settings; the level meter (while dictating and in the test) is green, yellow and red like in audio programs (in dB) and a quiet microphone is raised before the recognition; optional stop after N seconds without speech (`"silenceStopSeconds"`); a shorter, multi-line tooltip on the microphone; the built-in Whisper runs on the **graphics card** (Vulkan runtime, 13 MB more on install, falls back to the CPU; *Use the graphics card*, `"gpu"`) and on more CPU cores, the status line shows GPU/CPU and the time; *Keep the model in memory for N minutes* (`"keepLoadedMinutes"`, default 10, 0 = free at once); the built-in Whisper shows the text already while speaking (a pass every ~1.5 s, the final pass at the stop replaces it; `"live"`, on by default); a third, opt-in recognition **Windows voice typing (Win+H)** (a click on the microphone presses Win+H into the input box, the next click ends it; audio goes to Microsoft, yellow warning; forbidden by `"api": false`); the external service always shows a yellow warning where the audio goes. (TcAgent-internal#616)
- All **Browse …** buttons that choose a folder (Settings, e.g. *Folder with test builds*; Knowledge window: folder fields, backup folder, folder with documents; Export/Import ST text folder; voice input *Install from folder …*) open the Windows Explorer folder dialog with an **address bar**, so a path can be pasted or typed, instead of the old folder tree "Browse for folder". It opens at the folder in the box (or the nearest existing folder above it). The old tree is only shown when the Explorer dialog cannot be created. (TcAgent-internal#615)
- TcUnit enable bools: `RunSuite` / `Run_<TestMethod>` without prefixes are recognized like `bRunSuite` / `bRun_<TestMethod>` (TcUnit window, `tc_test_run`, `TcAgent.exe tcunit`); `tc_test_skeleton` spells them like the existing suites, otherwise in the naming style. (TcAgent-internal#594)
- The agent guide and skill no longer push type prefixes: examples without prefixes, the TcUnit rule names both spellings, `docs/coding-rules.example.md` leaves prefixes to the naming style. Built-in knowledge: the patterns of `plc-st-patterns` are named `DebounceFB`, `HysteresisFB` … and follow the project's naming style. (TcAgent-internal#594)

### Fixed

- TcAgent Chat: the icons of the **⋯** menu follow the menu colour of Visual Studio, so they are light in the dark theme. (TcAgent-internal#621)

## [0.63.0] – 2026-12-18

The built-in knowledge in this version is TcAgent_Knowledge 1.2.0 plus the new skills `plc-st-semantics` and `plc-sfc-step-chain`. The TcAgent Chat gets ratings and an action bar under each answer, readable tree paths, clickable file paths, compacting and the number of open cards; the Knowledge window gets the tab Ratings; the Solution Explorer gets Copy Path.

### Added

- TcAgent Chat: the answers of a **saved conversation** that is shown again have the action bar too, with the rating given before; rating, deleting and regenerating work there like under a new answer. (TcAgent-internal#579)
- Knowledge window, tab **Platforms**: **Delete …** (Del) works on several selected platforms with one question; platforms of a connected folder are detached, their files stay. (TcAgent-internal#59)
- TcAgent Chat: a symbol in front of the token profile, the **model** and the **effort** in the input bar; without a choice both just say *Default*. (TcAgent-internal#42)
- TcAgent Chat: two buttons at the right end of the status line open the **Knowledge** window and the **Settings**. (TcAgent-internal#42)
- TcAgent Chat: the **TcAgent figure** reacts when the mouse keeps coming back: on the third tooltip within 10 seconds a cloud shows the quip of the voice character (one each for Normal, Serious, Funny and Sarcastic; Random takes all four in turn, in a new order each round), in German or English, with a pause you set in the Sound settings (default 30 seconds, `0` = none). It is also spoken, but only with the sound mode *Always* (the IDE is in front when the mouse is there). (TcAgent-internal#600)
- TcAgent Chat: **compact the conversation** – right-click the context ring (or the button in its details) and choose *Compact conversation*: the agent summarises the conversation so far and goes on with the summary. Works with Claude Code and with ACP agents that offer a compact command; greyed out for backends without a session of their own (Codex, Gemini: New chat empties the context) and while an answer runs. From 80 % the ring's tooltip recommends it. With Claude Code the ring and a line in the chat (*context 64 % → 12 %*) show the new fill right after compacting, without a question to the model. (TcAgent-internal#599)
- TcAgent Chat: the tooltip of the **context ring** in the input bar is a cloud with a table (context, last question, conversation, cost), like the statistics of an answer. (TcAgent-internal#598)
- TcAgent Chat: **file paths** in cards and answers (`C:\...`, `C:/...`, `\\server\share\...`, `%LOCALAPPDATA%\...`, also in commands and `code`) are links: click shows the file in Windows Explorer, Ctrl+click opens it with its app (programs and scripts are never started, only their folder is shown), right-click copies the path. A path that does not exist on this PC is only copied; right-click shows its nearest existing folder. Network paths (`\\server\...`, mapped network drives) are only checked when clicked, never while the text is shown. (TcAgent-internal#596)
- Knowledge window: new tab **Ratings** next to Feedback: the 👍 / 👎 of the chat answers per backend and model (the best share of good answers on top, models with fewer than 5 ratings greyed at the end), the most frequent reasons of a 👎, and every rated answer with its comment and question. A double-click jumps to the answer in the chat, or shows it as text when another conversation is open there. Ratings can be deleted: one, several, or all of a model (right-click on the model). The menu also opens the feedback file at the rating and the skills, lessons and workflow the answer used. (TcAgent-internal#597)
- TcAgent Chat: a rating also keeps which **skills**, **lessons** and which workflow step the answer used (names and ids only); the Ratings tab shows them in the column *Used*, the tooltip with the titles of the lessons (*none* = nothing used, *–* = rated with an older version). The **Files** tab has a column *Ratings* per skill, workflow and lessons file. A rating keeps a fingerprint of the text the answer used: after a change the file starts again, its former ratings are shown as *older*. A skill the agent loaded earlier in the chat counts too when the question or the answer names it. (TcAgent-internal#603)
- Solution Explorer: **Copy Path › Readable / Raw (^)** in the context menu of PLC nodes (next to Export/Import ST) and of I/O, Motion, task, TcCOM and C++ nodes: `PLC › PlcProject › POUs › FB_Blinker` or `TIPC^PlcProject^PlcProject Project^POUs^FB_Blinker` for the agent and the `tc_*` tools; several selected nodes give one path per line. Below an I/O terminal also **Relative to terminal**: the positions from the terminal on, counted from 0 (`{0}^{0}^{2}`). (TcAgent-internal#595)
- TcAgent Chat: the *details* box of a tool call has a **copy button** in its top right corner (parameters and result). (TcAgent-internal#590)
- TcAgent Chat: **readable tree paths** – `TIPC^Machine^Machine Project^POUs^ConveyorFB` is shown as `PLC › Machine › POUs › ConveyorFB` in tool lines and on cards; on cards it is a breadcrumb (click = show in Solution Explorer, Ctrl+click = open, `…` = hidden segments, context menu/Ctrl+C = copy the raw path). In answer texts (also in `code`) paths become breadcrumbs too. Tools, arguments, logs and Copy keep the raw `^` path. New setting `TCAGENT_PATHS` (Settings › General, `readable`/`raw`). All cards (also questions) show raw paths as breadcrumbs; the agent guide asks the agent to write full raw paths in backticks, which the chat then renders as breadcrumbs. (TcAgent-internal#575)
- TcAgent Chat: the **elapsed time** of the running turn, live as *⏱ 1:23* at the right end of the top row of the input box (also while a card waits); the status line and *Done in …* show `m:ss` too. (TcAgent-internal#588)
- TcAgent Chat: an **action bar under each finished answer** – 👍 / 👎 / Regenerate / Copy / Delete. Ratings go into the local feedback store with the metadata of the turn only (no question text or code); a 👎 has a picker with reasons, a comment and "Let the agent propose a lesson" (confirmed on a card), and with reasons or a comment it creates a feedback entry. Regenerate sends the question again and asks first when the turn changed something; Delete removes the question and answer from the conversation and its saved history. `TcAgent.exe stats` shows the ratings per backend, model, workflow and tool and the top 👎 reasons; new `TcAgent.exe feedback rate --file <json>`. The *Copy* link in the answer header moved into the bar. The bar uses line icons (Fluent UI System Icons, MIT) that follow the light and dark theme; a rated thumb is shown filled. (TcAgent-internal#579)
- TcAgent Chat: the number of **open cards** in a bubble left of the elapsed time in the input box (it never covers a card) (*"2 cards waiting for you · thinking …"*) and in the tab caption (*TcAgent Chat (2)*), so a card that scrolled out of view is not missed. The mouse on the bubble lists the cards, a click scrolls to the oldest and highlights it. (TcAgent-internal#580)

### Changed

- Knowledge window: every empty list and detail area looks the same (one quiet line in the normal font). The **detail area** of a tab folds to one line while nothing is selected, so the list gets the space, and opens with the split as it was. The Overview shows the tiles and the workflow table only after the first workflow run. (TcAgent-internal#508, TcAgent-internal#516)
- TcAgent Chat: answers render Markdown **quotes** (`>`, also with headings, lists and tables inside) in a frame with a bar on the left and a copy icon in its top right corner, and `---` as a thin line, instead of showing the raw characters. (TcAgent-internal#591)
- `tc_delete` deletes several objects with **one** confirmation: the new parameter `paths` (full tree paths, at most 50) shows one card that lists every object, with its backup and warnings; if one backup cannot be written, nothing is deleted. The agent guide asks to collect the candidates of a clean-up first and delete them in one call. Confirmation and choice cards of TcAgent (delete, activation, refactoring ...) are now kept in the chat history with the answer, like the question cards. (TcAgent-internal#586)
- TcAgent Chat, **Work sound**: the typing sound now follows the agent's tool calls instead of a fixed timer. A tool call types if the last typing at a call start is one interval ago (the typing of a long call, for example a wait, does not count), and a call that still runs after one interval types again, every interval. The interval is a number with a unit (seconds or minutes, 0 s to 60 min, default 10 s, `0` = every tool call), saved as `"workSoundIntervalSeconds"`; the old `"workSoundIntervalMinutes"` is taken over. (TcAgent-internal#581)
- Agent guide: results go stale after a change (only a new `tc_check`/`tc_build` counts, an unfinished build is pending), and every report says how far a change is proven (read, checked, built, unit-tested, operator-tested, tested on the target or at the machine); the user's verb is taken literally (add = new object, change/fix = the named one); `TON`, `TOF`, `TP`, `R_TRIG`, `F_TRIG` need no signature lookup; installed, referenced, documented and licensed are kept apart; documentation searches answer from the hits and stop after 3 searches without one; each PLC project compiles alone; more run-time traps in the new skill `plc-st-semantics`. (TcAgent-internal#584)
- Built-in knowledge: new skill `plc-sfc-step-chain` (build and restructure SFC step chains: step names, transitions, embedded step actions, a timeout on every wait, layout). (TcAgent-internal#553)
- Built-in knowledge: new skill `plc-st-semantics` (references and pointers, FB_init/FB_exit and online change, RETAIN/PERSISTENT, data shared between tasks, `__NEW`, strings and arrays, conversions, interfaces), notes on asynchronous blocks in `plc-st-patterns`, "Not for ..." in every skill description, a baseline of existing errors in `plc-fix-compile`, hand-over to subagents in the reviews, proof levels at the end of the workflows. (TcAgent-internal#584)
- Agent guide: after a failed call with a wrong or missing parameter the agent corrects it and repeats it once, then reads the current state instead of trying more variants; a writing call with an unclear result is never repeated before reading back whether it was applied. (TcAgent-internal#593)
- Built-in knowledge: `plc-st-semantics` adds structure layout and padding (`pack_mode`, `MEMCMP` over padding, data exchanged as bytes, `UNION`, 32/64 bit), exceptions (`__TRY`/`__CATCH`, which builds and platforms), conditional code and suppressed warnings (a branch that is not active is not compiled; `warning disable` only with the user's OK), `call_after_init`, `init_on_onlchange`, `no_copy` and `VAR_GENERIC CONSTANT`; `plc-debugging` reads the task information for timing faults. (TcAgent-internal#593)
- Code examples of the built-in knowledge, the example coding rules and the formatting of the TcAgent PLC library: 2 spaces instead of tabs, THEN, ELSE and ELSIF on their own line, every condition in brackets. (TcAgent-internal#585)

### Fixed

- TcAgent Chat: a disabled *Answer* button on a question card is readable (it was white on light grey), and the tables in the token details show their column headers again. (TcAgent-internal#601)
- TcAgent Chat: the line of a tool call that asked with a card changes from ◐ to ✓ / ✗ when the call ends. (TcAgent-internal#601)
- TcAgent Chat: the cost per question is right when a saved conversation continues; before, the first question after that got the cost of the whole session. In a conversation saved by an older version that question shows no cost; rows saved with a wrong cost stay as they are. (TcAgent-internal#602)
- Update from the chat (**Download and install …**) and `TcAgent.exe update`: the releases 0.60.0 to 0.62.0 lacked the checksum file `SHA256SUMS.txt`, so the download failed; releases have it again. (TcAgent-internal#607)

## [0.62.0] – 2026-12-17

The built-in knowledge in this version is TcAgent_Knowledge 1.2.0 (unchanged). TcUnit test output, Stop for chat runs and no more autostart switching, proxy for the chat's AI clients, license diagnosis, PLC load after activation instead of an Invalid port, SFC embedded actions, ads_write TIME and many fixes.

### Added

- TcAgent settings, new page **Proxy**: **Proxy for the chat's AI clients** (`TCAGENT_PROXY`, `TCAGENT_NO_PROXY`). The command-line clients the TcAgent Chat starts read `HTTPS_PROXY`/`HTTP_PROXY`, not the Windows proxy; with an old value from the IDE's environment Copilot CLI could not fetch GitHub's MCP policy and blocked the tcagent server ("1 MCP server was blocked by policy"). `system` takes the Windows proxy (also a PAC script), an address sets one, `none` removes it; only the started client gets it, nothing on the PC changes. **Test** connects to api.github.com with the value in the box. When a client reports the blocked policy, the chat shows a hint with the proxy it got. (TcAgent-internal#569)
- TcAgent settings: the three settings of the chat backend *Local model* moved from *General and mode* to a page of their own, **Local model**. (TcAgent-internal#569)
- TcAgent settings: a splitter between the list and the details on every page; its position is kept (`bridge\settings-window.json`), a double-click goes back to the default. (TcAgent-internal#569)
- `tc_sfc write` attaches new embedded step actions: an `EMBEDDED _aN010_active` line under a step that does not have it yet creates the action (or turns an existing plain action into an embedded one) and links it to the step as its active action, in the same re-import with rollback. The new `actionCode` parameter gives the code of the created actions. Before, the write was refused with "attach new embedded actions in the IDE", and agents patched PLCopen XML themselves. (TcAgent-internal#552)
- Tools menu: **Inline-Scope at the cursor (TcAgent)** opens the Inline-Scope of the variable at the cursor, as Ctrl+Alt+T does. (TcAgent-internal#549)
- TcAgent Chat, **⋯** menu: a group **Actions** with Format ST code, Condition at the cursor, Inline-Scope at the cursor and Rewrite condition … (the entries of the Tools menu, on the editor that was active last), and a submenu **Logs** under "Setup and help" with the entries of **Tools > TcAgent logs**. (TcAgent-internal#549)
- TcUnit: the runtime messages a test writes while it runs (`ADSLOGSTR` ...) are its **Output** - in the details of the TcUnit Tests window, the HTML report, `last.json`, JUnit `system-out` and the `tc_test_run` result, also for passed tests. A message goes to the test it names, otherwise (local runtime) to the only test that ran at that time. (TcAgent-internal#411)

### Changed

- Knowledge window, Sources tab: a second splitter between "Installed from sources" and the selected item with its output; the output fills the area below it. The split is kept per tab, a double-click on a splitter restores the default. (TcAgent-internal#567)
- TcAgent Chat, Tokens dialog: the "Question" column starts at 190 px, so the table fits without a horizontal scroll bar. (TcAgent-internal#541)
- Installation guide, step 5: a table with install command, sign-in and account for each command-line client (Claude Code, GitHub Copilot CLI, Gemini CLI, Codex CLI, OpenCode with a local model), the Node.js versions for the npm variants and links to the vendors' guides. The Marketplace page says that the TcAgent Chat needs one of these clients and links there. (TcAgent-internal#544)

### Fixed

- `tc_activate` no longer leaves a PLC port Invalid when boot project autostart is off (before: `Port_NNN.tmc` missing, LoadTMC error after the first activation of a new PLC project): after the activation it logs in to each PLC without autostart, loads the program and leaves it in Stop (autostart unchanged), and names the cause and the ways out if a port still ends Invalid. `tc_activate` and `tc_plc_online login=true` first select the PLC project in the Solution Explorer, because the IDE logs in to the active PLC project, not to the one named. Whether the boot project starts by itself stays the user's choice: `tc_plc_project_add` leaves it as the template has it, switches it only with `bootAutostart=true|false`, and says the state in its result. (TcAgent-internal#557)
- `tc_plaintext` / `TcAgent.exe st`: keywords (METHOD, END_VAR ...) and empty lines inside block comments `(* *)` - also nested - and `//` comments are comment text now. Objects whose declarations keep the old declarations as a comment round-trip exactly instead of "inside a block" / "not indented" errors. (TcAgent-internal#560)
- Tasks of PLC projects (TcAgent-internal#556): `tc_delete` of a TIRT task that PLC task references use warns in the question and the result (the PLC would lose its process image and links) and suggests `tc_task action=assign` first. `tc_xml_set` reads the item back and reports values that did not stick - for the task context of a PLC instance "NOT APPLIED" with a pointer to `tc_task assign`. `tc_plc_project_add` names the task the new PLC runs in and whether the template created one. `tc_task action=assign` also rebinds a task reference that has the right name but is linked to another task (tree label "PlcTask (PlcTask1)"); `tc_xml_set` on a context notes that it does not move the task reference.
- `tc_runtime_mode mode=config` on a remote target no longer reports "Config mode not reached" while the target switches: it polls port 10000 with a new connection each time and waits up to 120 s for a remote target (30 s locally). (TcAgent-internal#562)
- `tc_test_run` right after an activation: ADS 1810 ("server is in invalid state") is waited out (up to 30 s) instead of failing, and a run that ended with an infrastructure error makes the next run download again instead of skipping the download and hanging with the PLC in Stop. (TcAgent-internal#559)
- `tc_test_run` / `TcAgent.exe tcunit run` no longer switches the boot project autostart on for the activation and off again afterwards. With autostart off it loads the program through the IDE after the activation (login, download, Stop), the same way as `tc_activate`; the autostart stays as the user set it. (TcAgent-internal#571)
- TcUnit Tests window: **Stop** now also works for a run started from the chat (`tc_test_run`). Before, the buttons were disabled and a hanging run could only end with its timeout; now the run resets the PLC and ends as "cancelled" in the chat. (TcAgent-internal#572)
- `tc_library action=ensure_tcunit` no longer fails with "no shipped TcUnit library found" when the TcUnit shipped with TcAgent is missing but TcUnit is installed in the library repository: it uses the installed one and says which version. (TcAgent-internal#565)
- `tc_io_add kind=raw` and TOOLS.md: how to create PROFINET modules from a GSDML (`subType` = 1-based position in the ModuleList, slots in creation order, check `ModuleIdentNr`). (TcAgent-internal#563)
- Built-in guide (SKILL.md): a short section "ST pitfalls" - keywords as names (C0009/C0189/C0007), no short circuit with NaN (use OR_ELSE/AND_THEN), every VAR_INPUT in method calls, library placeholders, no build while logged in. Agents needed many check/build rounds for these. (TcAgent-internal#561)
- `tc_activate` explains the license error 0x98110724 ("Unknown error 2551252772"): it names the missing license from the runtime messages, says that a 7-day trial only holds the licenses the project needed when it was generated, and points to an expired trial or one in the wrong folder. `tc_licenses` lists the `*.tclrs` files of both license folders (ProgramData for 4026, Target\License for 4024) with expiry and order numbers - read only. (TcAgent-internal#558)
- `tc_plc_project_add`: when the IDE gives the new PLC project in a broken state (`OverflowException` from `PathName`, seen with the first PLC project of a solution), the tool no longer fails although the project was created. It looks the project up again; if it stays broken it says so in its own result and tells the agent to have the solution reloaded and to check with `tc_tree` before going on. `tc_tree` shows such an item with a note instead of failing for the whole tree. (TcAgent-internal#546, #403)
- Installation guide, troubleshooting "TwinCAT automation interface not registered for 64-bit": `regtlibv12.exe` is missing on many PCs, so the fix is now a short PowerShell script that registers `TCatSysManager.tlb` for 64-bit with `LoadTypeLibEx`; `TcAgent.exe doctor` points to it. (#9, TcAgent-internal#568)
- `ads_write` can write TIME, LTIME and TOD variables (and DATE/DT with IEC literals): before, every value failed with "Invalid cast from 'System.String' to 'System.TimeSpan'". Accepted are IEC literals (`T#1s500ms`, `TIME#1.5s`, `TOD#12:30:00`, `D#2026-12-13`, `DT#2026-12-13-21:18:45`), the format `ads_read` shows (`00:00:01.5000000`, `2026-12-13T21:18:45`) and, for the time types, a plain number of milliseconds. A value in none of these formats is refused with the accepted formats. (TcAgent-internal#555)
- The XAE Shell could crash (`ObjectDisposedException: TextArea` in `SynEdControl.WndProc`) when the Inline-Scope, the Inline-Logic-View or the inline question gave the focus back to the code editor after TwinCAT had already torn down the editor's text area. TcAgent now gives the focus back only to a fully living editor and focuses its text area directly; the same check is used by the formatter and by "go to line". (TcAgent-internal#548)
- Inline-Logic-View (Ctrl+Alt+B) on an input of a function block call (`Halt(Axis := Axis, Execute := NOT Run AND Power.Status);`): it shows the expression after `:=` of the parameter at the cursor as gates with live values (with the cursor on the call name: the first input with logic), instead of the whole call as one grey sub-condition that "cannot be read". (TcAgent-internal#547)
- Inline-Scope (Ctrl+Alt+T, Alt+click) on the formal parameter of a call (`Override` in `Power(Override := 100.0);`, also an output `Done => x`): it shows the parameter of the called instance (`Power.Override`) instead of "Override is not declared where the condition is". (TcAgent-internal#550)

## [0.61.0] – 2026-12-12

The built-in knowledge in this version is TcAgent_Knowledge 1.2.0 (unchanged). Bugfix release: 32-bit XAE Shell diagnosis (#9), PLCopen replace in folders, settled tc_check, confirmations as a chat card for every client, token statistics.

### Added

- Every tool call logs the size of its result next to its duration (`<tool> done (N ms, M chars)`, `failed` for errors). `TcAgent.exe stats [--days N]` lists per tool from the daily logs: calls, failures, median/max duration and median/max result size, sorted by result size in total - the number to compare before and after a token optimisation. (TcAgent-internal#424)
- TcAgent Chat, Tokens dialog: "Per question" and "Tools with the largest results" are tables whose columns can be resized and moved on their headers; numbers are right-aligned, the full text is in the tooltip. (TcAgent-internal#541)
- TcAgent settings: a **Sounds ›** entry opens the sound settings of the TcAgent Chat (as **⋯ > Sounds > Sound settings …** does). (TcAgent-internal#542)
- Confirmations (activate, PLC login/start/stop, ADS write, tc_delete ...) asked by a client that cannot show the question itself (no MCP elicitation, e.g. Claude Desktop or a remote session) now appear as a card in the TcAgent Chat of the IDE TcAgent is attached to, with sound and taskbar flash; the chat window is shown without taking the focus. The card names the client that asks. Before, these calls were refused with "nobody can be asked". (TcAgent-internal#420)

### Changed

- Beckhoff.TwinCAT.Ads 7.0.389 -> 7.0.453 (fixes of the ADS client: resurrection after a TwinCAT restart, overlapping timeouts, own AMS router; pending requests now end with PortDisabled when the local router stops instead of running into their timeout). Licence and .NET 8 dependencies unchanged. (TcAgent-internal#537)

### Fixed

- When TwinCAT refuses a change because "a device you are currently logged into" is affected (seen also after logging out), the error now says to log out of every PLC project of the solution and to check other IDEs with the same solution (tc_instances). (TcAgent-internal#483)
- `tc_ask_user`: a question in the TcAgent Chat card that waits longer than the client allows a call (Copilot CLI: `-32001 Request timed out`, the answer was lost) now returns after `waitSeconds` (default 45, `TCAGENT_JOB_WAIT`) with `PENDING (id …)`; the card stays open and `tc_ask_user action=wait id=…` returns the answer (or PENDING again). Questions in the client's own dialog (MCP elicitation) wait as before. Workflow steps and confirmations still wait in the call. (TcAgent-internal#487)
- `tc_plc_project_add` from a template name passes only the name to TwinCAT (as Beckhoff documents for the standard templates) instead of the full path: with the path, TwinCAT copied the raw template into a folder named after it, ignored `name` and left `$prgGuid$` placeholders, or failed with "Cannot insert project". A template given as a path is still passed as a path. While the project is created, the Visual Studio prompt to switch the source control plug-in (answering Yes closes the open solution) is answered with No, and the error says so. (TcAgent-internal#418)
- `tc_import kind=plcopen existing=replace` replaced only objects in the project root; an object in a folder was imported a second time as `<name>_1`. An object in a folder is now saved as a backup, deleted and imported again into its folder (TwinCAT's replace does not work there, even with the folder named in the XML); if TwinCAT rejects the import, the backups are restored. A copy TwinCAT makes anyway is removed again and the call fails with the objects that were not replaced. (TcAgent-internal#2)
- `tc_export` failed with TwinCAT's "File ... already exists! Parameter name: bstrFile" when the target file existed. It now names the file and the new parameter `overwrite=true`, which replaces the file. (TcAgent-internal#540)
- `tc_check` waits until the IDE has refreshed the error list after "Check all objects" (until two reads in a row agree, 0.5 to 10 s) instead of reading it at once: right after `tc_plc_write` it reported "0 errors" or the errors of the code before. Workflows: the checkpoints `check-ok` and `build-ok` count only for a `tc_check` / `tc_build` after the last code-writing call (`tc_plc_write`, `tc_plc_create`, `tc_plaintext` import, `tc_refactor` apply, `tc_test_skeleton`); the step says "code was written after the last tc_check" otherwise. (TcAgent-internal#1)
- 32-bit XAE Shell: when TcAgent (64-bit) cannot reach the automation interface of a TwinCAT project in the solution, `tc_status` and every tool that needs the TwinCAT project now say so, with the HRESULT and the fix, instead of "the connected solution contains no TwinCAT project". The usual cause is that the TwinCAT automation interface is registered for 32-bit only; `TcAgent.exe doctor` checks this in the new line "Automation 64-bit", and `docs/INSTALLATION.md` (Troubleshooting) describes the registration for 64-bit. A `.plcproj` opened without its TwinCAT project is reported as such. (#9, TcAgent-internal#539)

## [0.60.0] – 2026-12-07

The built-in knowledge in this version is TcAgent_Knowledge 1.2.0 (unchanged). Sound and voice notices in the TcAgent Chat.

### Added

- **Sounds in the TcAgent Chat.** When the agent waits for you, the chat plays a chime and a short spoken notice: "The agent has a question." (question cards, `tc_ask_user`, manual steps / OIL dialogs) or "The agent needs your confirmation." (permission, gate and refactoring cards); after a turn of more than 60 s "The agent has completed the task." if the IDE is not in front. A speaker icon in the top bar of the chat (and **⋯ > Sounds**) switches between off, only when Visual Studio / the XAE Shell is not in focus (the default) and always; **⋯ > Sounds > Play test sound** tries it. The mode is saved as `"soundMode"` in `chat-backends.json`. Pre-rendered voice files in English and German ship with the extension (`sounds\`, generated with ElevenLabs under a paid subscription, see `THIRD-PARTY-NOTICES.md` and `sounds\SOUNDS-LICENSE.md`); the voice follows the answer language and falls back to English. Quips of the agent character have an API; their files ship as a teaser (see below).
- **Voice characters for the chat notices.** **⋯ > Sounds > Character** picks Normal (default), Serious, Funny or Sarcastic for the question, confirmation and done notices; saved as `"voiceCharacter"` in `chat-backends.json`, named in the tooltip of the speaker icon, used by **Play test sound**. The files live in `sounds\<language>\<character>\` (24 files: four characters in English and German); a notice falls back to `en\<character>\`, then to `<language>\normal\` and `en\normal\`. The audio licence guard reads its patterns as globs (`*` within one folder, `**` across), so character folders need their own row in `SOUNDS-LICENSE.md`. First step of the agent character.
- **Sound settings, pause between equal notices and your own voice profile.** Cards of the same kind in a row sound only once per pause (default 10 s, `"soundCooldownSeconds"` in `chat-backends.json`, 0 = no pause); the cards always appear, a left-out sound is noted in the bridge log. **Custom** picks a character per notice (`"voiceCustom"`, e.g. question funny, confirmation serious, done sarcastic). The new dialog **⋯ > Sounds > Sound settings …** (also a right click on the speaker icon) holds the mode, the pause, the character and the Custom choices, and lets you listen to every notice of every character in a grid, or to all of them with **Play all**. A section **Agent quips** (*coming soon*) plays the quips of the sound pack as a preview; they cannot be switched on yet.
- **Agent quips as a listen-only teaser.** 15 quips of the agent character (e.g. "All tests are passing – please don't touch anything.") ship in English and German (`sounds\<language>\quip-<key>.wav`, ElevenLabs, same voices and subscription as the notices). **Sound settings** lists them with their text in the current voice language (`"texts": { "de": ... }` in `sounds.json`, English otherwise) and plays them; the agent does not say them on its own yet.
- **Optional typing sound while the agent works.** **Sound settings > Work sound** plays a short, quiet keyboard sound (`sounds\effects\work-typing.wav`, ElevenLabs Sound Effects SFX v3 under the paid subscription) every 1, 2, 3, 5 or 10 minutes while an agent turn runs; off by default (`"workSound"`, `"workSoundIntervalMinutes"` = 3 in `chat-backends.json`). The first sound comes after one interval of working time; it follows the sound mode, pauses while a card or a manual step waits for you (that time does not count, so a turn with many cards still ticks), and gives way to every notice. New `"effects"` section in `sounds.json`.
- **Voice character Random.** **⋯ > Sounds > Character > Random** (German *Zufällig*, also in **Sound settings**) speaks every notice in the voice of a character picked at random from the characters of the pack (never Custom or Random itself; a shuffle bag - each character once per round, never the same one twice in a row), with the usual fallback of the picked character; its ▶ in the listen grid plays a random line. Saved as `"voiceCharacter": "random"`.
- **Taskbar flash for a waiting card.** When a question or confirmation card (or a manual step) waits for you while Visual Studio / the XAE Shell is not in front, the IDE window and its taskbar button flash (FlashWindowEx) until you activate it or the card is answered. Silent and independent of the sound mode; on by default, switched off in **Sound settings** (`"flashMode": "off"` in `chat-backends.json`).
- **Suggest a sound.** **Sound settings > Suggest a sound …** opens a new GitHub issue in the browser with the fields of a sound wish (kind, when it should play, example wording, language), the same way as the formatter's "Wish a rule or feature"; you check and send it yourself.
- **Sound settings in German and English, with a language switch.** The lines of all characters now have German texts (`sounds.json`: `"question": { "text": ..., "texts": { "de": ... } }`, `"labels": { "de": "Seriös" }`), so the listen grid, the Custom row, the tooltips, **Play test sound** and the bridge log show the line in the voice language. The dialog itself, the **⋯ > Sounds** menu and the tooltip of the speaker icon are localised (German for German, else English) through a new reusable string table `vsbridge\UiText.cs` (keys in English; other windows can follow the same way). A switch *Sprache / Language* at the top of **Sound settings** offers the choices of **⋯ > Answer language**, updates the dialog and the previews at once and on OK saves the general `"answerLanguage"` – it also sets the language of the agent's answers.
- **install, uninstall and update by double-click.** Each release gets `install-vsix.cmd`, `uninstall-vsix.cmd` and `update-vsix.cmd` next to the `.vsix` (they use the `VSIXInstaller.exe` of Visual Studio 2022; update removes the installed version first and then installs the package; with no argument they take the newest `TcAgent-<version>.vsix` in their folder). The XAE Shell ZIP has `install.cmd`, `uninstall.cmd` and `update.cmd`, which call `install-xaeshell.ps1`.
- **TcAgent Chat, Earlier conversations: Open folder** shows the folder of the saved conversations of this solution in the Explorer with the selected conversation's file marked; without a selection the folder itself, and nothing is created when there is no folder yet. (TcAgent-internal#477)

### Fixed

- VSIX and XAE Shell ZIP: `thirdparty\TcUnit\1.3.2\TcUnit.library` lies next to `TcAgent.exe` again, so `tc_library action=ensure_tcunit` / `tcunit ensure` finds it in an installed package (the single-file publish had packed it into the exe; only dev builds worked). The built-in knowledge, the TcUnit files and the PLC library TcAgent are now kept out of the single file, and `build-vsix.ps1` stops when a package lacks one of these files beside `TcAgent.exe`.
- Knowledge window: the status line goes back to "Ready." when reading a package or another background run ends without a result. Before, "Reading the package …" stayed after the Install plugin dialog was cancelled, even on other tabs.
- `plugins install --force` (and an update) over a running plugin no longer leaves the plugin uninstalled when the install fails: a running TcAgent server moved the old folder to `removed\plugins` itself while the install waited for it, so the install then failed with a misleading "still in use (Could not find a part of the path ...)". Running servers now leave the folder of an update to the installer, the installer accepts a folder an older server moved away, and a failure after the backup puts the previous version back (or the error says where the backup is and how to restore it). (TcAgent-internal#525)

## [0.59.0] – 2026-12-06

The built-in knowledge in this version is TcAgent_Knowledge 1.2.0 (unchanged). First version for the Visual Studio Marketplace.

### Added

- **Visual Studio Marketplace.** The package is prepared for a listing in the Visual Studio Marketplace (publisher ThorstenBrach): author, getting started guide, release notes and tags in the manifest, `marketplace/publishManifest.json` with the overview page `marketplace/overview.md`, and the optional release step `tools/publish-marketplace.ps1` (VsixPublisher, token only from an environment variable). The extension identity stays the same, so installed copies update. The XAE Shell keeps the ZIP package.

### Changed

- README and Marketplace page: the generated demo animation is replaced by a real screen recording (VS 2022, TcAgent 0.58: one prompt, spec and plan confirmed, function block, build with 0 errors, 5 TcUnit tests passed).
- New product line in README, Marketplace page and VSIX: TcAgent – your AI agent for TwinCAT 3, from the idea to the running machine (instead of 'TwinCAT 3 for AI coding agents'); demo video end card updated.

### Fixed

- Knowledge window, Platforms: "Delete" deletes the platform copy a plugin package installed (%LOCALAPPDATA%\TcAgent\platforms\<id>) instead of offering to detach a connected source folder (TCAGENT_PLATFORMS) of the same name.
- Knowledge window, Platforms: a user platform whose folder is named other than its platform.md name can be deleted (was "This platform has no folder of its own to delete").
- Knowledge window: deleting files in a connected platform folder (TCAGENT_PLATFORMS) warns that this is the source itself, not an installed copy.
- Knowledge window, Browse and install: the list scrolls vertically again when it is grouped by kind. A source that offers only one kind (e.g. only skills) showed no vertical scroll bar, so the items below the window could not be reached; with several kinds the list jumped a whole kind per step. The grouped list now scrolls by pixels.


## [0.58.0] – 2026-12-06

The built-in knowledge in this version is TcAgent_Knowledge 1.2.0 (knowledge and configuration files always in English).

### Added
- **Install straight from Check for updates.** *What's new …* has *Download and install …*: one click downloads the
  release, checks it against SHA256SUMS.txt and goes on to the install question (close, install, restart). When GitHub
  has nothing newer but a test build is offered, the answer of *Check for updates* has *Install test build …*.
- **Icon size for the Knowledge window.** The Overview has *Icon size* (Small, Medium, Large): one size for the
  icons in the lists of every tab and in the Install plugin dialog (16, 32, 64 px; Browse and install has fixed sizes: 32 px heads of the kinds, 16 px lines; Medium for a new
  user). The rows follow the size; it is kept per user.
- **Install plugin and Browse and install with icons.** The plugin install dialog shows sections: the plugin head (icon,
  version, description, package), *Tools* (a foldable group per class - Read, Write, Runtime - with its tile and count),
  *Knowledge* (the install box in its head, inside a note box with the description, the target and a conflict with
  *Replace existing platform*, then a foldable group per kind), *Details*; the items of a group are a list with a small icon, name and description (tools: plugin.json
  "tools" may give { "class", "description" }; knowledge: front matter description, title or first heading) and a
  header (drag the column wider, horizontal scroll bar when needed); every section and group starts folded (a compact overview with the counts). *Browse and install* gives every item
  the tile of its kind and groups by kind (*Group by kind*): the arrow in the head of a kind folds it (kept while
  filtering), the box in the head ticks or unticks the shown items of the kind (half filled when only some are ticked;
  items that cannot be installed are not ticked). Its columns can be dragged wider and narrower (each with a minimum)
  and to another place by their header; the description takes the rest until it is dragged itself, a horizontal scroll
  bar appears when the columns are wider than the list; widths and order are kept per user. A warning column with its
  reason as tooltip and a details pane in the same style. Both share one component (vsbridge/KnowledgeItemList.cs);
  plugins inspect --json lists the items of a platform (items), sources search the requirements of an item.
- **Plugin packages (.tcap) bring platform knowledge.** A package may contain `platforms/<id>/` in the standard platform
  layout (`platform.md` required, knowledge, coding and risk rules, lessons, skills, workflows, prompts). The install
  copies it into the platform folder of the same level – `%LOCALAPPDATA%\TcAgent\platforms\<id>` or
  `<solution>\.tcagent\platforms\<id>` (new: a project·platform layer between the user's platform folder and the
  project) – so detection and `config.json` load it like any platform. A marker `.tcagent-plugin.json` names the plugin:
  its own folder is replaced on an update (files the user added there stay), a folder without marker or of another
  plugin and a platform of the same name elsewhere (company, `TCAGENT_PLATFORMS`, the other level) are kept unless
  `--replace-knowledge`. `plugins install` gets `--knowledge` (default) / `--no-knowledge` / `--replace-knowledge`;
  `inspect` lists the platforms with their content and conflicts per level; `uninstall` moves the plugin's platforms to
  `removed\platforms` (Storage removes them after 90 days). The install dialog of the Knowledge window has the box
  "Install knowledge (platform …)" and, only on a conflict, "Replace existing platform" – still mouse click only. The
  plugin folder keeps its copy of `platforms/`, so the installed folder's hash stays the package hash (approval, allow
  list). Every platform install and removal is in the audit log. See docs/PLUGINS.md, "Platform knowledge in a package".
- **Platform knowledge as a Git repository.** A `platform.md` names its repository (`metadata: tcagent-repository`,
  `tcagent-ref`). The install of a package can clone it into the platform folder of the user level instead of copying
  the packaged files (`--knowledge-git`, the box "Set up as Git repository" – shown only when Git is there and the
  repository answers); otherwise, and on the project level, the copy. `plugins connect <platform-id>` and "Connect to
  repository …" in the Files tab turn a copy into a clone later. An update moves a clean clone forward (fast-forward) and
  keeps a changed one; uninstall warns about unpushed commits. The Files tab has a Git line for such a clone and for
  platform repositories in `TCAGENT_PLATFORMS` (`repo-platform:<id>`); with a remote on GitHub, Azure DevOps or GitLab,
  Push goes to a new branch with the link for the pull request. A **file share** works as well: the repository address
  may be a UNC path, a drive path (also with spaces) or `file:///`; there Push goes directly to the branch
  (fast-forward, "Pull & Merge first" when rejected), and Git's "dubious ownership" error names the `safe.directory`
  command. Git arguments are passed one by one, not as a command line. New for every Git line: **Pull & Merge**
  (`git pull --no-rebase`) – conflicts open in the merge window, Commit finishes the merge once no conflict marker is
  left.
- **Knowledge window, Files tab: platform filter.** A drop-down next to kind and level shows the files of one platform
  on every level (user, company / `TCAGENT_PLATFORMS`, project) and only its Git line (with Connect, Fetch, Pull & Merge,
  Commit, Push); "(no platform)" shows the rest. It combines with the other filters and the search.
- **Files of an own platform repository can be deleted.** A platform of `TCAGENT_PLATFORMS` was labelled and treated
  like the company level, so Delete was greyed out. It is now `repo · <platform>` and its files can be deleted and moved
  away (a change in its working tree for the Git bar; the level is backed up first). Platforms in the company root stay
  read-only. Deleting from a platform a plugin installed as a copy says that the next plugin update brings it back.
- **Knowledge window: app tiles in every tab.** The tiles of the Modules tab now mark every line of the window: the
  kind of a file (Files, the Overview, items installed from a source, the changes of Workflow runs), the type of a source
  (Git repository, folder, network share) and of a reference (online help, link, folder, share, documents), the level
  of a backup, the type of a feedback report, the kind of an advice and the area of the storage. One catalog
  (`src/KnowledgeIconCatalog.cs`) gives each category a white symbol on a colour of its own: the same category has the
  same tile everywhere, colours differ within a tab, white keeps a contrast of at least 4.5:1. Off, replaced, not
  reachable, resolved or done entries have a grey tile; High Contrast shows outlines; theme, High Contrast and display
  scale apply at once. The details of Files, Sources, Platforms (new), Reference, Feedback, Backups and Advisor start
  with the tile at 64×64, the name and a description. A platform can name its own icon in its `platform.md`
  (`icon`, `iconDark`, `iconBackground` – the same checks and fallback as a plugin icon; `knowledge json` gives them).
  Files, Sources and Reference get a search that works like the one of Modules (Ctrl+F, several words must all match,
  Esc clears). The tile is always in the first column of a list (in Advisor the column Kind comes first).
  (TcAgent-internal#496)
- **Tools > TcAgent logs: open the logs from the IDE.** A submenu in Visual Studio and the XAE Shell opens today's
  TcAgent log, the bridge log of the extension, the IDE exits (`ide-exits.jsonl`) or the log folder – no more searching
  in Explorer. A file opens as a read-only snapshot with the cursor at the end, so the editor does not keep asking to
  reload while TcAgent writes on; choose the entry again to refresh. A missing file gives a short message and opens the
  folder; a newer log written by a packaged client (Store app) into its own copy of the folder is named. The user guide
  has a new section on where each log is and what it contains. (TcAgent-internal#497)
- **Knowledge window, Modules: search.** A search box at the top of the tab (Ctrl+F) filters the module and the plugin
  list while you type – by id, name, description and tool names, case-insensitive, several words must all match.
  ✕ or Esc clears it, a list without hits says so, and the filter stays when the lists are read again. It only hides
  lines; nothing is switched on or off. (TcAgent-internal#494)
- **Knowledge window: app icons for modules and plugins.** The tab **Modules** shows every module and plugin like an
  app: a tile with rounded corners (32×32 in the lists, next to the name and the description; 64×64 at the top of the
  details of the selected one). Built-in modules have a white symbol on a colour of their own; a plugin declares its icon
  with the new optional `plugin.json` fields `icon`, `iconDark` (a relative SVG or PNG file in the plugin folder, at most
  64 KB, PNG at least 64×64, 128×128 recommended) and `iconBackground` (the tile colour behind a transparent symbol),
  otherwise it gets a puzzle piece. A full app icon becomes the tile; a symbol is themed against the tile colour.
  Switched-off, locked or not ready entries have a grey tile; High Contrast shows outlines without colour. An invalid icon never
  blocks a plugin: the default icon is shown and the reason logged (also in `plugins`, `plugins inspect` and the
  plugin's details). `TcAgent.exe modules --json` and `plugins --json` give the icon. See docs/PLUGINS.md.
- **TcAgent Chat: paste a folder path when sharing a folder.** *Attach … > Share a folder …* (and ⋯ > Shared folders >
  Add) now opens the Windows folder picker instead of the old folder tree: paste a path into its address bar on top or
  into the folder field. If the clipboard holds the path of an existing folder, the picker opens right there, so one
  click on *Share* is enough; quotes from Explorer's *Copy as path* and `%VARIABLES%` are accepted.
- **Knowledge window, Feedback: open the file of a report.** **Open feedback file** in the context menu, or a
  double-click on a report, opens the `.jsonl` file it is stored in in the editor, at the line of the report. If the
  file no longer exists, a short message says so. (TcAgent-internal#493)
- **Plugin packages (`.tcap`): install, update, uninstall and pass on a plugin as one file.** A package is a ZIP with
  `plugin.json` at its root (no `..`, no absolute paths, no `.git`). In the Knowledge window, tab **Modules**:
  **Install plugin …** (or drop the file on the tab) shows name, version, command, tools with their class and the hash,
  and only a mouse click on *Install* installs – for you or for this project; that click approves exactly this content.
  A higher version replaces the installed one after a backup, **Uninstall** moves a plugin of the user or project level
  to `%LOCALAPPDATA%\TcAgent\removed\plugins` (Storage keeps it 90 days), **Pack plugin …** writes one. Company rules
  apply; plugins of the company or team level can only be switched off. Command line: `TcAgent.exe plugins
  pack|inspect|install|uninstall`; install and uninstall go to the audit log. The example plugin is also a package
  (`docs/plugins/todo-finder-1.0.0.tcap`). See docs/PLUGINS.md.
- **Knowledge window: what does not take effect is greyed out.** Files switched off or replaced, knowledge that needs a
  switched-off module or plugin, plugins switched off, not approved or not allowed, and platforms the project does not use
  are shown light grey in every list, with the reason in the tooltip. **Show inactive** (top right, on by default) hides
  them. Display only – what the agent loads does not change.
- **TcAgent Chat: model and reasoning effort next to Send.** Two drop-downs with exactly the values the backend offers:
  for ACP backends the session's config options (`session/set_config_option`; Copilot offers its model list and low …
  max), for Claude Code its model aliases and `--effort` levels (the session restarts with `--resume`, the conversation
  goes on). Backends without it show nothing. The choice is remembered per backend (`"modelChoice"` in
  `chat-backends.json`).
- **TcAgent Chat: a local model through OpenCode.** The backend **Local model** (`opencode acp`) runs a
  model served by Ollama, LM Studio or another OpenAI-compatible server, on this PC or another PC in the network;
  the chat offers it by itself once OpenCode is installed, with the local models first in the model list and OpenCode's
  cloud models marked "(cloud)". The model menu shows in grey, right of each local model, what the server reports
  (LM Studio: loaded with 16k context / up to 128k context; Ollama: size, loaded). Three new settings (page *General and mode*): the server address,
  the model and – for a server with a key – the name of the environment variable that holds it; the chat hands them to
  OpenCode (`OPENCODE_CONFIG`), the key itself is never stored. The new page docs/OFFLINE.md describes Ollama, LM Studio
  and a model server in the network, which model sizes are usable with TcAgent's tools, and what TcAgent itself sends over
  the network and how to switch it off. Tested with LM Studio and Qwen3 8B: answers and TcAgent tool calls work. The
  thoughts of reasoning models (`<think>` … `</think>` in the answer text) are left out of the chat.
- **TcAgent Chat: a calmer input row and the TcAgent figure.** Model and effort are flat text with a small arrow; a click
  opens a menu with headings and the current choice ticked. Prompts, Attach and Send are flat, Send is a symbol and Stop
  takes its place while the agent works. The empty chat shows the TcAgent figure as a faded symbol in the colors of the
  theme; **About TcAgent** shows the logo.
- **TcAgent Chat: answers as speech bubbles from the TcAgent figure.** Every answer and every card of the agent (question,
  permission, confirmation, refactoring) comes from the figure on the left, the tip of the bubble at its mouth; while the
  agent works, small thought bubbles rise from the hat of the figure of the running answer – two circles and a cloud
  with three dots (they stand still if Windows has the animations switched off). Your messages come from your picture on the
  right: the Windows account picture, or your initials in a coloured circle if there is none (the grey placeholder of
  Windows counts as none). Visual Studio offers no way for an extension to read its account picture.
  Resting the mouse on the thinking figure opens a thought cloud with the details of the running turn: what the agent
  does now (the running tool and its target), the time, the tool calls and how many failed, backend, model and effort,
  the context fill if the backend reports it, and the workflow and its steps done if one runs. On the figure of a
  finished answer the same cloud shows the statistics of that question: time, tool calls and failures, backend, model
  and effort, tokens in and out, cache, cost, the context fill at the end and the tools with the largest results - also
  in a conversation shown again from the history (the answer line now keeps model, effort and failed tool calls).
- **Icons in the menus and on the window tabs.** The TcAgent Chat shows the TcAgent figure (its own image, themed like
  the others), the other TcAgent entries images of the Visual Studio image catalog: TcUnit Tests, Knowledge, Format ST
  code, the settings, the two condition commands, the log entries and Export/Import ST. The TcAgent windows (Chat,
  Knowledge, TcUnit Tests) have a group of their own at the top of View > Other Windows. The ⋯ menu of the chat has icons
  too (the switches keep their check mark), and its entries lose the TcAgent in their names: Settings …, Tests,
  About …
- **TcAgent Chat: a taller input.** A splitter between the conversation and the input: drag it to make the input taller
  (it fills the height, the button row stays visible) or lower again; the input keeps about three lines and the
  conversation stays usable. The height is kept (`inputHeight` in chat-backends.json); a double-click on the splitter
  gives the input its own height back (it grows with the text).

- **TcAgent Chat: tokens and context fill.** A ring in the input row shows how full the context window is; its tooltip the
  tokens of the last question and of the conversation, a click the details per question, a chart and the tools with the
  largest results. Only what the backend reports (Claude Code: usage, cost and window size of its result messages; ACP:
  usage_update and the usage of the answer). Ring and number turn orange from 70 % and red from 90 %. The numbers are
  saved with the conversation (a line "tokens" per question) and come back when it is shown again. The token profile (lean / balanced / max quality) appears next to it as a
  greyed-out preview without any effect.
- **Earlier conversations: Open folder.** Opens the folder of the saved conversations in the Explorer with the selected
  one marked.

### Fixed
- **Uninstalling or updating a plugin while it runs.** TcAgent now stops the plugin in the running servers and retries;
  a folder still in use moves to `removed\plugins` at the next start. Errors in the Knowledge window no longer end with
  the command line usage hint. (TcAgent-internal#504)
- **TcAgent Chat: the row under the input wraps in a narrow window** instead of cutting off the pickers and Send:
  Prompts and Attach stay on the left, the rest moves to a new line at the right end, Send is always last.
- **Disabled PLC projects no longer count for the platform.** The libraries and terms of a PLC project that is
  disabled in TwinCAT (`Disabled="true"` in the .tsproj or its .xti) are not used to detect the platform any more, so a
  platform that only a disabled project references does not apply and brings no skills or rules. The Platforms tab
  lists these libraries greyed as "Not counted" with the project, a platform shows why it was not detected, and
  `tc_knowledge action=platforms` says the same. Enabling the project again counts it on the next refresh
  (TcAgent-internal#498).
- **`bridge.log` names the IDE of each line.** Several IDEs write the same `bridge.log`; every line now carries the
  process id of its IDE (`HH:mm:ss.fff [pid] message`), and lines are appended with shared access and retries, so a line
  is no longer lost when two IDEs write at the same moment. (TcAgent-internal#497)
- **Crash diagnostics for the IDE.** When Visual Studio or the XAE Shell closed while an agent worked, the log only
  said "Connection to the IDE lost". TcAgent now follows the attached IDE process: when it ends, the log has an
  `IDE EXIT` block with the exit code and its meaning (`0xC0000005` = access violation = crash), the TcAgent call running
  at that moment (or the last one) with its arguments, the extension events of the last minute and the last sample of
  memory, handles, GDI and USER objects; `logs\ide-exits.jsonl` gets one line per end, and the next tool result tells the
  agent once. Every 30 s a resource sample; a warning before the GDI/USER limit of Windows is reached (a WPF application
  fails with an access violation when they run out). The extension leaves a marker per IDE and writes
  "PREVIOUS SESSION ENDED UNEXPECTEDLY" to `bridge.log` at the next start after a crash. Where crash dumps are off, the
  log says how to switch them on (WER LocalDumps, see INSTALLATION.md).
- **Less load on the IDE during `tc_test_run`.** The events of a run for the TcUnit Tests window are coalesced: a
  progress, step or "running" event that a newer one replaces before the window could show it is dropped (results
  never), and the extension hands all waiting events to the window in one UI operation instead of one per event.
- **A tool call with a wrong parameter name is refused at once.** `tc_plc_search query=...` (instead of `pattern`) ran
  into the tool and failed with "Value cannot be null (Parameter 'str')", again and again. Calls without a required
  parameter are now refused before anything runs, with the tool's parameters and the one most likely meant
  (`query -> pattern?`); unknown parameters next to complete ones get a note.
- **`TCAGENT_ALLOW_TARGETS` with semicolons.** A list like `127.0.0.1.1.1;192.168.1.10.1.1` was one entry, so every
  target in it was refused as "not allowed" while the message listed it as allowed. The list is now split at commas,
  semicolons and blanks (also `--allow` of the command line).
- **`tc_plaintext` import no longer reports objects as imported that the IDE did not create** (for example while it is
  logged in to the PLC): each new object is checked in the tree, a partial import says `IMPORT INCOMPLETE`, an import
  where nothing was applied is an error.
- **`tc_library action=remove` with the name `tc_plc_references` lists.** Without version and company it failed with
  0x98510001 "library not found"; TcAgent now takes the identity of the reference from the project.
- **`tc_test_run` no longer says `TESTS OK` when a selected test gave no result.** Such a run is
  `TESTS INCOMPLETE` (failed, exit code 1) and names the tests without a result.
- **"Tree item not found" says where the path ends.** The error names how far the path exists, the items below that
  point and the one most likely meant, so the agent takes a real path instead of guessing again.
- **TcUnit Tests window no longer stays in "Running" when the PLC is reset or stopped during a run.** TcAgent did not
  look at the PLC state while it followed a run: after a reset in the IDE it kept reading the reset variables until the
  run's timeout, so the window showed "Running · 97 of 3743 …" and Run all / Run selected / Run failed stayed disabled.
  A run now ends within a few seconds when the PLC leaves Run (stopped, reset, runtime not reachable) - for a run from
  the window, from the chat (`tc_test_run`, status `stopped`) and one followed from outside; the window is ready again
  and the tests that did not run stay "not run".
- **No more "The AI clients use TcAgent 1.0.0+… newer than this extension" after a build from the source folder.**
  `TcAgent.exe` had no file version of its own, so `setup-clients.ps1` registered a source build (`bin\publish`) as
  `1.0.0+<commit>`, and the extension took that for a newer TcAgent: a warning in the chat and an orange
  "server ≠ extension" in its top bar. The file version now comes from the program's own version (e.g. `0.57.0+<commit>`);
  a source build of the same release shows quietly as "(source build)", and an older registration as `1.0.0+<commit>` no
  longer counts as newer.

### Changed
- **Knowledge window: splitter between the two lists.** Sources (sources / installed items), Platforms (this project /
  all platforms), Modules (modules / plugins), Reference (sources / search and hits) and Storage (areas / per project)
  get a splitter between the upper and the lower area, like the one above the details. Every area keeps a minimum
  height, so none can vanish. The split of every tab with a splitter (also Files, Feedback, Advisor, Backups) is kept
  in `%LOCALAPPDATA%\TcAgent\bridge\knowledge-window.json` and comes back after a restart of the IDE; a double-click
  on a splitter goes back to the default split. (TcAgent-internal#499)
- **VSIX: TcAgent logo as icon in the Extension Manager.** The colourful logo of the About page replaces the blue
  "Tc" tile (VS 2022 VSIX and XAE Shell package; also the icon of the own windows and dialogs).
- **Documentation:** the README no longer calls the XAE Shell package a preview and names the XAE Shell in the
  requirements; installation and updates in the shell are described as in the package. README and user guide say that
  the prompt library is available as MCP prompts in every client, and the README names Export ST / Import ST in the
  project tree and `--only` for a part of the project. The client table names the skill for Copilot CLI, Gemini CLI and
  Codex too. Current screenshots of the Gates settings page and of the manual test step dialog.

## [0.57.0] – 2026-11-28

The built-in knowledge in this version is TcAgent_Knowledge 1.2.0 (knowledge and configuration files always in English).

### Added
- **Remove scope configurations and measurement projects: `tc_scope action=remove_config` and `remove_project`.**
  `remove_config path=<project>/<file.tcscopex>` takes a configuration out of its measurement project and off the disk;
  `remove_project name=<project>` takes a measurement project out of the solution, `deleteFiles=true` also deletes its
  folder (never the solution folder or a folder with other projects). Both always ask, like `tc_delete`, and keep a backup
  first in `%LOCALAPPDATA%\TcAgent\backup\scope` (the file, or a ZIP of the folder; recorded data as `.svdx`).
  `dryRun=true` (and the propose mode) only describes the removal - nothing is asked or changed.
- **Create a TwinCAT HMI project: `tc_hmi action=new name=<name>`.** Adds a project from the installed TE2000 starter
  template (the one for Visual Studio 2022/2019/2017 or the XAE Shell) to the solution, saves it, and says when the
  solution then has several HMI projects. `dryRun=true` only names template and folder.
- **Manual test steps in TcUnit tests (Operator in the Loop, OIL - not Hardware in the Loop).** When a person has to judge what a test did (gripper closed,
  part placed) or enter a value (a teach position), the test uses the new PLC library **TcAgent**:
  `TcAgent.ManualCheckFB` (title, instruction, optional image, buttons such as `OK|Not OK|Repeat`, evaluated with
  `TcAgent.AssertManual`) and `TcAgent.UserInputFB` (up to 8 fields: number with range, unit and decimals, text, selection
  list, checkbox; typed values in `Values`, `TcAgent.AssertUserInput`). During a run (TcUnit Tests window, `tc_test_run`,
  `tcunit run --attach`) TcAgent shows the step as a modal dialog in Visual Studio with comment field, remaining time and
  always **Abort test run** (a software stop of the run - never a replacement for the emergency stop). One step at a time;
  its time limit counts only while it is shown, and the run's timeout pauses meanwhile. Answer, values, comment, Windows
  user and time go into last.json, report.html, JUnit and the audit log. Only a person answers: there is no tool for it,
  and `ads_write` and the runtime restore refuse the handshake and the state of these blocks. Without an operator
  (pipeline, `TCAGENT_CONFIRM=off`, new switch `TCAGENT_MANUAL=off`) the step ends at once and the test is reported as
  **manual** (JUnit skipped) - never as passed, it never hangs. See docs/TCUNIT_TESTS.md, section 11.
- **PLC library TcAgent 0.1.0** (source in `plc\TcAgent`, namespace `TcAgent`): shipped with TcAgent
  (`plc\library\TcAgent\<version>\TcAgent.library` in the VSIX and the XAE Shell ZIP) and installed only on request:
  `tc_library action=ensure_tcagent` asks first, `TcAgent.exe tcunit ensure --tcagent-lib [--reference] [--yes]`.
  `TcAgentManualQueue` holds the library version and the interface version; TcAgent says at the start of a run when the
  library in the PLC does not fit.
- **The prompt library in every MCP client.** The prompts of the TcAgent Chat (built-in, company, team, user, platform
  and project level) are now also MCP prompts: slash commands in CLIs such as Claude Code (`/mcp__tcagent__<name>`) and
  the prompt picker of IDEs. The values the chat asks for become arguments; `{object}`, `{selection}` and `{solution}`
  are optional. Same files, no second store.
- **Export ST / Import ST in the project tree** - right-click a PLC project, folder or objects (POU, GVL, DUT, interface,
  also a method) in the Solution Explorer, next to TwinCAT's PLCopenXML entries: **Export ST …** writes the plain-text
  `.st` files of just that part, **Import ST …** shows what would change in that part and then takes it into the open
  project through the IDE (only changed parts replaced, Ids kept, nothing deleted, not saved). Good for taking back
  only the files a script changed.
- **Plain-text ST for a part of the project** - `TcAgent.exe st export|check|import --only <folder or object>[,…]` and
  `tc_plaintext only=…` limit the export, check and import to folders/objects of the PLC project (`references.json` is
  then left out). `TcAgent.exe st import --attach <pid>` imports through that running IDE, like `tc_plaintext`.

### Changed
- **Knowledge files are always written in English, whatever the answer language.** With the TcAgent Chat set to
  another language (e.g. German), the agent also wrote lessons and other knowledge in that language, because the
  language rule covered every text a person reads. Now the chat prompt and the MCP server instructions (so every
  client) say: answer the user in the chosen language, but write all knowledge and configuration files - lessons,
  skills, coding and risk rules, workflows, prompts, briefs, knowledge sources, feedback reports and the comments in
  them - in English. The descriptions of `tc_lessons`, `tc_skills`, `tc_coding_rules_add`, `tc_risk_rules`,
  `tc_docs_add`, `tc_improve` and `tc_feedback` say so too, and after such a call TcAgent adds a note when a saved
  text does not look like English (a hint only, nothing is blocked). Existing files are not translated.
- **`tc_skills action=add|mirror` counts as a project change.** It writes skill files, but went through as a read-only
  call: no confirmation, no audit entry, no knowledge backup, and it was not blocked in mode `ask`. `list`, `show` and a
  `dryRun` stay read-only. Every built-in tool now has an explicit class, so a new tool can no longer pass as read-only
  by being forgotten.
- **The agent guide is a skill for Copilot CLI, Gemini CLI and Codex too, no longer a block in their global
  instructions.** The client setup (`setup-clients.ps1`, also run by the extension) wrote the whole guide (about 470
  lines) into `~\.copilot\copilot-instructions.md`, `~\.gemini\GEMINI.md` and `~\.codex\AGENTS.md`, so every session of
  these CLIs carried it, also sessions without TwinCAT. It now installs the skill `twincat-tcagent` in
  `%USERPROFILE%\.agents\skills` (Claude Code keeps it in `%USERPROFILE%\.claude\skills`): only name and description are
  in every session, the guide loads when a TwinCAT task needs it. The old block is removed from the global files, with
  a backup. `-GuideMode global` keeps the previous behaviour (for client versions without skills), `-GuideMode none`
  installs no guide on the user level; the choice is kept in `settings.json`. The project files written with
  `-SolutionDir` are unchanged. Suggested in [#2](https://github.com/ThorstenBrach/TcAgent/issues/2).
- **Export ST / Import ST dialogs** - on one object a Save/Open dialog for one `.st` file; on a folder or the PLC project
  a dialog like TwinCAT's PLCopenXML one: the objects as a tree with check boxes and their state (changed, new,
  unchanged), the text folder with Browse …. Before an import the changes per object are shown (Import / Cancel); the
  result is a line in the status bar, errors a dialog with the log behind Details. Only in the context menu - the agent
  and pipelines keep using `tc_plaintext` / `st` without dialogs.
- **`TcAgent.exe st export|check|import --dry-run --json`** - one JSON line with the state of every object / the planned
  changes.
- **Agent guidance for ST changes** - one to a few objects with `tc_plc_read` / `tc_plc_write`; more objects or text-wide
  edits with `tc_plaintext` and `only` = just the part that changes (export right before editing, the same `only` for
  export, dry run and import); never an export and import of the whole project for a local change.

### Fixed
- **Changing an unsaved project no longer stops at "Save changes?".** Tools that unload a project for a change
  (`tc_hmi_control`, `tc_hmi_page`, `tc_hmi_symbol`, `tc_scope` ...) saved its open documents but not the project itself;
  a project created just before made Visual Studio ask before unloading it. The project is now saved first.
- **`tc_scope record_start`/`record_stop`/`export` notice a measurement project changed on disk but not reloaded.**
  When a `.tcscopex` was moved on disk and the `.tcmproj` edited outside Visual Studio, they kept working on the old
  configuration. They now say that Visual Studio still has the old path and asks about the reload only when its window
  is activated. `tc_dialogs` says the same when it finds no dialog.
- **`tc_ask_user` works while the IDE shows a modal dialog.** It was refused with "The IDE is showing a dialog", so the
  agent could not ask about that very dialog. A modal dialog blocks the chat card too, so the question then goes only to
  the client's own question dialog; without one the agent is told to explain the dialog in its reply.
- **`tc_test_run`: a PLC project name from `.tcagent\tcunit.json` that does not exist is named as coming from there.**
- **Export ST / Import ST and the TcUnit window no longer run an outdated TcAgent.exe.** They use the copy in
  `%LOCALAPPDATA%\TcAgent\app\<version>`. When the AI clients were registered to a newer TcAgent than the extension (e.g.
  a build from the source folder), the extension skipped updating that copy too, so a newer extension with the same
  version number kept the old program: Export ST of a single object failed with "--only ... only for ci". The extension
  now always updates its own copy and only leaves the clients' registration alone.
- **Format on save: Save All formats every changed editor window.** Before, only the window with the focus was formatted;
  the other open PLC editors with unsaved changes were saved unformatted and lost their "changed" mark, so they could only
  be formatted on save again after the next edit. Now each of them is formatted first (shown for a moment, the active
  window is in front again at the end); the status bar names the formatted windows.
- **`tc_library action=ensure_tcunit` works.** It was documented but answered "unknown action"; now it installs the
  shipped TcUnit if needed and adds the reference, like `tcunit ensure` on the command line.
- **Desktop apps from the Store no longer keep a separate TcAgent state.** Such an app (for example Claude Desktop)
  runs TcAgent inside its package, and Windows redirects `%LOCALAPPDATA%\TcAgent` for it into a private copy: its audit
  entries, lessons and module settings were not seen by the IDE and the other clients, and it did not see theirs.
  TcAgent now detects the redirection and merges the private copy at every start: audit lines are added to the real
  file, files only in the copy are copied, and when both differ the real file stays and the other version is kept
  next to it. Nothing is deleted - merged copies are renamed (`*.merged-<date>`), and `logs\package-merge.log` lists
  what happened. Afterwards the app reads and writes the real files. `TCAGENT_PACKAGE_MERGE=0` turns it off.
- **Tools no longer continue in another IDE when the attached one is gone.** After `tc_attach` to an IDE that had been
  closed, the next calls connected to the only other open IDE and ran there - including `tc_save`, which saved a
  solution the user had not asked to save. A session now stays bound to the IDE it was attached to (by `tc_attach`,
  `tc_open`, `tc_new_solution`, the chat's own IDE or the first automatic connection); when that IDE is gone, every call
  fails with "the attached IDE is no longer running" and lists the open ones. An IDE restarted with the same solution
  is still used again. The automatic connection on the first call now says in the answer which solution it picked,
  `tc_status` shows the binding, and `tc_save`, `tc_plc_write`, `tc_plc_create`, `tc_delete` and `tc_library_save` take
  an optional `expectSolution` that refuses the call in another solution.
- **An older extension no longer moves the AI clients back to its TcAgent version.** When the XAE Shell still had an
  older extension than Visual Studio 2022, starting it registered the older `TcAgent.exe` in every client again (and
  could remove the newer version's folder). The extension and `setup-clients.ps1` now leave a newer registration alone
  and say so in `setup.log`; `-AllowDowngrade` registers an older version on purpose. `settings.json` records who did the
  last registration and when, shown in About TcAgent.
- **Audit log: no more lost entries when several TcAgent processes write at once, and no silent failures.** Two
  processes appending at the same moment could overwrite each other's line. Writers now take turns. A write that fails
  is logged as an error and shown by `tc_status` and `tc_policy`.
- **`tc_policy action=audit_check` no longer reports a whole day as missing when it runs inside a packaged desktop
  client.** While such a client has its own private copy of `%LOCALAPPDATA%\TcAgent\audit.jsonl`, it does not see the
  entries of TcAgent Chat in the IDE or of the CLIs. The check now says so, and lists those calls as "not checked" instead
  of missing. Without a private copy (the normal case after the start-up merge) Windows reads and writes the real file in
  place: the check and `tc_status`/`tc_policy` then say that the real file is used and the check is complete, instead of
  claiming the opposite. Failed read-only calls are no longer listed, and a process without any entry that day is named
  as such instead of guessing a write conflict.
- **Settings window: "Start tcpkg although users may write to its folder" no longer shows as "set from outside".** The
  client setup copied it from `settings.json` into the AI clients' MCP configurations, so the window showed it as locked
  by e.g. `mcp-copilot.json`. TcAgent reads this switch only from your own settings and the Windows environment (never
  from an MCP configuration), so the setup no longer copies it and the window ignores such copies.
- **TcAgent Chat: the first "/" in the input no longer ends Visual Studio.** The prompt list used a row template that
  belonged to whichever thread first touched the chat window, often a background thread, so showing the list crashed the
  IDE ("The calling thread cannot access this object"). Each window now makes its templates on its own UI thread; the
  Knowledge and TcUnit windows had the same pattern and are fixed too.
- **TcAgent settings: choosing a value in a list no longer leaves the field empty and ends the IDE.** In the IDE's dialog
  style the chosen entry was shown in two places at once (empty field, two texts on top of each other in the list), and
  the next change ended Visual Studio or the XAE Shell. Affected every choice in the settings window, the duration when
  releasing a target, and the level in the formatter settings.
- **`tc_scope record_start`, `record_stop` and `export` find the scope configuration again after an edit.** They said
  "<file>.tcscopex not found in <project>" although `add_chart`/`add_channel` worked with the same path: they looked only
  at the top level of the measurement project and used the project as it was before the editing actions unloaded and
  reloaded it. They now search sub folders too, match by the full file path, look the project up again (reloading it when
  an earlier change left it unloaded) and say clearly when the file is on disk but not part of the project.
- **HMI tools without `project` find an unloaded HMI project of the solution.** After a change with `reload=false` the
  HMI project stays unloaded, and the next `tc_hmi_control`, `tc_hmi_page` or `tc_hmi_symbol` call without `project` said
  "No TwinCAT HMI project (.hmiproj) found". The automatic search now counts unloaded projects (and projects in solution
  folders) like `tc_hmi action=build` does.
- **`tc_test_run` returns when the run is over, at the latest at its timeout.** A run of 10 tests that TcUnit finished
  after 7 minutes answered only after almost 4 hours: TcUnit's "finished" flag was not read, and the run's timeout was
  held as long as the PLC library TcAgent reported a manual step as open - also when no step was shown. Now the run
  also ends when every selected test has its final result, and only a step that TcAgent actually shows pauses the
  timeout, at most for the step's own time limit plus a minute.
- **`tc_build` and `tc_check` no longer count a stale "Writing file ... failed" as a compiler error.** After a save that
  failed once (the file was held by another process) the IDE keeps that line in the error list, also after a later
  successful save and a rebuild; `tc_build` reported "1 compiler error" with "0 failed projects". Such lines are now
  listed apart as file messages of the IDE. The daily log also records what the error list held after each PLC project
  of a check, to find out why a check can report fewer errors than a build.
- **The hint for "Value was either too large or too small for a UInt32" comes with every `tc_*` tool**, not only with
  `tc_tree`, `tc_plc_read`, `tc_plc_create` and `tc_plc_write`: `tc_check`, `tc_xml_get`, searches and refactoring walk the
  same project tree of a PLC project the IDE has not settled yet (save all, reopen the solution, retry).
- **`tc_plaintext action=import` through the IDE recovers from an import that a dialog stopped half-way.** The new
  objects stayed in the IDE but not in the saved `.plcproj`; the next import said "exists on disk but is not in the
  plcproj" for each, and after moving the files "object already exists". The import now saves what is open in the IDE
  before it compares (agent mode), so such objects are updated as existing ones, and that save also keeps the IDE's
  "Save changes?" question from coming up during the import. An object that is in the IDE tree but not in the saved
  project is not created a second time; the message says what to do.

## [0.56.0] – 2026-11-23

The built-in knowledge in this version is TcAgent_Knowledge 1.1.0 (unchanged).

### Added
- **Format on save** - **Formatter settings**, group **In the editor**: **Format when saving** formats the object of the active
  editor window before **File > Save** (Ctrl+S), **Save All** and **Save** when a changed window is closed, like Ctrl+Alt+F (Ctrl+Z takes it back), quietly with a note in
  the status bar. Rule `editor.format-on-save` in `formatting.json` (off by default, per level, can be locked). Saves of the agent
  or of tools are not formatted.
- **Contributing:** a pull request template with a check that it is filled in, an issue form for documentation, and
  issues opened without a form are closed automatically with a hint.
- **`tc_refactor` renames PLC folders:** `target=folder` with the tree path of the folder as `object` (kind `rename`).

### Changed
- **`tc_delete` always asks and never deletes without a backup.** The backup is written first; when that is not possible,
  nothing is deleted. Then the user confirms the deletion (the question names the backup file) at every `TCAGENT_CONFIRM`
  level except `off` - before, only `all` asked. A "no" removes the backup again; if nobody can be asked, the call is refused.
  After a PLC object is deleted, the TwinCAT project is saved: TwinCAT removes the object's file at once, and the `.plcproj`
  still listed it until the next save (a crash in between left a project with a missing file).

### Fixed
- **`tc_plc_create` no longer times out when the new-code question cannot be shown.** A client without its own question
  dialog (e.g. a remote session) got the question as a card in the IDE that nobody saw, waited until the client gave up
  and created nothing. The question now comes only in the TcAgent Chat or the client's own dialog; when neither is
  possible, the object is created at once. `spec-ok` in a workflow stays strict.
- **"Value was either too large or too small for a UInt32" now says what to do:** when `tc_tree`, `tc_plc_read`,
  `tc_plc_create` or `tc_plc_write` meet this error of the Automation Interface (seen on a PLC project added in the same
  IDE session), the message adds that the IDE has not settled the new PLC project yet: save all, reopen the solution, retry.
- **`tc_hmi action=build` builds an HMI project that an earlier change left unloaded** instead of saying "not part of
  the open solution": the project is reloaded first (the reply says so); if that fails, the error says it is unloaded and
  how to reload it. `tc_hmi_page`, `tc_hmi_control`, `tc_hmi_symbol` and the Scope tools with `reload` (default) also
  reload a project they find already unloaded.
- **`tc_plc_project_add` with a template name stops early when the template is missing** and lists the folders searched
  and the templates available, instead of failing inside TwinCAT. The template folders of newer TwinCAT builds
  (`Components\Plc\Build_<build>\PlcTemplates\...`) are searched too. A failed attempt no longer leaves the new project
  folder behind.
- **`tc_plc_create kind=interface_method` and `kind=dut_alias`:** as the Automation Interface documents it, an interface
  method is created with its return type (instead of the language/return type pair of a method) and gets a declaration
  without implementation; an alias is created with its declaration `TYPE X : <type>; END_TYPE`, built from the new
  parameter `baseType` or taken from `declaration` - without a base type it is refused with a clear message.
- **`tc_packages_change` accepts tcpkg.exe in `%ProgramData%\Beckhoff\TcPkg`** (TcPkg's own install folder) when it is safe
  to start it with administrator rights: valid Authenticode signature, and only Administrators, SYSTEM or TrustedInstaller
  own and may change the exe and every folder from `%ProgramData%\Beckhoff` down to it. Otherwise the refusal now says
  exactly what failed (e.g. which account may write to which folder) instead of only "not in the program folders".
  TcPkg's install lets normal users create files in these folders; the new opt-in **Start tcpkg although users may write
  to its folder** (`TCAGENT_TCPKG_ALLOW_USER_WRITABLE`, settings window page "Gates and confirmations", off by default,
  never taken from a project or an MCP configuration) tolerates exactly that for `%ProgramData%\Beckhoff\TcPkg\tcpkg.exe`,
  with a warning in the question, the result and the log. The refusal is now given before anybody is asked.
- **`tc_packages_change action=feed_remove` removes the feed again:** it passed `-y`, which `tcpkg source remove` does not
  know (tcpkg 2.1: "Unrecognized command or argument '-y'"), so every removal failed after the UAC prompt.
- **Documentation:** a module or plugin change reaches a running AI client without a restart (**Reload** in the settings
  window or `TcAgent.exe reload`), not only after one (PLUGINS.md); the activate gate is described as on by default and
  switchable (`TCAGENT_ACTIVATE_GATE=0`) instead of a hard gate (KNOWLEDGE_LAYERS.md, TOOLS.md); neutral library name in
  the PLAINTEXT.md example.
- **TcAgent Chat: the IDE no longer hangs while the agent works with background agents.** The chat wrote to the agent's
  input on the UI thread (the question, Stop, ACP requests); when the agent did not read its input - several agents
  streaming, a permission card open - that write never returned and Visual Studio / the XAE Shell stopped responding.
  All writes now run in the background; one that has not finished after 15 s is shown in the chat, and Stop then ends the
  session. Permission and question cards no longer stop the chat from reading the agent's output while they wait.
- **Diagnostics for a hanging IDE:** a stall of the UI thread is now logged while it lasts (after 10 s, in
  `%LOCALAPPDATA%\TcAgent\bridge\bridge.log`) with the tool running, what the chat does, the memory of the process and the call stack of the UI
  thread - before, a hang that ended with closing the IDE left no trace.
- **`tc_plc_write` / `tc_plc_create`: code that the IDE did not keep is no longer reported as written.** Methods of one POU
  written in quick succession could end up empty while the tool said "written" (the IDE was still saving the shared
  `.TcPOU` file). Every written part is now read back; a write that did not arrive or met a busy file is repeated once,
  and a text that still differs is reported.
- **`tc_scope add_channel` records ENUM and alias variables** as their elementary base type (e.g. an ENUM with USINT
  base as UINT8); `dataType` overrides a type that is not elementary.
- **Errors from the IDE keep their origin in the log:** a failing call on the STA thread is rethrown with its original
  call stack (it was lost, e.g. for "Value was either too large or too small for a UInt32" from the Automation Interface).
- **`tc_refactor apply` asks in the TcAgent Chat:** while the chat is working, each change comes as a card with **Apply / Apply all /
  Reject / Cancel** instead of a separate dialog the user had to find. A dry run that takes long says it is still planning
  instead of "waiting for the user's decisions".

## [0.55.0] – 2026-11-17

The built-in knowledge in this version is TcAgent_Knowledge 1.1.0 (unchanged).

### Added
- **Clean up TcAgent's files** - Knowledge window, tab **Storage**: what TcAgent keeps under `%LOCALAPPDATA%\TcAgent` per area
  (chats, attachments, TcUnit runs, logs, caches, server versions, downloaded updates, `*.bak-*`, files of ended processes)
  with size, oldest, rule and what the rule removes; **Clean up …** shows every item first and uses the recycle bin; per
  project **Delete everything of this project …**. Once a day the safe areas are cleaned in the background. Rules in
  `settings.json` `"retention"`; never touched: backups, knowledge, settings. CLI: `TcAgent.exe storage [clean|auto|project-delete]`.
- **Install updates from the chat, also in the XAE Shell** - **Install …** closes the IDE (it asks to save), installs the
  package (VSIX installer, or the XAE Shell ZIP with `install-xaeshell.ps1`) and starts the IDE again with the same solution;
  the XAE Shell now downloads its ZIP from the release itself (`update download --kind xaeshell`, checked against
  SHA256SUMS.txt). **Test builds:** `TCAGENT_UPDATE_FOLDER` names a folder with built packages; one there is offered when it
  is newer or the same version built again (another `TcAgentBridge.dll`), with **Skip this build** (`update local`).
- **Chat history, stage 2** - **⋯ > Earlier conversations …** lists the saved conversations of the solution (read, continue,
  delete); a continued conversation goes on in the agent's own session when the backend is the same and the session is still
  there (Claude Code `--resume`, ACP `session/load`), otherwise with the summary as before. The history now also keeps your
  answers to question cards and the id of the agent's session.
- **Newer built-in knowledge without a new TcAgent** - the TcAgent Chat looks once a day for newer tags of the knowledge
  repository and shows what changed; **Use x.y.z** makes that version the built-in level (cache under
  `%LOCALAPPDATA%\TcAgent\builtin`), **Skip this version**, and **⋯ > About TcAgent** goes **Back**. Only versions this TcAgent can
  use are offered ("Needs TcAgent" in their changelog); the package stays the fallback and pipelines always keep it
  (`TCAGENT_BUILTIN=package`). `updates.json`: `"builtinUpdates": false` or `"builtinVersion": "1.1.0"`. CLI:
  `TcAgent.exe update builtin [check|apply|skip|back]`. Your copies of built-in, company or team files show
  **↑ original changed** in the Knowledge window when their original changed, with **Compare**.
- **TcUnit report and window: tables in the test texts** - `///` lines that start and end with `|` are shown as a table
  (first line the head, a `|---|` separator line is left out, number columns right-aligned) in the HTML report, light and
  dark, and in the details of the TcUnit Tests window, e.g. the step table of a path test.
- **Chat history per solution** - for every backend of the TcAgent Chat (Claude Code, GitHub Copilot, Gemini, Codex):
  the chat keeps every conversation on this PC (`%LOCALAPPDATA%\TcAgent\chats\<solution>-<hash>\`, never in Git):
  questions, answers, one line per tool call, a stop, and the agent's task list where the backend reports one (Claude
  Code, ACP backends such as Copilot). Opening the solution again shows the last conversation;
  within 8 hours the next question continues it. The first question to the agent gets a short summary - questions, last
  answer, open tasks - and the new tool `tc_chat_history` (read, list, search) reads more, with every AI client. Kept 90
  days / 50 per solution; **⋯ > Delete chat history of this solution**; `"saveHistory": false` in `chat-backends.json`
  switches it off. The chat now also follows a solution change of the IDE (new session in the new folder).
  [docs/USER_GUIDE.md](docs/USER_GUIDE.md#what-the-vs-extension-tcagentbridge-adds)
- **Knowledge window: several items at once in every list** - select with Shift or Ctrl, the actions of the bar and the
  context menu work on all selected lines with one question. Sources (installed): My changes, Update and merge (every
  preview first, conflicts in the merge window), What's new upstream, Revert, Keep as own version, Uninstall, Copy path,
  "Select all like this"; Files: Open, Move to level, Switch off/on, Delete, Copy path and the Source actions; Backups and
  Reference docs: Delete and Copy path; Platforms: Copy path; Modules: Switch on / Switch off. Actions for one item (rename,
  edit, propose, open folder) are grey while several are selected.
- **TcUnit shipped with TcAgent** - TcUnit 1.3.2 (MIT license, `thirdparty\TcUnit` with its license next to
  `TcAgent.exe`, listed in THIRD-PARTY-NOTICES.md). `tc_library action=ensure_tcunit` installs it into the TwinCAT library
  repository only if TcUnit is missing or older there (a newer one stays) and adds the reference to the PLC project if it
  has none; `TcAgent.exe tcunit ensure --solution <sln>` does the install for pipelines and reports the reference.
  `doctor` now also finds TcUnit in the library folder of TwinCAT 4026 (`PlcEngineering\Managed Libraries`).
- **Condition window: rewrite it, truth table** - ⤢ in the Inline-Logic-View or Tools > Rewrite condition (TcAgent) ...
  Tab *Rewrite*: NOT inward (De Morgan), NOT inward with the comparisons turned (`NOT (a < b)` → `a >= b`), NOT outward,
  simplify, write out in full, `= TRUE` uniform or removed - before and after in the look of the editor, laid out with the
  formatter rules of the project, each proven over every combination and the code read again and checked; **Apply**
  replaces the condition in the editor in one step (Ctrl+Z takes it back). Tab *Truth table*: when it is TRUE or every
  combination (up to 10 sub-conditions), the combination of now marked, copy as a table. Tab *Sub-conditions*: value now
  and where the variables come from. [docs/USER_GUIDE.md](docs/USER_GUIDE.md#condition-window-rewrite-it-truth-table)
- **Tools menu:** Condition at the cursor (TcAgent) opens the Inline-Logic-View, Rewrite condition (TcAgent) ... the window.
- `TcAgent.exe condition --layout`: each rewrite as the code that replaces the condition (`code`, checked again in
  `codeChecked`), the whole truth table in `results`; `tc_condition` offers turned comparisons.

### Fixed
- Search, documentation, risk and refactoring analysis save everything open in the IDE first (like `tc_save`), so code
  written with `tc_plc_write` is in the files they read; the search result says "saved first". Not in ask/propose mode -
  there objects with unsaved changes are read through the IDE. Changes to the code still go only through the IDE.
- Documentation, risk analysis (`tc_doc`, `tc_risk_rules`, `TcAgent.exe doc`) and `tc_refactor` read the code from the saved
  project files as well, the IDE only for objects open with unsaved changes - the risk analysis over a project with 430
  objects crashed Visual Studio the same way as the search. The result is the same (checked on the example project).
- `tc_plc_search` no longer crashes Visual Studio in big projects: it searches the saved project files (in seconds instead of
  minutes) and asks the IDE only for objects open with unsaved changes; reading every object through the IDE crashed
  devenv.exe (C++ exception in KERNELBASE, reproduced twice on a project with 430 objects, feedback FB-4E5119CA).
  `source=ide` keeps the old way.
- `tc_test_run`: code in folders starting with `_` (e.g. `_this`) now counts for "changed since the last
  download" - a changed test suite there was run with the old code (feedback FB-6BF3EC9E).
- `TcAgent.exe tcunit list|report|watch --attach [pid]`: the solution of the running IDE, no `--solution` needed (FB-D902BE21).
- A missing assembly after an update while TcAgent was running (e.g. TwinCAT.Ads on the first ADS call) now says so and
  asks to restart the AI client, instead of a bare FileNotFoundException (FB-A0080B14).
- `TcAgent.exe library` / `tc_library_save`: a PLC project without a title says what to fill in (Title, Company, Version in
  the project information) instead of only "not a managed library".
- `tc_motion_add kind=nc_task` returned an empty path and the next `kind=axis` found no Axes folder - the new NC task is
  looked up again by its name; `tc_motion` lists the tasks with their paths.
- `tc_coe action=add`: the new entry no longer takes over "CompleteAccess" from the PDO entry it copies its format from
  (a single subindex was written as a complete access).
- `tc_refactor` works in a solution with several PLC projects - it finds the project of the object (`plcProjectPath` optional);
  before it stopped with "Several PLC projects".
- Editor context: two objects with the same name (e.g. a method `Exchange` in two FBs) no longer both appear as the
  open object.
- `tc_task set cores`: a warning when a core is not a real-time core - the activation would fail.
- **TcUnit report showed old test texts** after a run without download when only `///` comments had changed: a run now
  saves what is open in the IDE before it reads the tests (texts and line numbers are current), and the report button
  of the window saves before it makes the report.
- **TcUnit tests of a PLC project kept in its own .xti file** are found again (TcUnit Tests window, `tc_test_run`,
  `tcunit list`): the `PrjFilePath` of the .xti is relative to the .xti, not to the .tsproj (the .tsproj folder is still
  tried for older projects). A PLC project whose .plcproj is not found is now named with the path tried instead of being
  left out silently.
- Knowledge > Sources: a commit in a source shows as an update of the installed items it touches. The content of the
  item in Git decides (`git diff` between the installed and the source commit), not a version number in its header; a
  source in a folder on this computer is read again whenever the state is shown, so the commit shows at once (was: only
  after **Check for updates**, whose result the list did not even show until a refresh). **Browse and install …** marks
  them **↑ update available** (or **✎** when you changed the item too), offers them ticked with "Only updates", and
  **Update …** brings them to the new commit where they are installed. `sources pull` takes `--level`.
- Chat: Stop no longer ends the Claude Code session - it interrupts the running answer only, an open question
  card counts as not answered, and the next question goes on with the whole conversation (was: a new session without
  the history). Only if Claude Code has not stopped after 8 s is the session ended as before.
- Format ST code and Apply in the condition window: one Ctrl+Z takes it back (was two - select all and paste were two
  undo steps, now one compound action of the editor).
- Inline-Logic-View: 📌 (pin), ⏸ (freeze) and ⊟ (fold) no longer end Visual Studio - a click ran an empty action.
- A sign in a condition stays at its number (`fSine < -0.5`, was `< - 0.5`).
- Condition window: a long nested condition is laid out over several lines with its inner groups further in, also when
  `cond.lines` is `preserve` (the rewrite had stayed one line of about 200 characters).
- Format ST code: when the cursor stands in a section switched off in the code, the status bar says so with the marker
  and its line, instead of "already formatted"; an `off` without `on` is named too (`format --json`: `off`, `offToEnd`).
- Format ST code: the clipboard is tried again for a second when another program holds it.

## [0.54.0] – 2026-11-09

The built-in knowledge in this version is TcAgent_Knowledge 1.1.0 (unchanged).

### Added
- **Inline-Logic-View (Ctrl+Alt+B)** - the condition under the cursor (IF, ELSIF, WHILE, UNTIL, a boolean
  assignment, also in a CASE branch) as a logic diagram: lamps with names and declaration comments, gates with
  right-angled lines, NOT as a dot; online everything fulfilled turns green and the top line says what is missing; scroll
  bars, branches fold by a click (⊟ folds all fulfilled ones). Members of a library base and enum values as array index
  are resolved.
- **Inline-Scope (Alt+click, Ctrl+Alt+T)** - the history of variables in a popup: BOOL as steps, numbers as lines, enums with names;
  time axis 5 s to 10 min with mouse-wheel zoom, frozen it moves through the last 10 minutes; cursor with values,
  min/max, CSV; `TcAgent.exe watch` reads every 20 ms (only reads).
- **Conditions as logic (`tc_condition`, `TcAgent.exe condition`)** - the sub-conditions of an IF, when it is true (prime
  implicants), rewrites that mean exactly the same (De Morgan inward/outward, simplify, write out in full, `= TRUE`
  uniform or removed), each proven over every combination; never a rewrite that changes the meaning, no simplifying with
  calls, no rewriting with AND_THEN/OR_ELSE. Online: each variable resolved through the declarations to its ADS path
  (inherited also from a library base, THIS^/SUPER^, reference, pointer checked for 0, array index read first, GVL; not
  read and said why: interface members, properties without monitoring, method locals, VAR_TEMP, calls), the value of every
  sub-condition, the result and what is missing for TRUE; the instances of a POU are found. The IDE window follows.
- **Formatter: brackets, lines and columns for conditions** - 14 `cond.*` rules (one sub-condition per line, brackets
  around sub-conditions and groups, tight or spaced group brackets, NOT inside or in front, room for NOT, AND/OR at the end
  or the start, next lines under the bracket or indented, inner groups indented or flat, closing brackets, comparisons and
  comments in columns, `IF(` or `IF (`, also boolean assignments) and the profile `conditions-aligned`. Brackets are only
  added, never removed; the safety net checks the expression trees. Tested on 66,618 sections with several combinations.
  [docs/FORMATTER.md](docs/FORMATTER.md#conditions-brackets-lines-and-columns)
- **TcAgent settings window:** Tools > TcAgent settings ... (also ⋯ in the TcAgent Chat and the Knowledge window) - every
  setting of TcAgent in plain words on pages (general and mode, target systems, gates and confirmations, knowledge and
  levels, advanced), with its value, where it comes from (default, saved, set from outside) and the details; Save writes
  settings.json and the running servers read it again at once; export and import. Built from one schema
  (`TcAgent.exe settings [--set KEY=VALUE] [--export|--import]`); a test checks that every variable the code reads is in
  it and in the User Guide (9 were missing there).
- **Release target systems, also for a time:** Target systems in the settings window or `TcAgent.exe targets add <netId>
  [--access read] [--until 1h|today|<date>]` - write (and read) or read only, for good or until a time; a release that ran
  out stops at once. The user mode runtimes of this PC (their own AMS Net ID) are found and offered; "From routes ..." takes over targets from the ADS routes of the TwinCAT router (read only by default). Only a person
  releases (no agent tool), every change goes to the audit log, a refused call says why. Reading stays free for every
  target. `targets.json` applies to all projects on the PC, in addition to `TCAGENT_ALLOW_TARGETS`.
- **Formatter fixes found by the condition rules:** a bit access (`dwStatus.4`) is read as one operand by the expression
  check of the safety net.
- **Reload settings without a restart:** ⟳ Reload (F5) in the TcAgent settings window (or `TcAgent.exe reload`) - every running TcAgent
  reads settings.json, targets and mode, modules.json and the plugins again, the agent gets the new tool list, the chat says what changed.
- **ST formatter:** Ctrl+Alt+F (or Tools > Format ST code (TcAgent)) formats the PLC object in the editor - indentation,
  case of keywords, spacing, aligned declarations, blank lines, long calls with one parameter per line, and brackets around
  AND groups inside OR so the order is visible. Declaration and implementation, also unsaved; Ctrl+Z takes it back.
  A safety net keeps the meaning (the same tokens, the same expression trees, a second run gives the same text); a part
  it cannot read stays unchanged. Every rule is configurable in `formatting.json` on the knowledge levels, with locks;
  `// tcagent-format: off` ... `on` and the pragma form keep sections as they are. `TcAgent.exe format --stdin|--file|--show-rules`.
  [docs/FORMATTER.md](docs/FORMATTER.md)
- **Formatter settings with a preview:** Tools > Formatter settings (TcAgent) ... - every rule in plain words with its value and
  level, search, start from a profile, details of the selected rule; a change shows at once what it does (before | after,
  example or the open object, changed lines marked, in the font and syntax colors of the TwinCAT editor, light or dark); Save writes the changed rules into formatting.json
  of a level (`TcAgent.exe format --save`), locked rules stay locked. **Wish a rule or feature ...** opens a GitHub issue with
  the example of the preview. formatting.json is part of the knowledge backups.
- **Formatter layout rules:** `layout.blocks` (one statement per line, block bodies on their own lines), `layout.then` (THEN/DO/OF
  at the end of the condition or on their own line), `wrap.conditions` + `wrap.operator` (long conditions and boolean
  assignments: one term per line at the weakest AND/OR), `align.assignments`, `align.named-args`, `blank.around-blocks`;
  profile `structured`. Checked on 66,618 parts of real code with several rule sets: no change of meaning, every result stable.
- **Formatter settings in German or English** (by the answer language of the chat, English for every other language), values in
  plain words ("keep as written" instead of `preserve`); Format ST code speaks the same language.
- **Export and import of the formatter rules** in the settings window (a formatting.json with every rule) and `TcAgent.exe format --export`.
- **Formatter rule `comment.decl-position`:** the comment of a declaration above it or at the end of its line; the safety net checks that every comment is still there.
- **Formatter rules for CASE:** `comment.case-labels: enum` writes a comment above each label that has none - the comment
  of the enum value from the DUTs of the project, otherwise its name; `blank.case-branches` puts a blank line between the
  branches, after the label line, or both.
- **Formatter rule `layout.short-if`:** `IF … THEN` with one statement and `END_IF` on one line when it stays within the set
  number of characters; `layout.long-if: expand` gives a one-line IF that is longer than that its own lines.
- **Formatter rule `space.tabs`:** a tab inside a line becomes spaces up to the next tab stop of `indent.tab-width`, so the
  text keeps its column (default); tabs in comments and strings stay.
- **Formatter rule `indent.underscore`:** a name that starts with `_` one column further left (in declarations or everywhere),
  so its letters line up with the other names.
- **An example for every formatter rule:** the code as written and the result for each value, made by the formatter itself
  (`TcAgent.exe format --examples`) - in [docs/FORMATTER_EXAMPLES.md](docs/FORMATTER_EXAMPLES.md) (a test keeps it current)
  and in the details of a rule in the settings window.

### Fixed
- **Selected rows in the dark theme** (TcUnit Tests, Knowledge window, settings windows) were hard to read; they now take the
  colors of the VS theme.
- **The prompt list** (/ in the chat) opened too low the first time; it has its full height at once.

## [0.53.0] – 2026-11-08

The built-in knowledge in this version is TcAgent_Knowledge 1.1.0.

### Fixed
- **Own windows and dialogs** (update, About, the knowledge dialogs, Ask from code, confirmations) show the TcAgent icon instead of the one of the IDE.
- **New code without a specification:** outside a workflow the agent could create new functions without asking. Now TcAgent
  asks once per chat at the first new FB, program, function or method: go on without a specification, or clarify first.
- **The question about the specification** follows the answer language of the chat (German or English), and the chat asks the agent
  to write what a person reads in a question, a specification or an advice in that language too, also as tool arguments.
- **Knowledge window:** an item that waits for a plugin, a module or another TcAgent showed `✓ applies`. It now shows `✗ needs …`,
  the column Why says what is missing.
- **`tc_check` and `TcAgent.exe check` said OK despite compiler errors in solutions with several PLC projects**, for example a
  program and a TcUnit project. The next PLC project clears the messages of the one before, and the error list was read only at
  the end, so only the last project counted. The list is now read after each PLC project; the same for `analyze`, `tc_static_analysis` and for
  `tc_build checkAll=true`, which also lost the messages of the build.
- **`tc_test_results` showed 0 failed in every suite and named no failed test.** TcUnit writes the details of a test in
  several messages, the parser expected one line. A failure of a run that a reset cut off is no longer listed twice.
- **`tc_lib_signatures` ignored `version`:** it returned the version the project resolves, labelled and cached it as the requested one.
  Another version now comes from the library export, with a note. Wrong cache entries are ignored.
- **`tc_activate` and `tc_runtime_mode` returned before the PLC could be read.** They now wait for TwinCAT and the PLCs and report the
  states. `tc_activate` says when the target of the project changed. `tc_runtime_mode` warns if a PLC is in another state than before
  config mode.
- **`tc_errors`:** runtime messages with their time, really sorted, and `max` means the newest ones.
- **`tc_plc_online`:** a login says whether something was loaded (nothing, online change, full download). The state comes from the port of
  this PLC on the target of the project, not from port 851 of the local system.
- **`tc_open`** waits until the TwinCAT project is loaded, instead of reporting that there is none.
- **`tc_hmi`** no longer takes an HMI project from a folder next to the solution: it only names it. Projects in solution folders are found.
- **`tc_io_scan`** says that no scan was made outside config mode, instead of "No I/O devices found".
- **`tc_library action=resolve`:** the name alone is enough, and the answer is the effective version instead of `*`.

### Added
- **Update notice with what is new:** the notice of a new version shows the CHANGELOG.md sections of every version between the
  installed and the newest one (also versions that were never released on their own), not only the short text of the release.
- **Knowledge window:** every list sorts by a click on a column header (again: the other way), and keeps the order when it is read again.
  Switching a module on or off reads the files again at once, so items that wait for it show it without a refresh.
- **Knowledge window:** a … button picks a folder in the dialogs New source / Edit source and Levels (company, team, platform repositories; with several, it adds one). An empty name of a new source takes the name of the folder or repository.
- **Knowledge window, deleting a source:** asks whether the items installed from it go as well - unchanged ones are uninstalled (a copy goes to the backups), ones you changed are kept as your own version.
- **Advisor (Shadow):** an agent that reads and advises, never changes. `tc_advisor` keeps advice with evidence and a ready
  order in the project (`.tcagent\advisor`), a run is read only (TcAgent refuses every change). `TcAgent.exe advise` runs it
  without a window at night or after a failed pipeline, `/advise` in the chat. The Knowledge window has a tab Advisor: rate
  with one click, **Act on it …** puts the order into the chat and marks the advice sent; the agent marks it done when the work
  is proven, or you do. Advice can be deleted from the list. Several advice can be selected and rated, marked done, deleted or
  sent to the chat as one order at once. [docs/ADVISOR.md](docs/ADVISOR.md)
- **Review of a whole project:** workflow `project-review` and prompt `/review-prj` - deterministic checks over everything first,
  then the structure, deep reviews of at most 10 hotspots, a report with a traffic light per area; findings become advice.
  `TcAgent.exe advise --trigger project` runs it without a window, e.g. once a month.
- **Advisor (Live):** at the running plant, read only. `/advise-live` in the chat, `TcAgent.exe advise watch` notices a PLC or
  the runtime leaving Run, an exceeded cycle time and the fault signals of `.tcagent\advisor-watch.json` (by hand or in the
  chat), and starts a run with `--run`. A plugin brings its diagnosis skill and signals in an `advisor.json`. Before it reads
  code it checks that the project matches what runs (project name and build time on the PLC, newer sources, unsaved changes).
- **Knowledge follows the modules:** skills, workflows, prompts, rules and lessons can name the modules they need
  (`tcagent-requires-module: scope`). While one is switched off they show `needs module` and do not take effect. Items that only
  name tools of a switched-off module stay active, with a note in the lists.
- **Specification before code:** the new checkpoint `spec-ok` in the workflow `new-feature`. The agent interviews you, TcAgent then asks
  you itself to confirm the specification or to skip it, and until then the run writes no PLC code.
- Agent guide: a result counts only with a tool output from after the last change, and a check-and-fix loop stops after 3 rounds
  or when the same error comes back.
- Built-in knowledge TcAgent_Knowledge 1.1.0: workflows `bug-fix`, `safe-activation`, `online-change`, `refactoring`,
  `library-update`, `io-commissioning`; skills `plc-spec-review`, `plc-fix-compile`, `plc-alarm-diagnosis`, `plc-traceability`,
  `plc-multi-review`, `plc-st-patterns`, `plc-skill-authoring`, `plc-retro`; 14 prompts for them.
- **Skills, workflows, prompts, rules and lessons can name the plugin they need:** `tcagent-requires-plugin` in their metadata, with versions
  (`line-check >=1.2 <2.0`). Without a fitting plugin that is ready and switched on, the item cannot be installed from a
  source, `pull` does not update to it, and an item already there shows `needs plugin` and does not take effect.
  The lists of skills and workflows say what is missing. `tcagent-requires-tcagent: >=0.53` does the same for the version of
  TcAgent, for items that use something older versions do not have.

## [0.52.0] – 2026-11-04

The built-in knowledge in this version is TcAgent_Knowledge 1.0.0.

### Fixed
- **Visual Studio start: TcAgent blocked the IDE for up to 9 s,** which could bring up the bar saying that it does not respond. The chat window
  started the agent while it was created, on the UI thread of the IDE (a cold start of the agent took 8.8 s). The agent, the search for its
  program and the setup check at the start now run in the background; the window opens at once and shows "starting", the agent follows when the IDE has loaded (a question
  sent before that starts it right away). The stall monitor of the extension ticks every 250 ms instead of 50 ms and no longer
  names a tool of a server that has ended; the log says how long the chat window and the agent start took.
- **`tc_find_references` in big projects: no answer within 60 s, the IDE hung** (one report ended with a crash of the IDE, its cause
  is not known). The text search read every object through the Automation Interface, on the UI thread of the IDE. It now reads
  the project files (unsaved changes are not included, the result says so), the tree paths come from the same files, and the
  whole call answers within about 45 s: the cross references get 25 s and 8 s for reading them, a second query does not queue
  behind one still running, and the text search is returned in any case.
- Knowledge window, tab Platforms: Delete on a platform connected through `TCAGENT_PLATFORMS` ended with "not a file of a knowledge level". It
  now detaches the platform, after asking; its files stay where they are.
- `tc_delete` without `name` or `parentPath` says what is missing instead of "Value cannot be null (source)".

### Changed
- The built-in knowledge (skills, prompts, workflows, risk rules) now lives in its own repository
  [TcAgent_Knowledge](https://github.com/ThorstenBrach/TcAgent_Knowledge), included as the Git submodule `knowledge/`: every TcAgent version
  ships a known state of it. Nothing changes in the package; clone with `--recurse-submodules`.
- Knowledge window: the tab Documentation is now **Reference** ("Manuals, datasheets and library docs the agent searches",
  `tc_docs`) - it is not documentation of TcAgent and not the templates. The texts of the window say "reference source".

### Added
- **General TwinCAT risk rules** shipped with TcAgent (`knowledge/risk-rules/twincat-general.md`): 11 rules and 21 agent checks for
  every project (several based on the Top 20 Secure PLC Coding Practices), in addition to the rules in the code. **Pipelines:** two of them are `high` (password in the code, `__NEW`
  without `__DELETE`), so `doc --risks --fail-on high` can fail where it passed before.
- **New versions in the TcAgent Chat** (`src/Updates.cs`, `vsbridge/ChatUpdates.cs`, `TcAgent.exe update`): once a day, after the
  IDE has loaded, the extension asks GitHub for the releases (an anonymous request; pipelines and the agent never do). A newer
  version shows a line above the conversation and a dot on ⋯, **What's new** the release notes down to the installed version,
  with Download, Install, Open on GitHub, Skip this version and Later. The download only starts on a click and must match
  SHA256SUMS.txt of the release; Install opens the VSIX installer, nothing installs silently. The XAE Shell keeps the browser
  download and the documented steps of the ZIP. Switches in About; `updates.json` on the company or team level locks them.
- **Reset TcAgent** (Knowledge window ⋯ > Reset TcAgent, `TcAgent.exe reset`): back to a fresh installation, to choose levels, platforms, sources and
  plugins again. Confirmed by typing `delete all`. Nothing is deleted: your knowledge, plugins and modules move to
  `%LOCALAPPDATA%\TcAgent\reset-<date>\`, the connections leave `settings.json`. Projects with their `.tcagent` stay as they are.
- **The knowledge repository as a predefined source:** `tcagent-knowledge` (TcAgent_Knowledge) stands in the tab Sources from the start, so
  newer skills, prompts and rules can be installed between two versions of TcAgent. Nothing is read from it until somebody browses
  it or installs an item; it needs Git. Switch in ⋯ > About TcAgent, `"knowledgeSource": false` in `updates.json` locks it off.
- **Newer versions in the repo sources**: once a day the sources in use are fetched (no pull, no sign-in window) and a line in the
  chat leads to the tab Sources.
- **About TcAgent** (⋯ > About TcAgent, `TcAgent.exe about --json`): author, license, the versions of the extension, server, IDE and
  TwinCAT, the components with their licenses (the license texts in a window), the update switches. ⋯ also has **Check for updates**, which
  always answers in a dialog.
- **Shared folders in the TcAgent Chat** (`src/SharedFolders.cs`, `vsbridge/ChatShared.cs`, `TcAgent.exe shared`): Attach … > Share a
  folder, a folder dropped on the input, or ⋯ > Shared folders. The agent reads these folders without asking; changing a file there
  still asks. A question decides for folders and files: only this chat, or kept in the knowledge for this solution or all
  solutions (a file as a copy). The list stays on this PC, goes with Backup and Restore, and kept folders are also Reference
  sources for `tc_docs`. Drives, the user profile, its key folders and system folders are refused, with the reason.
- **Answer language in the TcAgent Chat** (⋯ > Answer language): the language of Windows (new default), the language of the
  question, or one of the languages of the Windows user (`answerLanguage` in `chat-backends.json`). Before, the answer
  followed the question, so prepared prompts in English gave English answers.
- Prepared prompt `/check-coding-rules`: compares the open object with the coding rules, apart from the risk analysis.
- Prompt list: right click **Edit** opens your own prompt, **Edit my copy** a copy of a built-in, company or team prompt on your level.
- Prompt list: it keeps one height while it is open, also with another category or a longer preview, so the categories stay under
  the mouse. Many categories wrap and scroll from the fourth row on.
- **Prompt library** (`src/Prompts.cs`, `vsbridge/ChatPrompts.cs`, [docs/KNOWLEDGE_LAYERS.md](docs/KNOWLEDGE_LAYERS.md#prompts)):
  prepared prompts as a new kind of the knowledge - `prompts\<name>.md` on every level, kind *Prompts* in the Files tab
  of the knowledge window, from repositories through Sources, in the backups. In the TcAgent Chat `/` at the start of a
  line or the button **Prompts** opens a list above the input with search, categories and a preview; Enter inserts the
  prompt (it is not sent, it can be adapted), Ctrl+Enter inserts and sends. `{object}`, `{selection}`, `{solution}` are
  filled from the editor; other values are asked in a card: `{input:…}` in the text (`|a|b` a choice, `=value` a default)
  or `params:` in the header (types text, number, choice, bool, pou = search list of POUs, GVLs and tasks; default, options,
  required, help); `tcagent-send: true` sends right after the card; recently used prompts come first; **Save as prompt …** under
  an own message. Six neutral prompts are shipped, one example for every form. `TcAgent.exe prompts [--json]`.

### Known issues
- The bar of Visual Studio about TcAgent can still appear on a start; blocks of several seconds remain while TwinCAT loads the project. Their
  cause is being looked at for 0.52.1.
- `tc_find_references` is not yet confirmed on a very large project, also for 0.52.1.

## [0.51.0] – 2026-11-02

### Added
- **Modules** (`src/Modules.cs`, [docs/PLUGINS.md](docs/PLUGINS.md)): the tools in 13 modules (core, plc-code, test,
  runtime, io, motion, hmi, scope, safety, docs, knowledge, packages, system) that can be switched on and off in a
  `modules.json` on the company, team, user and project level – company and team can lock a module, `core` stays on, a
  module needing a switched-off one is off too. A switched-off module is not in the tool list of the AI client and its
  tools are refused with the module's name; the command line keeps every tool. `TcAgent.exe modules [enable|disable]`.
  The server tells the client when the tool list changes with the solution (`tools.listChanged`).
- **Plugins** (`src/Plugins.cs`): own tools as programs in any language speaking MCP over stdin/stdout, in
  `<level>\plugins\<id>\plugin.json`, offered as `x_<id>_<tool>`. Every call goes through the policy, the confirmation
  and the audit log with the class the plugin declares (undeclared = changing, confirmed every time); a plugin uses
  TwinCAT through `tcagent/call`, i.e. through the built-in tools with all their checks. Plugins of the team and project
  levels run only after `TcAgent.exe plugins approve` for exactly their content (SHA-256); the company level can allow
  all, none or listed plugins. Example plugin `docs/plugins/todo-finder` (PowerShell).
- **Tab Modules in the Knowledge window** (`vsbridge/KnowledgeModules.cs`): a check box per module for me (default) or
  this project, grey with the reason when it cannot be changed here; the plugins of every level with their state;
  **Approve plugin …** shows the program, folder, level, tools and hash - only a mouse click on Approve approves (no
  Enter, no keyboard, no UI automation); details with the tools, dependency, window and the `modules.json` of every
  level; the status line counts the modules, plugins and tools the agent sees. `TcAgent.exe modules --json` lists the
  tool names and every level's settings, `TcAgent.exe plugins --json` the plugins.
- The TcUnit Tests window stays open when the module Tests is switched off and says so, with "Switch on (for me)".

### Changed
- Documentation: the TcUnit window follows runs started elsewhere (user guide, README), `tc_test_results` reports only
  the last run, `tc_plc_create` explains reserved names, the warning about TFS/VSS source control bindings (`tc_attach`,
  troubleshooting); the XAE Shell installation shows how to unblock the ZIP in PowerShell (`Unblock-File`) before
  extracting it; modules and plugins in the README, TOOLS.md, KNOWLEDGE_LAYERS.md, PIPELINE.md and the agent skill;
  the live times of the TcUnit window in TCUNIT_TESTS.md.

### Fixed
- **XAE Shell: no TcAgent window after installing from a ZIP that was not unblocked.** Every extracted file kept the mark
  "downloaded from the internet" (Zone.Identifier), `install-xaeshell.ps1` copied it along, and the shell (.NET Framework,
  no `loadFromRemoteSources`) refused to load the marked `TcAgentBridge.dll` (0x80131515) - no window, no setup on the
  first start, `%LOCALAPPDATA%\TcAgent\app` empty, while the script reported success. The script now stops before
  installing (also with `-BuildOnly`) and says what to do: Unblock the ZIP, extract it again, run it again. It never removes
  the mark itself - that stays the user's decision.
- **TcUnit Tests window: the time of a suite and the total stood still while a test ran** - they only counted finished tests.
  Now they count the running test too and go on every half second, like the line of the test itself; the progress line
  shows the time of the run as well ("Running · 120 of 3751 · <test> · 2:13 min"), so a long test does not look like a hang.
- **TcUnit run: up to a minute (and more) between the end of TcUnit and the result in the window.** After every run TcAgent
  read the IDE error list (up to 20,000 entries, up to 15 times) for the failure texts - slow with thousands of tests, and
  even without a failed test. Now only when a test failed, within 15 s; the window shows the numbers at once ("reading the
  failure messages …") and the texts follow.
- The MCP server ignores a byte order mark at the start of the input (clients on .NET Framework write one).
- The Knowledge and TcUnit windows close the input of the TcAgent.exe they start: an older TcAgent.exe that does not know
  a command (and starts the MCP server instead) ends at once instead of waiting.

## [0.50.0] – 2026-11-01

0.49.0 was not published as a release of its own; its changes are part of this one.

### Added
- **TcAgent with the TwinCAT XAE Shell alone** (no Visual Studio 2022, no build tools) – preview: tested in the 32-bit shell
  on a PC that also has Visual Studio 2022 (shell-only simulated with `TCAGENT_IDE_ASSEMBLIES`); a PC without Visual
  Studio 2022 and the 64-bit shell are not tested yet. Every release gets the package
  `TcAgent-XaeShell-<version>.zip` (built by `build-vsix.ps1`) with the extension prebuilt for the 32-bit shell
  (`bridge-vs15`, built against the shell) and the 64-bit shell (`bridge-vs17`, the Visual Studio 2022 build - not tested
  in that shell yet), the server and `install-xaeshell.ps1`. The script installs from the package without compiling and
  copies the server into the extension's folder; on its first start the shell sets TcAgent up like Visual Studio does
  (server to `%LOCALAPPDATA%\TcAgent\app`, interop from TwinCAT, AI clients after asking).
- `install-xaeshell.ps1 -Vsix <file>`: from the source, the server for the shell comes from a VSIX file instead of the VSIX
  installed in Visual Studio 2022. `-BuildOnly` also checks a package.
- `TcAgent.exe diag` names where the IDE automation (EnvDTE) was loaded from.
- `TCAGENT_IDE_ASSEMBLIES`: further folders with the IDE's automation assemblies (a shell installed elsewhere).

- **Source control bindings warning:** a solution still bound to TFS/VSS (the section in the .sln, `Scc*`/SAK entries in the
  project files, `.vspscc` files) made the IDE crash or refuse changes ("Cannot insert project") while TcAgent edited it -
  `tc_attach` and `doctor --solution` now warn and say how to unbind; TcAgent does not change these files.
- **`tc_plaintext` / `st import`: `fromPlc` / `--from-plc <name>`** - import a text folder that was exported from a PLC
  project with another name; without it the warning lists the folders found.
- **Delete feedback reports** in the Feedback tab: **Delete …** (Del) asks first (default No) and then removes the selected
  reports and their status records from the feedback file for good (`TcAgent.exe knowledge feedback --action delete
  --key <ids>`); the file is held exclusively while it is rewritten, other TcAgent processes retry their append.
- **docs/UI_GUIDELINES.md** – the UI/UX rules for every window and dialog of the extension (tabs and ⋯ menu, 4-6 main
  actions, master-detail, states as symbol and word, long actions in the background, keys, empty states, check boxes,
  visible safety information, vocabulary, privacy, theme colors, narrow windows, mockup before building); CONTRIBUTING.md
  and the agent guide (`agents/TCAGENT_GUIDE.md`, `SKILL.md`) point to it.
- TcUnit progress block: the optional outputs `Cycle` and `Cycles` of the running test (shown as "cycle x/y").
- The TcUnit window keeps the last 5 results of every test per solution (`%LOCALAPPDATA%\TcAgent\tcunit\history.json`).

### Changed
- `TcAgent.exe` is built against **EnvDTE 8.0** (NuGet EnvDTE 8.0.2 / EnvDTE80 8.0.3 instead of 17.0, plus stdole
  7.0.3302 - Microsoft, Visual Studio SDK license as before, not shipped): it uses the EnvDTE of Visual Studio 2022 (17.0,
  compatible) or of the 32-bit XAE Shell (8.0), which it now also finds in the shell's folder. Tested: "check" in a hidden
  Visual Studio 2022 and in a hidden XAE Shell with the shell's own EnvDTE.
- Messages without a server name the XAE Shell way too.

- **Knowledge window reworked after a UX review** (`vsbridge/KnowledgeWindow.cs`):
  - Top bar with real tabs (the selected one underlined, a badge counts what needs attention there), the platform as a
    short link, ⟳ (F5) and a ⋯ menu with Levels …, Backup now …, Restore …, Refresh and Copy diagnostics.
  - New tab **Backups**; History is now **Workflow runs** (with a note instead of an empty chart while there are fewer
    than two runs).
  - Overview starts with **what the agent gets in this project** (each entry opens the Files tab with that kind) and
    **Needs attention** (items from a source changed or newer, Git changes, documentation not reachable, open
    blocker/major feedback) with links to the tab; rates show "—" and "needs 5 runs" until there are 5 runs.
  - States as symbol and word instead of a colored dot: ✓ applies, ↷ replaced, ⊘ switched off, ✎ changed locally,
    ↑ newer in the source, ⇅ both changed, ✗ missing, ⚠ not reachable, ○ empty.
  - Files: one toolbar row with **Switch off ▾** (for this project / for me) and **Source ▾**, filters in their own row
    (search with hint and ✕, Ctrl+F), kinds as words, a detail header with the fitting actions as links and the file
    folded; the columns Git and Why only while a line has something in them (Source / license gets the room).
  - Sources: **Browse and install …** first and highlighted, rare actions under **More ▾**, Check for updates and Update
    all next to the heading, **Copy URL**, the output folded while it is empty, empty states.
  - **Browse and install** dialog: search, kind filter, "Only not installed", state column (installed where, not
    installable), details of the selected line, several items ticked with check boxes (the ticks stay when the filter
    changes; Space ticks the line) instead of a Ctrl/Shift selection that one click beside it would lose.
  - Platforms: the decision for this project on top with Set for this project … and Detect automatically.
  - Documentation: search like the agent right in the tab (Enter), state "○ empty – use Add documents …" in grey instead
    of an error, shorter intro.
  - Feedback: "Show:" filter label, the issue text as an editable section with its own heading.
- **The IDE stays responsive:** every call of TcAgent.exe from the knowledge window runs in the background with a thin
  progress bar; before, many actions (merge, propose, backup, restore, platforms, feedback text) blocked the IDE until
  they were done. Calls from the background now also pass the open solution (it was missing there).
- **Feedback:** successes and hints in the status line or a yellow info bar below the tabs (with a link such as Open
  folder) instead of a dialog to click away; errors stay dialogs. Long texts in confirmations (merge preview, update
  plan, restore difference, install list) scroll; for risky steps Enter cancels. The status line shows on the right
  what the tab holds.
- **Buttons follow the selection:** they are only enabled when they fit the selected entry (toolbar and context menu).
- **Keyboard:** F5 refreshes and Ctrl+F jumps to the search box while the window is active (the IDE no longer takes
  them); Enter opens and Del deletes in every list; toolbar buttons can be reached with Tab.
- **Dialogs in the colors of the IDE** (light, dark, blue), OK only when the input is valid (checked while typing, the
  reason below the field), the restore choice and the backup list with a filter.

- **TcUnit Tests window in the same style** (`vsbridge/TcUnitWindow.cs`):
  - Tool bar with words: Run all, Run selected (runs the ticked tests), Run failed, Stop, Report and ⋯ (Refresh F5,
    Expand/Collapse all, Save/Load selection …).
  - The counters as labelled filter chips All / Passed / Failed / Off, next to the search (Ctrl+F).
  - Progress line "Running · 4 of 18 · <test> · about … left", afterwards "✖ 2 failed · 16 passed · 24 switched off ·
    time · target …" in red or green.
  - Columns Test / Description / Result / Time instead of Duration / Traits / Error Message; the result as symbol and
    word, for suites in words ("✖ 1 failed · ✔ 3 passed").
  - Suites switched off for the run as one line "⊘ switched off (n)".
  - A test over many cycles shows "◐ running · cycle x/y" (from the progress block) or its running time.
  - Details like the HTML report: Expected / Actual / Message, code link, enable bool, Run again, Copy failure, the last
    5 runs of the test; build errors of a run appear there too.
  - The legend of the symbols in the status line; colors for the light and the dark theme.
  - Check boxes stay the way to choose tests – a click beside them loses nothing; a grey one says why ("no enable bool –
    runs only with its whole suite or Run all").
  - The root line says "runs suites in sequence" / "in parallel" instead of the TcUnit call; top right the state of the
    runs with the target ("Not run yet · 9 tests · target: local runtime").
  - **Runs started elsewhere are shown too:** a run started in the IDE (activate, login, start), by another client or
    a pipeline on the target of the window appears live like a run of the window. New command `TcAgent.exe tcunit
    watch` (the window starts it in the background): reads only over ADS – PLC state, TcUnit's progress and the enable
    bools that decide which tests run; it writes, resets and starts nothing, and the target must be allowed like for
    `ads_read`. Before, only runs of the window itself and of `tc_test_run` were shown.

- **TcAgent Chat in the same style** (`vsbridge/ChatView.cs`, `ChatWindow.cs`, `ChatCards.cs`, `ChatAcp.cs`):
  - The result of "Set up clients" as one line in an info bar ("TcAgent x is set up for n clients – restart the open
    ones") with **Details** (left-aligned, user folders as %LOCALAPPDATA% / %USERPROFILE%) and **Copy** - no longer a
    block of centered paths in the conversation. Other notices are one left-aligned line.
  - The start shows suggestions to click instead of a welcome text.
  - The backend with a short name ("Claude Code") and a dot for its state: ready / starting or working / error (the
    reason in the tooltip and the status line); a backend that starts per question is checked for its program.
  - Tool calls as compact lines: ◐ while running, ✓ / ✗ with the first line of the result and the time, **details**
    (parameters and result), **diff** for `tc_plc_write` / `tc_plc_create` (the saved object against what the agent
    writes, compare window). Claude's tool results are read now; Copilot (ACP) reports completed and failed calls.
  - Cards with **Goal**, **Consequence** and **Gate**, a filled primary button with the focus (Enter) and Esc for no;
    **Answer** only when every question is answered; a card closed by New chat / Stop says so.
  - Runtime confirmations (TCAGENT_CONFIRM) as a gate card in the chat while a chat answer runs in the open window:
    the target (AMS Net ID) in bold, a warning for a target that is not this PC, Execute / Don't execute. Safe by default:
    Enter never confirms (the focus is on Don't execute, Enter and Esc cancel), Execute reacts only to a mouse click -
    not to the keyboard or UI automation, so an agent cannot answer it; the card is scrolled into view. Without an open
    chat window or a running chat answer the dialog stays (default No, the warning for a remote target as well). The
    server passes the target and whether it is this PC to the bridge.
  - Input with a placeholder ("Ask Claude Code about this solution …"), a removable chip with the editor context that
    goes with the question, attachments as chips, **📎 Attach …**, the keys below the field in full (wrapped, never cut).
  - ⋯ menu grouped: Chat (editor context, check after changes, New chat, Copy conversation) / Windows / Setup and help
    (Set up clients, Copy diagnostics, Open user guide) and the version line.
  - Status line: the backend state, while working "◐ … is working · n tool calls · time · last tool", afterwards
    "✓ Done in … · n tool calls".
  - Esc stops the answer while the agent works; "Stopped by you" is a neutral line instead of a red error; answers
    have **Copy**; errors are marked with ⚠ (not only red); Copy diagnostics no longer opens a message box.

- Knowledge window: the actions on an item from a source are named **My changes** and **What's new upstream**; F2 renames
  a file, Ctrl+C copies the path of the selected line in every list; long paths in the details are shortened in the
  middle (Copy path copies the full one); red only for errors ("⇅ both changed", a worse trend and "not installable" are
  orange).

### Fixed
- `build-vsix.ps1` could ship an older package: with a `Platform` variable in the console (e.g. `x64`) MSBuild writes to
  `vsbridge\bin\x64\Release`, but the script only looked in `vsbridge\bin\Release` and took a package left there by an
  earlier build. It now takes the package this build wrote, wherever it is, and stops if there is none.
- Build warning IL3000 (`Assembly.Location` in the single-file build) in `TcAgent.exe ci` removed.

- **`tc_test_results`** showed FAILED details of earlier runs next to the summary of the last one: only the last run counts now
  (and with TcUnit's per-test lines only tests that failed in it).
- **`tc_plc_create`** with an IEC keyword, operator, standard function or type as name (e.g. method `Add`) only said "Name
  mismatch": it now says why and suggests a name.
- **`tc_archive`** described the archive as the whole solution: `.tszip` is the TwinCAT project (configuration with its PLC
  projects) - TwinCAT HMI and Scope projects are not in it; the solution archive `.tnzip` is made in the IDE.
- **`tc_plc_search`** over a large project could run until the client gave up and the IDE connection looked lost: a time
  budget (default 40 s, `seconds` up to 240) returns the hits so far with a hint (narrow with `path`, or search the
  exported .st files).

## [0.48.2] – 2026-10-31

### Fixed
- `vsbridge\install-xaeshell.ps1`: the build for the XAE Shell failed with CS0234 (`SVsDifferenceService`,
  `IVsDifferenceService`, `__VSDIFFSERVICEOPTIONS` in `Microsoft.VisualStudio.Shell.Interop`) - the compare window of the
  knowledge window needs `Microsoft.VisualStudio.Shell.Interop.11.0`, which is now referenced from the shell's own
  assemblies. A missing interop assembly of the shell is explained in the output.
- `vsbridge\install.ps1` and `uninstall.ps1` without administrator rights stopped with an `UnauthorizedAccessException`
  (uninstall even silently did nothing); both now check the rights before changing anything and say what to do
  (PowerShell "Run as administrator", or the VSIX, which needs no rights).

### Added
- `install-xaeshell.ps1 -BuildOnly`: only builds for the XAE Shell (normal user, nothing installed, no prompt).

## [0.48.1] – 2026-10-27

Release since v0.28.5: the knowledge of TcAgent in levels (company, user, team, platform, project) with skills,
workflows and Git sources, self-improvement from run logs, a knowledge window to manage all of it, backups of the
knowledge, a chat window on the Agent Client Protocol and issue forms with anonymized reports. The internal versions
0.29.0 to 0.48.0 were not published; their changes are summarized here.

### Added

**Client neutrality**
- `tc_ask_user`: questions of the agent with options (recommended first) and a free answer in every AI client – a card
  in the TcAgent Chat, the client's own question dialog (MCP elicitation) elsewhere.
- `%LOCALAPPDATA%\TcAgent\settings.json` as the single source of TcAgent's settings and of the registered server;
  `setup-clients.ps1` sets up every client from it. TcAgent.exe applies its `env` at every start (a variable set by the
  client or the pipeline wins).
- `AGENTS.md` as the single guide file in a project (`CLAUDE.md` and `GEMINI.md` import it).

**Knowledge levels and platforms** ([docs/KNOWLEDGE_LAYERS.md](docs/KNOWLEDGE_LAYERS.md))
- One scheme for coding rules, risk rules, skills, workflows, lessons, documentation sources and templates on the
  levels built-in → company (`TCAGENT_COMPANY`) → user → team (`TCAGENT_TEAM`, several with `;`) → platform → project;
  the later level wins. One file per topic, front matter in the Agent Skills format with `tcagent-locked` /
  `tcagent-force`, `disabled.json` switches files off without changing them.
- Platforms (automation frameworks): `<company or user>\platforms\<name>\` or own repositories (`TCAGENT_PLATFORMS`);
  set in `.tcagent\config.json` or detected from the referenced libraries and terms of `platform.md`, ambiguous → the
  agent asks.
- `tc_knowledge` (platforms, effective, why, disable/enable, split), `scope=team|platform:<name>` for the tools that add
  rules, skills and lessons; a shared level in Git changes by a commit on a new branch for a pull request, never pushed.

**Skills and workflows**
- Skills in the open Agent Skills format (`<level>\skills\<name>\SKILL.md`), `tc_skills` (list, show, add, mirror),
  built-in TwinCAT skills `requirements-interview`, `plc-debugging`, `plc-code-review`. The skills that apply everywhere
  are mirrored into the skill folders of the agent CLIs – by the client setup and at every server start, only what
  changed (`TCAGENT_SKILL_MIRROR=0` switches it off).
- Engineering workflows with checkpoints (`<level>\workflows\<name>\WORKFLOW.md`, `check-ok`, `build-ok`, `tests-ok`),
  `tc_workflow`, built-in workflow `new-feature` (requirements → change plan → code → check → build with 0 errors →
  tests → review → save). A checkpoint step runs the check itself.
- Hard gate before `tc_activate`: a build with 0 errors first (`TCAGENT_ACTIVATE_GATE=0` switches it off); the refusal
  tells the agent to show the errors and ask before changing code.

**Self-improvement**
- Run logs of the workflows, locally in `%LOCALAPPDATA%\TcAgent\runs\` (counts and names only, last 100 runs).
- `tc_improve`: KPIs per workflow, proposals by fixed rules (step hints, revert, promote lesson, frequent error,
  duplicate lesson, stale tool), apply after asking, evaluation over the next 10 runs, revert, promote with a check for
  project and machine names (`privateTerms`).

**Sources: skills, workflows and rules from Git repositories**
- `tc_sources` and `TcAgent.exe sources`: add a repository, search, install (license check: MIT, Apache 2.0, BSD, ISC
  accepted with their notice, source-available and unlicensed refused, others only after confirmation; scripts are
  listed, never run), status, pull, diff, promote. `<level>\skills.lock.json` pins every item (commit, checksum,
  license); `TcAgent.exe sources sync` restores exactly these in a pipeline.
- Overlay skills (`metadata.tcagent-extends`) adapt a general skill without copying it.
- Install into every level; a level kept in Git gets a commit on a new branch for a pull request.
- Local changes of installed items: the state locally changed / upstream newer / both changed (checked on opening,
  refreshing and saving); compare with the installed version (compare window of Visual Studio), revert, keep as own
  version (`tcagent-detached`), update and merge three-way (conflicts in the merge window of Visual Studio), propose
  upstream as a pull request (a branch in a working copy of the source plus a patch – pushed only when you confirm, to
  the source or your fork), uninstall. `tc_sources action=changes|merge|propose|revert|detach|uninstall`.

**Knowledge window** (View > Other Windows, or ⋯ > Knowledge in the chat)
- Overview (KPI tiles, workflows, improvement proposals), Files (every knowledge file of every level with its status:
  new, add existing, open, rename, move to level with name check, switch off/on, delete, copy path; Git per level with
  fetch, pull, commit, push), Sources (sources and installed items with all actions above, browse and install),
  Platforms (detection, set for the project, new, delete), Documentation (every source of `tc_docs` with its state:
  add links, folders and documents, search like the agent with hits that open – PDFs on the page of the hit), Feedback
  (see below), History (workflow runs, adopted changes, backups), Levels … (company, team and platform folders in
  `settings.json`).
- One vocabulary and order in every tab; toolbar and context menu show the same actions; errors as a message.
- `TcAgent.exe knowledge json|new|move|rename|delete|disable|enable|git|platform|docs|feedback|settings` – the actions
  of the window for scripts.

**Backup and restore of the knowledge**
- Every level is backed up automatically before every change (knowledge window, chat tools, command line) as a ZIP with
  `manifest.json` (TcAgent version, level, SHA-256 of every file), only when it changed since its last backup, the last
  20 per level, in `%LOCALAPPDATA%\TcAgent\backups\knowledge\`. A level in Git: its uncommitted changes only.
- Restore of the whole level, one file or one skill/workflow: the difference first, then the confirmation; the current
  state is backed up before. **Backup …** / **Restore …** in the knowledge window, `TcAgent.exe knowledgebase
  list|backup|diff|restore`.

**Chat window**
- The chat speaks the Agent Client Protocol (ACP): a persistent session, live text and tool calls, permission cards,
  Stop as `session/cancel`. GitHub Copilot is the first ACP backend (`copilot --acp`); `setup-clients.ps1` switches the
  former Copilot entry over. The stream-json way stays for Claude Code.
- Copy diagnostics in the ⋯ menu.

**Tests and deterministic first** ([docs/DETERMINISTIC_FIRST.md](docs/DETERMINISTIC_FIRST.md))
- `tc_test_skeleton`: the TcUnit test suite of a function block, generated the same way every time (enable bools,
  an `InitialOutputs` test, one test per public method with every parameter, naming and folder of the existing
  suites, `instanceName`).
- The TcUnit Tests window shows a run started by an AI client live.

**Feedback and support**
- The knowledge window anonymizes `tc_feedback` reports (names of computer, user, solution and projects,
  `privateTerms`, user folders, paths, IP addresses / AmsNetIds) for editing and opens them as a prepared GitHub issue –
  you check and send it yourself.
- `TcAgent.exe diag`: versions of TcAgent, extension, TwinCAT and IDEs, runtime state, Windows, .NET, knowledge levels
  as a Markdown list without names or paths.
- GitHub issue forms (bug report, feature request, reports from TcAgent) with a Diagnostics field, questions in the
  GitHub Discussions, private security reports (`SECURITY.md`).

**Runtime data backup – experimental**
- `tc_backup` / `TcAgent.exe backup|restore`: persistent variables, the `RETAIN`/`PERSISTENT` variables of the code and
  include patterns (recipes, parameters; `.tcagent\backup.json`) via ADS into one JSON file per PLC; `diff`; `restore`
  writes only values that differ to symbols that exist with the same type, only to allowed targets, after confirmation
  and with the PLC stopped unless `whileRunning`. **Experimental: not yet tested against a running PLC.**

### Changed
- Coding workflows end with a build with 0 errors, always preceded by `tc_check` (a pre-compile without code
  generation); the guidance of every agent says so.
- Agents change code only when the user asked for a change; errors found on the way are reported and the user is
  asked.
- `tc_coding_rules` shows the level of every rule file and the platform of the project and lists skills and workflows.
- Documentation sources are read from every level including the team levels; `tc_docs action=sources` shows level and
  state; `tc_docs_add` refuses entries that are neither a URL nor a folder.
- `TCAGENT_LESSONS` keeps working; `TCAGENT_TEAM\lessons\` replaces it.
- TcAgentBridge serves several requests at once; messages name no single AI product.
- `setup-clients.ps1` writes a configuration only when it changes and keeps the first and the last 3 backups per file.

### Fixed
- A running chat session kept talking to the server it started with after a TcAgent update; it now restarts with the
  new server. Changes of `chat-backends.json` take effect without restarting Visual Studio.
- A test run started from the chat blocked the IDE briefly for every event.
- `tc_test_skeleton` left out required inputs, which did not compile.
- Names with capitals or spaces (platform, skill, source) were refused with a message in the status line only.
- The backup list in the History tab got no height in a smaller window.

## [0.28.5] – 2026-10-25

### Changed
- TcAgent Chat: permission questions and follow-up questions of the agent are cards in the conversation instead of
  separate dialog windows. A permission card offers Allow once, Allow for this session and Deny. A question card shows
  its options to click, a field for another answer, Answer and Skip. After the answer the card stays in the conversation
  with the decision. New chat, Stop or the end of the session answer an open card with Deny / not answered.
- TcAgent Chat top bar: only the backend, **New chat** and a **⋯** menu remain. The menu holds Send editor context,
  Check after changes, TcUnit Tests, Set up clients and the version. The version shows in the top bar only when the
  server and the extension differ or the server is not set up.
- The agent in the chat knows that permission questions are shown to the user, so it no longer claims that there was
  no question. An error after an allowed call is a real tool error.

## [0.28.4] – 2026-10-24

### Added
- TcAgent Chat (Claude Code backend): when Claude needs a permission its rules do not give, e.g. reading a file
  outside the solution folder and the shared folders, the chat window now asks. Options: **Allow once**, **Allow for
  this session** (the rule Claude Code suggests, e.g. Read in that folder, until the chat session ends) or **Deny**
  (default; closing the dialog = deny). Before, such calls were refused without a question and the agent only reported
  that it had no access. Technically: the persistent session runs with `--permission-prompt-tool stdio` and the window
  answers the `can_use_tool` requests.
- TcAgent Chat (Claude Code backend): follow-up questions of the agent come as a dialog. Each question shows its
  options to click, with their descriptions (several at once if the question allows it), plus a field for a free answer.
  The answer goes back to the agent, and Cancel tells it that the question was not answered. The agent is asked to use
  this tool (`AskUserQuestion`) for decisions instead of ending its answer with a question.

### Fixed
- `tc_check` / `TcAgent.exe check` ("Check all objects") crashed the TwinCAT XAE Shell in solutions with Remote Manager
  3.1.4020.56 (access violation in `TwinCAT System Manager.dll` 4020.56, RPC 0x800706BE, unsaved changes lost;
  FB-23CB01DE, FB-BDB62B01, FB-CE48B5F9, FB-D1AD25B9). TcAgent called the newest `ITcPlcIECProject*` interface of its
  interop on the PLC project item from the tree enumeration. That item is a generic tree item; the call reached the
  old DLL with a method layout it does not have. Now the PLC projects are fetched with `LookupTreeItem` (the real
  project object), and `CheckAllObjects` is called by name (IDispatch). Checked with 4020.56 (library project plus TcUnit
  project, no crash, real results) and 4026.19.

## [0.28.3] – 2026-10-23

### Security
- `tc_packages_change`: tcpkg no longer runs through `cmd.exe` with administrator rights. A feed name like `x&calc` went
  unchecked into that command line. Now TcAgent itself runs elevated (`TcAgent.exe tcpkg-elevated`, UAC prompt) and
  starts `tcpkg.exe` directly, without a shell, and only from the program folders or `C:\TwinCAT`, never from a PATH
  folder the user can write to.
- tcpkg arguments are checked before the confirmation and again in the elevated process (`Guards.TcpkgArgs`):
  - package ids and versions: only `[A-Za-z0-9._-]`
  - feed names: words of `[A-Za-z0-9._-]` separated by single blanks (the Beckhoff feeds are named like "Beckhoff Stable Feed")
  - feed sources: an http(s) URL or an absolute folder, without quotes and shell characters
  - options: a fixed set only
  `tc_packages` (read only) checks the same.
- Confirmations: if nobody can be asked (no question dialog in the AI client, no TcAgentBridge dialog in the IDE),
  `ads_write`, activation, PLC start/stop and the other runtime actions are refused with a clear message instead of
  running unconfirmed. Running without a question needs the deliberate setting `TCAGENT_CONFIRM=off` (pipelines,
  unattended agents). The command line (`test`, `sil`, `hil`, `tcunit run`) is not affected.
- TcUnit test report:
  - The command of `report` in `.tcagent\tcunit.json` comes with the solution and runs only after you approve it once for
    this solution and exactly this command text: in the TcUnit Tests window a question shows the command, or use
    `tcunit report --approve <id>`. Until then TcAgent's own report is made. Approvals are kept per Windows user in
    `%LOCALAPPDATA%\TcAgent\tcunit-report-approved.json`.
  - TcAgent's own report: only absolute http(s) links are clickable, and they are encoded for the attribute. A status
    from `last.json` only becomes a known class name. A Content-Security-Policy allows no external resources and no
    script but the report's own (hash).
  - The window opens only an `.html` file that exists.
- TcUnit runs: `tc_test_run` names the target of `.tcagent\tcunit.json` in the confirmation and in the whitelist check
  (`TcUnitRun` checked it already). A saved test selection cannot set a target (a `"target"` key is refused).
  `--tests @file` / `tests=@file` read only `*.tcunit.json` and `*.txt` files.
- Unit tests: `GuardsTests` (tcpkg arguments, quoting, confirmation without a channel, report links, report approval),
  selection files without a target.

## [0.28.2] – 2026-10-22

### Added
- TcUnit Tests window: buttons **Expand all** / **Collapse all** (all suites) in the tool bar, as in the Test Explorer.

### Fixed
- Test report, view grouped by `reportGroupBy`: the number of suites of a group counts the suites that ran.

## [0.28.1] – 2026-10-22

0.28.0 was a local test build only; its changes are listed here.

### Added
- **TcUnit Tests window** in Visual Studio 2022 and the TwinCAT XAE Shell (View > Other Windows > TcUnit Tests, or the
  Tests button of the TcAgent Chat), close to the Test Explorer: tree PLC project > suite instance > test read from the
  code, Run all / Run selected / Run failed / Cancel / Refresh, search and status filter, counters, progress bar
  "Test n of N: name" with the remaining time, details with description, `EXP`/`ACT`/`MSG`, duration and code
  position; double-click opens the test method. The tree is read again after a build and when code files are saved.
  Guide: `docs/TCUNIT_TESTS.md`.
- `TcAgent.exe tcunit list --solution <sln>`: TcUnit suites, instances and tests from the project files (no IDE) as
  JSON – file, line, `///` description, paths of the enable bools `bRunSuite` / `bRun_<TestMethod>`; suites through
  base suites, instances in PROGRAMs and GVLs (also arrays), test names known only at run time are marked.
- `TcAgent.exe tcunit run` and tool **`tc_test_run`**: runs a selection of tests (`--tests` / `tests`: instances, suite
  types, `instance@test` or test names). Build and activation only if the code changed since the last download,
  reset of the PLC via ADS, all enable bools written (TRUE = selected, FALSE = the rest), start via ADS, live results
  per test from TcUnit's own test table, failure texts from the runtime messages, reset again – TwinCAT stays in Run
  mode, no IDE login. One JSON event per line for the window, `cancel` on stdin stops the run, optional JUnit file.
  Optional settings in `.tcagent\tcunit.json` (`plcProject`, `target`, `timeout`, `progress` block). A remote target
  must be allowed in `TCAGENT_ALLOW_TARGETS`; the window asks once per run for it.
- TcUnit Tests window: button **Report** (HTML test report of the last run, opened in the browser), counter "n of N
  test(s) selected" / "4 of 6 done (67 %)" during a run, a partly ticked suite shows the third checkbox state.
- `TcAgent.exe tcunit report --solution <sln>`: HTML report of the last run. Every run keeps its results as JUnit XML in
  `%LOCALAPPDATA%\TcAgent\tcunit\<solution>-<hash>\last.xml`; the report is made by the command of `report` in
  `.tcagent\tcunit.json` (placeholders `{junit}`, `{html}`, `{solution}`, `{solutionDir}`) or by TcAgent's own report
  for every project: suites and tests with the `///` descriptions of the code, result, duration, failure text, code
  position and enable bool, run information (target, git commit, TcAgent, selection), summary per suite, search and
  filters; tests switched off for the run are counted separately (run record `last.json` next to `last.xml`).
  `tcunit report --builtin` uses it even if `report` is set.
- Test case texts in the code: below its first line the `///` comment of a test method or suite may hold sections
  (`Setup:`, `Steps:` with `1.` lines, `Expected:` with `-` lines, `Link:` ...); `tcunit list` returns them as
  `details`, the window shows them in the details, the report under every test (the case of a generated suite under
  each of its tests).
- Test report grouped by a `///` section: `reportGroupBy` in `.tcagent\tcunit.json` (e.g. `Blocks` for the function
  block under test) adds a second view to the report, switchable with the suite view; a test with several values is
  listed under each of them. A `///` line directly above a call in the suite body adds to the text of the called method.
- TcUnit Tests window laid out like the Visual Studio Test Explorer: icon tool bar, status filter buttons with counts
  (several combinable), framed search box, list with resizable columns Test / Duration / Traits / Error Message,
  "Test Detail Summary". Test selections can be saved and loaded (`*.tcunit.json`); `tcunit run --tests @file` and
  `tc_test_run tests=@file` run a saved selection.
- Menu entry View > Other Windows > TcAgent Chat (Visual Studio 2022 and XAE Shell).
- Unit tests for the test discovery and the selection (`TcUnitDiscoveryTests`).

### Fixed
- Update of `%LOCALAPPDATA%\TcAgent\app\<version>\` while an AI client still runs `TcAgent.exe` from there: the running
  file is set aside (`*.old-<time>`, deleted at the next start) and the new one copied, instead of keeping the old
  TcAgent with the message "still in use".
## [0.27.0] – 2026-10-20

### Changed
- **Format of the plain-text ST files** (`st export|check|import`, `tc_plaintext`): every block is its declaration, an empty
  line, the implementation indented by two blanks, an empty line and the `END_` line; the POU ends with its own
  `END_FUNCTION_BLOCK` / `END_PROGRAM` / `END_FUNCTION`, methods, properties and actions follow after it; properties and
  interfaces have no `END_PROPERTY` / `END_INTERFACE`; GVLs and DUTs are followed by two empty lines; whitespace at the
  ends of the texts is not written. The import tells declaration and implementation apart by the indentation (no
  `// @implementation` lines any more); whitespace at the ends of a text or of its lines does not count as a change.
  Text folders of earlier builds are rewritten by the next `st export`; their import is refused (methods before the
  `END_` line, code not indented). Round trip without changes for all checked objects. Tests: `PlainTextRepositoryTests`
  (objects of a real library with their reference text files), `PlainTextLayoutTests` rewritten.
- THIRD-PARTY-NOTICES: System.Reactive, the Adobe Glyph List (BSD-3-Clause) and the Adobe Core 14 AFM files embedded in
  PdfPig with their license texts. The VSIX ships the third-party notices of the .NET runtime
  (`THIRD-PARTY-NOTICES-DOTNET.TXT` next to `TcAgent.exe`).
- README: the source code contains no code from Beckhoff; trademark owner Beckhoff Automation GmbH & Co. KG.
- Fixed versions of the shipped packages (instead of `6.1.*` / `0.1.*`) and a NuGet lock file `packages.lock.json` in
  the repository: the VSIX ships only versions whose licenses were checked. Beckhoff.TwinCAT.Ads 7.0.389 (current
  release line, MIT; adds TwinCAT.Ads.ConfigurationProviders and Microsoft.Extensions.Configuration*, MIT), PdfPig 0.1.16.
- `setup-clients.ps1` also reads the configuration of newer Claude Desktop versions (`%LOCALAPPDATA%\Claude-Data\Claude_*\`).
- TcUnit conventions for agents (SKILL.md, agent guide, USER_GUIDE): suites with the enable bools `bRunSuite` /
  `bRun_<Test>` and a `///` description per test, so tests can later be selected one by one.

### Security
- Pipeline examples: pull requests from forks never run on the self-hosted TwinCAT runner - the GitHub workflows skip
  them (`if:` on each job), the Azure Pipelines and GitLab examples name the setting that keeps them off; RUNNER_SETUP
  mentions the guard.
- Bridge pipe `TcAgentBridge.<pid>` only for the user who runs Visual Studio / the XAE Shell and only on this PC: own DACL,
  network access (SMB) denied. Before, Windows granted Everyone/Anonymous read access and the pipe was reachable over the network.
- TcAgent only talks to a bridge served by Visual Studio or the XAE Shell (server process id must match the pipe name)
  and connects with impersonation level Identification. A foreign program behind the pipe name is refused, and a
  confirmation asked through it counts as "no".

## [0.26.2] – 2026-10-17

### Added
- **Plain-text ST files** – `TcAgent.exe st export|check|import --solution <sln>` and the tool `tc_plaintext`: the PLC code
  as one `.st` file per POU, GVL, DUT and interface (`<solution>\st\<PLC project>\<folder>\<name>.st`) – TwinCAT's
  declaration and implementation text unchanged, methods (`METHOD … END_METHOD`), properties (`PROPERTY … GET … END_GET
  SET … END_SET END_PROPERTY`) and actions (`ACTION <name>: … END_ACTION`) inside the POU before `END_FUNCTION_BLOCK` /
  `END_PROGRAM` / `END_FUNCTION` / `END_INTERFACE` (IEC 61131-3 3rd edition layout). Works on the project files, no IDE.
  - `st export` writes only changed files (`--clean` removes files of deleted objects); `st check` exits 1 when the text
    folder differs from the project – a CI gate for a committed text mirror with readable diffs. Every exported file is
    read back first; an object the text cannot reproduce exactly is reported (warning, `st check`: difference).
  - `st import` takes edited files back into the existing project: changed declarations/implementations replaced with
    Ids, order and unchanged XML byte-identical (LineIds of changed blocks removed), new methods/properties/actions/
    accessors and new `.TcPOU`/`.TcIO`/`.TcGVL`/`.TcDUT` files (with `.plcproj` entries) created, nothing deleted;
    renames/moves refused, a file with a block line inside a declaration or implementation (e.g. a `METHOD` without
    `END_METHOD`) refused with its line; `--dry-run`; refused (exit 2) while an IDE has the solution open. Through
    `tc_plaintext` the import writes through the connected IDE instead (then `tc_save`, `tc_check`).
  - Import accepts both layouts: sub-objects inside the POU (the export format) or after its `END_` marker (the format
    of the first internal builds). A re-export rewrites such existing text folders once; until then `st check` reports
    their POUs with sub-objects as `differs`.
  - A `// @implementation` line separates declaration and implementation where the split is ambiguous; graphical bodies
    (SFC, LD, FBD, CFC) appear as `// @implementation SFC - ...` and stay untouched. Format: `docs/PLAINTEXT.md`.
- **references.json** – `st export|check` and `tc_plaintext` also write/compare `<folder>\<PLC project>\references.json`
  with the library references of each PLC project (`Name`, `Version`,
  `DistributorName`, `Namespace`; UTF-8 without BOM, CRLF, 2 blanks indentation). Placeholders from
  `<DefaultResolution>`, overridden by a project-specific `<PlaceholderResolution>` (the library TwinCAT really uses);
  library references from `Include` (`newest` → `*`); `Namespace` is `null` when it equals the name; placeholder
  parameters are left out; sorted by name for stable Git diffs. Written only when it changes; `st check` reports
  `missing`/`differs` (line ends ignored); `--clean` never removes it; `st import` ignores it.
- **Unit tests** – `tests\TcAgent.Tests` (xUnit, .NET 8, no TwinCAT needed): `dotnet test tests\TcAgent.Tests` –
  references.json and the `.st` layout (export format, round trip without changes, old layout still imported).

## [0.24.3] – 2026-10-15

Build server and pipeline release: tested end to end with a self-hosted GitHub Actions runner on a developer PC.

### Added
- **SBOM** – `tc_sbom` and `TcAgent.exe sbom --solution <sln> [--out <file.cdx.json>] [--plc <names>]` write a CycloneDX 1.6
  SBOM per PLC project (default `<solution>\sbom\<PLC project>.cdx.json`): the PLC project with its version and the git
  commit/branch, one component per library reference with resolved version (`*` resolved like TwinCAT: newest installed),
  vendor, placeholder, requested version, purl `pkg:generic/<vendor>/<name>@<version>` and the SHA-256 of the library file
  from the library repository; dependencies. Missing data is marked (`not found`, `unresolved`, `unknown`).
- **Library lock file** – `tc_library_lock` (action `check`/`write`) and `TcAgent.exe lock --solution <sln> [--plc <names>] [--check]`:
  `<solution>\.tcagent\libraries.lock.json` with the resolved library versions per PLC project, sorted for clean Git diffs
  (not rewritten when nothing changed); `--check` lists added/removed/changed libraries and exits 1 on differences,
  2 without lock file - a pipeline gate against "a different library version on the build machine".
- **Pipeline configuration in the repository** – `.tcagent/pipeline.json` describes the steps of the TwinCAT pipeline
  (`doctor`, `check`, `build`, `analyze`, `doc`, `test`/`sil`/`hil`, `library`, `archive` or any other TcAgent.exe
  command; options as JSON keys, comments allowed) and `TcAgent.exe ci` runs them in order, each as its own TcAgent.exe
  with a fresh IDE: live output with a header and a log group per step (GitHub Actions, Azure DevOps), stop at the first
  failing step unless `continueOnError`, `"enabled": false`, default JUnit file per step in the results folder, summary
  table on the console, in `results/ci-summary.md` and in the GitHub job summary. `--only`, `--from`, `--dry-run`,
  `--config`; `--init` writes a starter file. New templates `docs/pipeline/github-actions-ci.yml`,
  `azure-pipelines-ci.yml` and `pipeline.example.json`.
- **Runner guide** – `docs/RUNNER_SETUP.md`: your own TwinCAT build server with a GitHub Actions runner step by step
  (doctor, Git repository, token, `setup-runner.ps1`, first run, operation, build server, troubleshooting), tested on a
  developer PC; `.gitignore` template for TwinCAT projects `docs/pipeline/twincat.gitignore` (`**/` patterns, HMI packages).

### Changed
- `test`/`sil`/`hil` with an explicit `--target` that is not allowed are refused (exit 2) **before** Visual Studio is
  started - the check took a full solution load before.
- `doctor --solution` asks TwinCAT's library manager whether TcUnit is installed (independent of the repository folder).

### Fixed
- `TcAgent.exe test`/`sil`/`hil` with a target outside `TCAGENT_ALLOW_TARGETS` now ends with exit code 2 (refused) instead of
  3 (infrastructure) - the pipeline shows a configuration error, not a broken build machine.
- `ci`: an output path that already starts with the results folder (`"out": "results/doc.html"`) is no longer doubled.
- SBOM/lock: a TwinCAT version without readable library references reports the PLC project without libraries instead of stopping.
- `ci --init` in a subfolder (e.g. next to the solution in `TwinCAT\`) writes the pipeline file into the Git repository
  root, where the workflow runs `TcAgent.exe ci`; `ci` also finds a single `.tcagent\pipeline.json` up to two levels below
  the current folder.
- "Solution not found" lists the `.sln` files that exist in that folder (folder `X_2`, file `X2.sln`).
- Runner: `setup-runner.ps1` starts the runner through `run-tcagent.ps1` with QuickEdit switched off - a click into the
  runner window no longer pauses a job (scheduled task, Startup fallback and `-Start`).
- `doctor` without `--solution`: TcUnit not found in the usual library folders is a hint (INFO), no longer a warning - on
  TwinCAT 4026 it was a false alarm (the `ci` template's first step reported "READY with 1 warning"); `--solution` checks
  it through TwinCAT and still warns when it is really missing.

## [0.23.1] – 2026-10-14

### Added
- **Build server / runner** – `TcAgent.exe doctor [--solution <sln>]` checks whether a machine and user can run TcAgent
  pipelines (desktop session instead of a service, Visual Studio / XAE Shell, TwinCAT XAE, interop, runtime via ADS, TcUnit,
  git; with `--solution` an end-to-end open of the solution) and says what to fix; `TcAgent.exe install --path <folder>`
  copies TcAgent with its interop to a fixed path; `setup-runner.ps1` sets up a GitHub Actions self-hosted runner for
  TwinCAT (install, doctor, download + registration with label `twincat`, `.env` for the jobs, start at logon instead of a
  service). The pipeline templates start with `doctor`.
- CLI (all commands with `--solution`, and `doctor`): dialogs of the hidden IDE are now watched already while the solution
  loads - reported with their text and closed (Cancel) - and after a load timeout the hidden IDE started by the command is
  ended instead of being left running. `doctor` also looks for TcUnit and licenses in the TwinCAT 4026 folders
  (`%ProgramData%\Beckhoff\TwinCAT\3.1`).
- **User guide** – `docs/USER_GUIDE.md`: every feature explained by task, with example prompts, what the agent does,
  options, limits and what needs your confirmation; CI pipeline, guardrails, configuration reference and FAQ; screenshots
  of the program documentation and animations of linking and risk rules from the test project.
- README: overview graphic of the files on company, personal and project level (rules, risk rules, lessons, documentation
  sources, manual templates, program memory, feedback); architecture graphic updated.
- **SIL / HIL test runs** – `TcAgent.exe sil` runs TcUnit on the runtime of the build PC (Run-mode check, PLC login/start
  fallback, optional Scope recording, clean-up that always runs: runtime to Config mode, target, I/O and autostart
  restored); `TcAgent.exe hil` does the same on a remote test PLC, only with explicit allowance (`TCAGENT_ALLOW_TARGETS`
  or `--allow`), with ADS route check and broadcast-search diagnostics. Library and its tests as two PLC projects in one
  solution: docs and ready-made pipelines (`docs/pipeline/library-*.yml`).
- **Risk rules** – `risk-rules.md` files configure the risk analysis like the coding rules (company `TCAGENT_RISK_RULES`, personal
  `%LOCALAPPDATA%\TcAgent\risk-rules.md`, project `<solution>\.tcagent\risk-rules.md`; later wins): switch off built-in rules or change
  their severity and thresholds, own text rules (`find`/`require` regex with `unless` (checked on the whole statement), `kinds`, `objects`, `in`, `comments`), and checks
  the agent verifies by reading the code. New tool `tc_risk_rules` (`show`, `test` on the project without saving, `add`, `builtin`,
  `check`); template `docs/risk-rules.example.md`; used by `tc_doc action=risks`, the HTML page and `TcAgent.exe doc --risks`.
- **Risk analysis** – `tc_doc action=risks`: static analysis of the ST code with 13 documented rules (division without
  zero check, unguarded array index and pointer dereference, loops without exit, globals written in several tasks, timers
  in methods, CASE without ELSE …); "Risks" section in the HTML page, counts in the outline; `TcAgent.exe doc --risks
  [--fail-on high|medium|low]`.
- `tc_doc`: tasks from the PLC task references with cycle time and priority; finding "PLC project has no task reference".
- **TwinSAFE, read only** – `tc_safety`: safety projects, groups, alias devices, connections (FSoE address, watchdog),
  safety parameters, CRCs and safety terminals. Writing TwinSAFE configuration is intentionally not supported; all write
  tools refuse the TwinSAFE subtree.
- **Open in editor** – `tc_editor_open` opens a PLC object in the IDE editor at a declaration/implementation line;
  `tc_goto_definition open=true` jumps there like F12.
- `tc_sfc action=renumber` (systematic step names, marked steps, jump targets, step references and embedded actions
  renamed), `action=comments` (step comments following the coding guidelines), `action=flags` (SFCInit, SFCReset …,
  always declared); new steps get "Duplicate on copy".
- `tc_link`: a PLC struct/array is linked to a PDO group in one step, element by element (`dryRun` lists the pairs).
- `tc_motion action=link`: links an NC axis to its drive, with read-back check.
- `tc_feedback`: stable ids, status, machine; shared team folder (`TCAGENT_FEEDBACK`); `action=list|summary|resolve`;
  `TcAgent.exe feedback --open --markdown out.md`.
- `tc_policy action=audit_check`: changing calls from the daily log that are missing in the audit log, with the likely reason.

### Changed
- TcAgent Chat: shows the TcAgent version at the top right - in orange "server x ≠ extension y" when the chat still starts an
  older TcAgent.exe; the backend chosen last (Claude, Copilot, Gemini, Codex) is selected again on the next start.
- TwinCAT XAE Shell: the bridge takes the server (`TcAgent.exe`) from the VSIX of the same version installed in Visual Studio
  2022 and registers it - before, the shell's chat kept running the old server until Visual Studio 2022 was started.
- Uniform file names on every level (company, personal, project): `<topic>.md` plus an optional folder `<topic>\` for more
  files – `coding-rules\` (formerly `rules\`, still read), `risk-rules\` now also personal, documents for `tc_docs` in
  `knowledge\` (formerly `docs\`, still read).
- VSIX: a rebuild with the same version number is copied too (all files compared, not only the size of `TcAgent.exe`).
- After a deliberate IDE restart (IDE already running for a while) TcAgent reconnects on the next call.
- `tc_editor_open`: search tolerant to equal node names and lazily loaded nodes; falls back to opening the object's file;
  the error names the Solution Explorer nodes that were found. The cursor is set in the TwinCAT text editor itself;
  actions and transitions (no declaration part) get the cursor at their implementation line.
- Agent guide (SKILL.md, agents/TCAGENT_GUIDE.md): new section "Coding rules" - sources and precedence, why project
  rules live in the solution, applying and adding rules, difference to the guide and other knowledge sources; I/O linking
  order with task reference and the EtherCAT sync dialog; VS message boxes where only the title is visible.
- `tc_refactor apply`: when the AI client could not show the question (e.g. Claude Code as backend of the TcAgent Chat, which
  answers at once) and no IDE dialog was reachable, the change was reported as "cancelled by the user". Now only a real
  answer counts; otherwise nothing is applied and the result says that the confirmation could not be shown and why
  (e.g. TcAgentBridge not installed in the TwinCAT XAE Shell). Runtime confirmations: the same case is reported as
  "could not be shown" instead of "rejected by the user" (the action is still not executed).
- Program documentation: transition conditions with comparisons (`_pos >= _target`) broke the step chain diagram
  (Mermaid read the HTML-escaped `>` as a statement end and drew stray states); conditions now use `≥ ≤ ≠ ＞ ＜`.
- `tc_plc_search` with `path` = one object (e.g. a FB) also searches that object itself, not only its methods/actions.
- `tc_build`: the INFO messages "device … already exists in file …" (duplicate ESI device descriptions of the installation,
  100+ per build) are summed up in one line.
- `tc_refactor apply` runs as a job: after `waitSeconds` (default 45) it returns "still waiting – k of n done" with a job id,
  `action=result` returns the report - for AI clients that reach the PC through a bridge with a call timeout.
- `tc_realtime show`: available cores, cores left to Windows and the other real-time settings.
- `tc_editor_context`: the tree path comes from the active document's file (no mix-up of same-named methods); a selection
  ending at column 1 of the next line counts as whole lines. `tc_goto_definition` resolves library types at project level
  also while the chat window has the focus.
- HMI tools: `reload=false`; memory check also before the reload; a lost IDE during unload/reload gives a clear message.
- Audit, log and feedback files are appended with shared access and retries (several TcAgent processes); audit entries
  include pid, client and the action-based class; `tc_lessons` add/remove counts as a project change.

## [0.20.4] – 2026-10-13

### Added
- `tc_task action=assign`: PLC task reference and program call (process image) - feedback from agents.
- `tc_delete` writes a backup before deleting (PLCopen XML / ProduceXml in `<solution>\.tcagent\backup\delete`).
- `tc_sfc`: `EMBEDDED <action>` and `COMMENT <text>` lines under steps; embedded actions follow a renamed step.
- **User manual** – `tc_userdoc`: manual of FBs, functions, interfaces and the structs/enums they use, in the style and
  format of example documents you provide (Markdown, AsciiDoc or HTML); missing comments are explained from the code.
- **Refactoring** – `tc_refactor`: meaningful names and comments for the marked range or the clicked method, FB, function,
  struct or enum; every change is confirmed (Apply / Apply all / Reject / Cancel); renames update all usages (cross
  references) and warn about I/O links, persistent data and HMI bindings.
- **Program documentation**: short description for every FB, method, property and function (`tc_doc action=pending` /
  `save`), inheritance hierarchy (diagram and tree, library base classes included), descriptions in the call hierarchy.
- **Lessons learned** – `tc_lessons`: the agent saves hard-won solutions (what the problem was, why, how it was solved,
  what did not work) in a project, personal or team file and searches them; matching lessons are appended automatically
  when a tool fails or a build reports errors, and the agent is reminded to save one after repeated failed attempts.
- **Program documentation** – `tc_doc` explains a PLC project: call hierarchy (task -> program -> FBs, methods,
  functions), call graph, class diagram, step chains (SFC and CASE state machines), description per object, findings
  (unused POUs, very long POUs, global coupling) – as text for the agent and as one HTML page. The agent's explanations
  are kept as project memory (`.tcagent/doc-summaries.json`); pipeline command `TcAgent.exe doc`.
- **SFC step chains** – `tc_sfc` reads a sequential function chart as text (steps, actions, transitions, alternative and
  parallel branches, jumps) and writes it back from text (through PLCopen XML, in the format TwinCAT's import accepts;
  checks that step names do not collide with variables; keeps embedded step actions; accepts alternative branches that
  end with a transition; restores the previous version if the import fails).
- **TwinCAT Package Manager** – `tc_packages` (installed, available, versions, outdated, details, feeds, settings) and
  `tc_packages_change` (install, upgrade, uninstall, repair, feeds; confirmed by the user, runs elevated).
- **Real-time cores** – `tc_realtime` shows and sets cores for TwinCAT, isolated cores, real-time cores, base time, load
  limit; `tc_task cores=...` assigns a task to a core.
- **CoE startup list** – `tc_coe` lists, adds and removes startup parameters of EtherCAT devices.
- `tc_goto_definition` also works without an open editor (POUs, DUTs, GVLs and their members via the project tree).
- Log file `%LOCALAPPDATA%\TcAgent\logs\tcagent-<date>.log` (all TcAgent processes, every tool call with duration) -
  to trace problems afterwards, e.g. after an IDE crash.

### Changed
- `tc_doc` HTML: diagrams can be zoomed (buttons, Ctrl+mouse wheel, double click), moved by dragging and shown full screen;
  FB instances that are not called directly (e.g. TcUnit suites) appear in the call hierarchy.
- `tc_check` lists compiler messages only; messages without source position (imports, device descriptions) are shown
  separately and do not count, INFO lines are left out.
- Read-only actions of changing tools (`action=list/show/info/read`, e.g. `tc_task list`, `tc_scope list`, `tc_coe list`)
  count as reading: no confirmation, allowed in the `ask`/`propose` modes, not in the audit log.
- `install-xaeshell.ps1` also installs into the 64-bit XAE Shell (VS 2022 base).

### Fixed
- `tc_plc_read` shows SFC POUs as chain text instead of the internal editor XML (tens of thousands of characters);
  `tc_plc_write` refuses text for graphical bodies.
- `tc_delete` backups go to `<solution>\.tcagent\backup\delete` (git-ignored) and restore into the original folder;
  `tc_import` copies files from a redirected `%LOCALAPPDATA%` to the temp folder so that the IDE can open them.
- `tc_refactor` follows the coding guidelines: they are part of `analyze`, `apply` is held back until they were read, and
  variable comments go as `///` lines above the variable when the guidelines say so (`style=above|trailing` per change).
- `tc_delete` backup: PLCopen export through the temp folder (the IDE did not see the new backup folder), otherwise
  declaration and code as text - the ProduceXml fallback contains no code.
- Data loss (agent feedback): `tc_sfc write` with renamed steps detached their embedded actions, `read` showed graphical
  actions as empty, and the agent then deleted them. Now the write is refused when embedded actions would lose their step,
  graphical actions are labelled, and `tc_delete` keeps a backup.
- Installing an update removed the previous version's folder although a TcAgent Chat process still ran from it - every tool
  of that process then failed with an empty `Error:`. Folders in use are kept; errors are never empty and name the cause.
- `tc_refactor` rename: transition conditions and embedded code of SFC charts are renamed too (chart rewritten via `tc_sfc write`).
- `tc_check` no longer counts the build log of HMI projects (nuget restore, virtual mappings ...) as warnings.
- TcAgent's own confirmation dialogs (refactoring choice) were treated as blocking IDE dialogs - the call aborted early.
- SFC bodies (ImplementationText returns the editor XML) are recognized as SFC again instead of shown as code.
- `tc_refactor`: descriptions of actions/transitions (no declaration part) go as `///` block on top of their code;
  new trailing comments are aligned with the neighbouring comments.
- TwinCAT XAE Shell (32-bit): before a project is unloaded and reloaded for a Scope/HMI change, TcAgent checks the shell's
  memory and refuses the step when it is close to the 32-bit limit - reloading then crashed the shell (OutOfMemoryException).

## [0.18.0] – 2026-10-12

### Added

- **CI pipeline mode** – `TcAgent.exe check | build | test | analyze | library | archive | scope` without an AI:
  exit codes (0 OK, 1 failed, 2 usage, 3 infrastructure), JUnit XML, annotations for GitHub Actions and Azure DevOps,
  TcUnit results in chronological order, SARIF for static analysis. Ready-made definitions for GitHub Actions,
  Azure DevOps, Jenkins and GitLab in `docs/pipeline/` ([docs/PIPELINE.md](docs/PIPELINE.md)).
- **IDE dialog guard** – modal dialogs of the IDE (fatal error of the target, license, save prompts) are detected;
  tools report the dialog text instead of hanging, the pipeline closes them (cancel only). New tool `tc_dialogs`.
- **Confirmations** (`TCAGENT_CONFIRM`) – runtime actions (activate, PLC start/stop, ADS write, runtime mode, routes)
  are confirmed by the user: Yes/No dialog in Visual Studio for the TcAgent Chat, MCP elicitation in other clients.
  A missing answer counts as "no".
- **Instance selection** – with several open TwinCAT solutions the client shows a selection list (MCP elicitation);
  the TcAgent Chat always works with its own IDE.
- **I/O scan** – `tc_runtime_mode` (config/run), `tc_io_scan` (adapters and EtherCAT masters, read-only),
  `tc_io_scan_add` (create the device or assign the adapter).
- **Motion, first step** – `tc_motion`, `tc_motion_add`: NC tasks and axes.
- **More of the Automation Interface** – `tc_new_solution`, `tc_plc_project_add`, `tc_export`/`tc_import`
  (PLCopen XML, XTI), `tc_library` (references, placeholders, repositories, install), `tc_library_save`,
  `tc_static_analysis` (TE1200, SARIF), `tc_mapping_export`/`tc_mapping_import`, `tc_archive`,
  `tc_twincat_version`, `tc_platform`, `tc_variant`, `tc_route_search`, `tc_route_add`, `tc_tccom`.
- **TwinCAT Scope** (TE130x) – `tc_scope_new`, `tc_scope`: list, `add_config` (configuration for an empty
  measurement project), `add_chart`, `add_axis`, `add_channel` (type read via ADS), `remove_channel`,
  `record_start`/`record_stop`, export to CSV, SVDX, BIN, TDMS, DAT; also as pipeline command `scope`.
  Unsaved recordings are backed up before a configuration change.
- **TwinCAT HMI** (TE2000), file based – `tc_hmi` (info, read, controls, build), `tc_hmi_page` (views and contents),
  `tc_hmi_control` (add/update/remove controls, bindings, button actions), `tc_hmi_symbol` (map PLC variables,
  ADS runtimes).
- **TcAgent Chat, new look** – your prompts right, the agent's answers left in bubbles, Markdown (headings, lists,
  tables, code blocks, links), tool calls as compact lines, Enter sends / Shift+Enter new line, prompt history with
  ↑/↓ (kept across sessions), short editor context in the prompt bubble.
- **Documents in the chat** – paste (Ctrl+V), drop or attach (+) files, screenshots and long texts; text files and
  Word documents go into the prompt, PDFs and images are read by the agent from the attachments folder.
- **TwinCAT XAE Shell** – chat window and inline question also in the XAE Shell: `vsbridge\install-xaeshell.ps1`.
- `CHANGELOG.md`.

### Changed

- Scope and HMI changes are written while the project is unloaded in the IDE and reloaded afterwards (the IDE would
  otherwise overwrite them); open editors of the project are saved first, BOM and formatting of the files are kept,
  backups go to `%LOCALAPPDATA%\TcAgent\backup\`.
- All messages, UI texts and comments in English.
- `tc_static_analysis` shows errors and warnings only.
- `tc_hmi info` and `tc_hmi_symbol list` show mapped PLC symbols only (server functions hidden).
- 73 tools (was 46).

### Fixed

- TcCOM module list (COM collection enumeration).
- Project unload/reload when another editor (e.g. Scope, HMI designer) has the focus.
- HMI control package found in `<solution>\Packages` (from the project's `tsconfig.json`).
- Clear message when the setup cannot replace `TcAgent.exe` because an AI client still uses it.
- No automatic reconnect within 30 s after the IDE crashed or was closed - queued changes no longer continue in a freshly
  restarted IDE.

## [0.13.0] – 2026-10-11

First public version: MCP server for Visual Studio 2022 / TwinCAT XAE with PLC code (read, write, create, implement
interfaces), navigation (go to definition, references, search), library signatures (also compiled libraries), check,
build, TcUnit results, I/O and tasks, runtime control via ADS with guardrails (allowed targets, modes, audit log),
coding rules, documentation sources, agent feedback, the TcAgent Chat window and the inline question (Ctrl+Shift+Q),
one-click VSIX installation with client setup for Claude, GitHub Copilot, Gemini and Codex.

[Unreleased]: https://github.com/ThorstenBrach/TcAgent/compare/v0.66.0...HEAD
[0.66.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.65.0...v0.66.0
[0.65.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.64.0...v0.65.0
[0.64.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.63.0...v0.64.0
[0.63.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.62.0...v0.63.0
[0.62.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.61.0...v0.62.0
[0.61.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.60.0...v0.61.0
[0.60.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.59.0...v0.60.0
[0.59.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.58.0...v0.59.0
[0.58.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.57.0...v0.58.0
[0.57.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.56.0...v0.57.0
[0.56.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.55.0...v0.56.0
[0.55.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.54.0...v0.55.0
[0.54.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.53.0...v0.54.0
[0.53.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.52.0...v0.53.0
[0.52.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.51.0...v0.52.0
[0.51.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.50.0...v0.51.0
[0.50.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.48.2...v0.50.0
[0.48.2]: https://github.com/ThorstenBrach/TcAgent/compare/v0.48.1...v0.48.2
[0.48.1]: https://github.com/ThorstenBrach/TcAgent/compare/v0.28.5...v0.48.1
[0.28.5]: https://github.com/ThorstenBrach/TcAgent/compare/v0.28.3...v0.28.5
[0.28.3]: https://github.com/ThorstenBrach/TcAgent/compare/v0.27.0...v0.28.3
[0.27.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.26.2...v0.27.0
[0.26.2]: https://github.com/ThorstenBrach/TcAgent/compare/v0.24.3...v0.26.2
[0.24.3]: https://github.com/ThorstenBrach/TcAgent/compare/v0.23.1...v0.24.3
[0.23.1]: https://github.com/ThorstenBrach/TcAgent/compare/v0.20.4...v0.23.1
[0.20.4]: https://github.com/ThorstenBrach/TcAgent/compare/v0.18.0...v0.20.4
[0.18.0]: https://github.com/ThorstenBrach/TcAgent/compare/v0.13.0...v0.18.0
[0.13.0]: https://github.com/ThorstenBrach/TcAgent/releases/tag/v0.13.0
