# TcAgent user guide

TcAgent lets an AI agent (Claude, GitHub Copilot, Gemini or ChatGPT/Codex) work **inside your running TwinCAT 3 IDE**.
You type what you want in plain language. The agent calls TcAgent's tools to read and write PLC code, check and build,
navigate, look up library APIs, configure I/O and tasks, and control the runtime.

This guide is written for PLC programmers and automation engineers. It explains, task by task, **what you can ask
for, how to ask, what the agent does, and where the limits and safeguards are**. For the exact parameters of every
tool see the [tool reference](TOOLS.md). Tool names appear in `backticks` throughout so you can look them up there.

There are four ways to use TcAgent:

| Way | Where | Good for |
|---|---|---|
| **TcAgent Chat** and the **inline question** (Ctrl+Shift+Q) | A tool window inside Visual Studio / TwinCAT XAE, provided by the VS extension TcAgentBridge | Everyday work in the code. The agent sees your editor context automatically. |
| **Any MCP client** | Claude Desktop, Claude Code, GitHub Copilot (agent mode in Visual Studio 17.14+ or the CLI), Gemini CLI, Codex CLI | The same tools from the client you already use. |
| **Command line (CLI)** | `TcAgent.exe check`, `test`, `sil`, `hil` and others on a build server | CI pipelines without an AI: exit codes, JUnit XML, annotations. |
| **Web Advisor** (experimental) | A read-only page in the browser or inside an HMI page | The operator or service technician at the running machine, see [Web Advisor](#web-advisor-a-page-for-the-operator). |

<p><a href="img/tcagent-demo.mp4"><img src="img/tcagent-demo.gif" width="760" alt="Real screen recording: one prompt in the TcAgent Chat, from the plan to a function block, a build with 0 errors and 5 passed TcUnit tests"></a><br><sub>Click for the full video (60 s): a real screen recording in Visual Studio 2022 with TcAgent 0.58, waiting time sped up.</sub></p>

Installation is covered in [INSTALLATION.md](INSTALLATION.md). This guide starts once TcAgent is installed and at
least one AI client is signed in.

---

## Contents

- [Getting started](#getting-started): [the VS extension](#what-the-vs-extension-tcagentbridge-adds), [Usage and cost](#usage-and-cost)
- [Voice input (dictation)](#voice-input-dictation)
- [Inline completion (AI suggestions in the ST editor)](#inline-completion-ai-suggestions-in-the-st-editor)
- [The knowledge window](#the-knowledge-window)
- [Understanding code](#understanding-code)
- [Writing and changing code](#writing-and-changing-code)
- [Plain-text ST files](#plain-text-st-files)
- [Formatting ST code](#formatting-st-code)
- [Coding rules](#coding-rules)
- [Library APIs](#library-apis)
- [SFC step chains](#sfc-step-chains)
- [Refactoring names and comments](#refactoring-names-and-comments)
- [Reviewing agent changes](#reviewing-agent-changes)
- [Tests with TcUnit](#tests-with-tcunit)
- [Program documentation](#program-documentation)
- [Risk analysis and your own risk rules](#risk-analysis-and-your-own-risk-rules)
- [User manuals](#user-manuals)
- [I/O and EtherCAT](#io-and-ethercat)
- [Tasks, real-time cores, boot project and licenses](#tasks-real-time-cores-boot-project-and-licenses)
- [Motion](#motion)
- [Scope](#scope)
- [HMI](#hmi)
- [TwinSAFE (read only)](#twinsafe-read-only)
- [Runtime: activate, online, ADS](#runtime-activate-online-ads)
- [Projects, files, libraries and packages](#projects-files-libraries-and-packages)
- [Network: routes and TcCOM](#network-routes-and-tccom)
- [Knowledge: documentation and lessons learned](#knowledge-documentation-and-lessons-learned)
- [IDE dialogs](#ide-dialogs)
- [Feedback and audit](#feedback-and-audit)
- [Advisor: findings that change nothing](#advisor-findings-that-change-nothing)
- [Web Advisor: a page for the operator](#web-advisor-a-page-for-the-operator)
- [CI pipeline](#ci-pipeline)
- [Safety and guardrails](#safety-and-guardrails)
- [Configuration reference](#configuration-reference)
- [Tips, troubleshooting and FAQ](#tips-troubleshooting-and-faq)
- [Tool index](#tool-index)

---

## Getting started

### Your first prompts

Open Visual Studio 2022 (or the TwinCAT XAE Shell) with your TwinCAT solution and wait until the PLC project has
loaded. Then try one of these, in the TcAgent Chat or in your MCP client:

- *"Connect to TwinCAT and show me the PLC project tree."*
- *"Connect to TwinCAT, show me the PLC project tree and build the project."*
- *"Which libraries does the PLC project reference, and in which versions?"*
- With the VS extension: open a method, click into a variable name and ask *"Where is this declared and where is it written?"*

The agent connects on the first tool call, lists the tree with `tc_tree` (`TIPC` = PLC, `TIID` = I/O, `TIRT` = tasks,
`TISC` = TwinSAFE if present) and answers. You do not have to name tools – describe the task.

### Connecting to the right solution

Normally you do not need to do anything:

- The **TcAgent Chat** always works with the IDE it runs in.
- If exactly one Visual Studio / XAE Shell instance has a solution open, the agent connects to it automatically.
- With **several** open TwinCAT solutions, the client shows a selection list (if it supports MCP elicitation);
  otherwise the agent shows you the list and asks which one. It never guesses.
- After an IDE restart, TcAgent reconnects to the same solution on the next call.

Related tools and prompts:

| You ask | The agent uses |
|---|---|
| *"Which TwinCAT solutions are open?"* | `tc_instances` |
| *"Connect to the solution MyMachine."* | `tc_attach solution=MyMachine` (or `pid=...`) |
| *"Open C:\Projects\MyMachine\MyMachine.sln."* | `tc_open` (starts Visual Studio or the XAE Shell) |
| *"Which solution and target are you connected to?"* | `tc_status` (connection, solution, active PLC project, target AmsNetId) |
| *"Which TcAgent version is running?"* | `tc_version` |

If you always want to pin one instance, set `TCAGENT_SOLUTION` (part of the solution path) in the client's MCP
configuration – see [Configuration reference](#configuration-reference).

### What the VS extension (TcAgentBridge) adds

TcAgent drives the IDE from outside through the TwinCAT Automation Interface. Code, build, tests, I/O and runtime all
work without the extension. The extension runs **inside** the IDE process and adds what is not reachable from outside:

- **TcAgent Chat** – a tool window with backend selection (Claude Code, GitHub Copilot, Gemini CLI, Codex CLI), each with a
  dot for its state: ● ready (green), ◐ starting or working, ● error (red, the reason in the tooltip and the status line).
  An empty chat shows suggestions to click (they go into the input, edit them and press Enter).

  <img src="img/chat/start.png" width="420" alt="The TcAgent Chat with its starter prompts">

  Your prompts on the right,
  as speech bubbles from your picture (the Windows account picture, else your initials), the agent's answers and cards on
  the left as speech bubbles from the TcAgent figure (see *The TcAgent figure* below); answers have **Copy**; every tool call is one compact line – ◐ while it runs, then ✓ or ✗ with
  the first line of its result and the time; **details** lists its parameters one below the other, old and new text as a colored comparison,
  and the result laid out: labels and values, tree paths and files as links, code in color (copying gives the text as it was). A call that writes code
  (`tc_plc_write`, `tc_plc_create`) has **diff**: the saved object against what the agent writes, in the compare window.
  When only single passages change and the object has changes that are not saved yet, it compares just these passages.

  <img src="img/chat/tool-details.png" width="460" alt="Details of two tool calls: the tree path as links and the colored comparison of a write, the code of a read in color">

  Drag the splitter above the input to make the input taller or lower (the height is kept; a double-click gives the
  input its own height back); in a narrow window the row under the input wraps onto a second line.

  The input shows "Ask … about this solution", above it a chip with the editor context that goes with the question
  (📄 MAIN · line 12 – **×** sends the next question without it) and the attachments; below it the keys: Enter sends,
  Shift+Enter makes a new line, ↑/↓ brings back earlier prompts (kept across sessions), Esc stops the answer while the
  agent works (otherwise back to the editor). **New chat** (**+**) in the bar at the left edge starts a new conversation (the old one stays saved, see
  *Conversations beside the chat* below), **Stop** cancels the running answer (with Claude Code
  and the ACP backends the conversation goes on with the next question). The
  status line shows the state of the backend, while working "◐ Claude Code is working · 3 tool calls · 12 s · tc_check",
  afterwards "✓ Done in 14 s · 6 tool calls"; the three symbols at its right end open the **Keyboard shortcuts**, the **Knowledge** window and the **Settings**. The **⋯** menu is grouped: *Chat* (send editor context, check after changes, **Answer language**, **Sounds**, Settings, Shared folders,
  New chat, Copy conversation, **Usage and cost**, Earlier conversations, Delete chat history of this solution), *Actions* for the active editor (Format ST code, Condition at the cursor, Inline-Scope at the cursor,
  Rewrite condition), *Windows* (Tests, Knowledge, Web Advisor, Formatter settings), *Setup and help* (Set up clients, Copy diagnostics, **Logs**,
  Open user guide, Check for updates, About) and the version; every entry has an icon, the switches a check mark. The result of **Set up clients** is one line at the top ("TcAgent x is set up for n
  clients – restart the open ones") with **Details** (the files written, user folders as %LOCALAPPDATA% / %USERPROFILE%).
- **Conversations beside the chat** – the bar at the left edge lists the saved conversations of the solution, the last used first
  and grouped by Today, Yesterday, Last 7 days and Older; the one in the chat is marked with a bar at its left, and its name stands in the head of the chat, left of the client picker (a chat narrower than 380 pixels shows the picker only as its status dot; its tooltip names the client). Each has its name (or its first question),
  the time of its last use, a small ring with the fill of its context window (orange from 70 %, red from 90 %), and the tokens and cost of the whole conversation, as far as the backend reports them; the last line adds up the list.
  A click goes on with a conversation (not while the agent works), **New chat** starts a new one, and the search looks in names and questions. **Double-click**, **F2** or
  **⋯ > Rename** changes the name in its place (Enter keeps it, Esc does not, an empty name shows the first question again); **⋯ > Compact conversation** compacts the one in the chat,
  like a right-click on the ring (see *Tokens and context*; greyed with the reason where it is not possible); **⋯ > Read** shows one as plain text, **⋯ > Token details …** its tokens per question and **⋯ > Usage and cost …** the statistics filtered to it, also for a conversation that is not open; **⋯ > Open folder** its file in the Explorer; **⋯ > Delete …** or
  **Del** deletes the conversation after a question. The button in the head collapses the bar to a narrow strip with **Conversations**, **New chat**
  and **Search**; drag the edge of the open bar to change its width (double-click: its own width again). Both are kept (`"sidebar"`, `"sidebarWidth"` in `chat-backends.json`). A chat
  narrower than 560 pixels always shows the strip: there the bar opens over the chat and closes after a choice, with Esc or a click beside it.

  <img src="img/chat/conversations.png" width="400" alt="The saved conversations beside the chat: grouped by Today and Last 7 days, each with its name, time, context fill, tokens and cost">

  <img src="img/chat/conversation-menu.png" width="224" alt="The menu of a saved conversation: Rename, Read, Token details, Usage and cost, Compact conversation, Open folder, Delete">

- **The TcAgent figure** – every answer of the agent comes from the small figure on the left. While the agent works,
  small thought bubbles rise from its hat (an animation that stops when the answer is done). Rest the mouse on the
  figure:
  - **while the agent works**, a thought cloud shows the current data and updates every second: what it does now (the
    running tool call), the time, the tool calls and failures, backend, model and effort, the context fill and a running
    workflow;
  - **on the figure of a finished answer**, the cloud shows the history of that question: time, tool calls (failed ones
    counted), backend, model and effort, tokens, cache, cost, context fill at the end and the largest tool results. It is
    saved with the conversation, so an earlier conversation shown again has it too.
  - **when the mouse keeps coming back** (three tooltips within 10 seconds), the figure answers with the quip of the
    **Voice character** of the sounds in a cloud (at least 4 seconds; *Random* takes the quips of all characters in turn, in a new order each round); then it keeps quiet for a pause you set in the
    **Sound settings** (default 30 seconds, `0` = none; `"hoverQuipPauseSeconds"` in `chat-backends.json`).
    It is also spoken, with the sound mode **Always** only. After the sarcastic quip about the chat window it keeps its word: 💩💩💩
    in the input box, behind a question you are typing (nothing is sent by itself; Ctrl+Z takes it back).

  <img src="img/chat/figure-alone.png" width="46" alt="The TcAgent figure with thought bubbles while the agent works">&nbsp;&nbsp;
  <img src="img/chat/figure-think.png" width="350" alt="The thought cloud with the current data while the agent works">&nbsp;&nbsp;
  <img src="img/chat/figure-stats.png" width="390" alt="The cloud with the statistics of a finished answer">
- **Readable tree paths** – the chat shows TwinCAT tree paths as `PLC › Machine › POUs › ConveyorFB` instead of
  `TIPC^Machine^Machine Project^POUs^ConveyorFB` (the PLC project once, long paths shortened in the middle). On cards
  (for example the delete confirmation) and in the agent's answers the path is a breadcrumb: click a segment to show it in the Solution Explorer,
  Ctrl+click opens the object, `…` lists the hidden segments, the context menu and Ctrl+C copy the raw `^` path. Tools
  and their arguments keep the raw path. If the agent itself left out the middle of a path, the click looks the object up
  in the open solution. Settings › General › *Tree paths shown as*: `raw` brings back the `^` form.
  In the Solution Explorer, **Copy Path › Readable / Raw (^)** in the context menu copies the path of the selected nodes
  (PLC, I/O, Motion, tasks, TcCOM objects and C++). Below an I/O terminal or box, **Relative to terminal** copies the
  positions from the terminal on, counted from 0 among all siblings: `{0}^{0}^{2}` is the third element of the first variable
  of the first channel. The positions change with the PDO selection of the terminal.
- **To the beginning of a message** – a long answer, question or card has an arrow in its lower right corner. It scrolls to the
  beginning of exactly this message, whose frame lights up for a moment.
- **Action bar under each answer** – when an answer is finished, a small bar under it offers five line icons **👍 👎 ↻ ⧉ 🗑** (a rated thumb is shown
  filled; the bar is faint until the mouse is over it). The answers of a saved conversation have it too, with the rating you gave:
  - **👍** rates the answer good; a second click takes it back. **👎** opens a picker under the answer: reasons (wrong
    code, did not build, wrong / missing tool used, too slow, too many tokens, did not ask first, changed too much,
    misunderstood the task, other), an optional comment and **Let the agent propose a lesson**. Ratings are kept in the
    local feedback store (the file or team folder of `tc_feedback`, `TCAGENT_FEEDBACK`) with the metadata of the turn only
    (backend, model, effort, workflow and step, skills and lessons used, tool names and counts, time, tokens) – no question text, no code, nothing leaves
    the PC. A 👎 with reasons or a comment also creates a feedback entry (Knowledge > Feedback, `tc_feedback action=list`).
    The lesson is a follow-up question to the agent: it proposes one lesson and asks you on a card before it saves it.
    The **[Ratings](#ratings)** tab of the Knowledge window shows them; `TcAgent.exe stats` also counts them per workflow and tool.
  - **↻ Regenerate** sends the same question again (with its editor context and attachments); the old answer stays,
    dimmed. If the turn changed something (writing tool calls such as `tc_plc_write`, `tc_delete`, `ads_write`, file
    edits), it lists them and asks first – nothing is undone, the agent works on the current state. In a saved conversation
    only the text of the question is sent again; the bar says so.
  - **⧉ Copy** copies the answer without the tool lines (it was the *Copy* link in the answer's header).
  - **🗑 Delete** removes the question and its answer from the conversation and from its saved history, after a
    question. The agent's own session still knows them.

  <img src="img/chat/answer.png" width="470" alt="A conversation: its name in the head, the question on the right, the answer on the left with its tool calls, clickable paths and object names">

- **Elapsed time** – while the agent works, a strip under the conversation, on the left (the side of the agent), shows **⏱ 1:23**, the
  time since the question was sent, live, also while a card waits for you; afterwards it keeps the time of the last
  answer, dimmed. The status line and *Done in …* use the same `m:ss` format (from one hour `h:mm:ss`).
- **Open cards** – while a card waits for your answer (a confirmation, a question, a refactoring proposal, a permission),
  a bubble in the same strip under the conversation (never over a card) says *"2 cards waiting for you"* (with *"· thinking …"* while the agent
  still works), and the tab caption shows the number too: *TcAgent Chat (2)*. Rest the mouse on the bubble for the list
  (what each card asks and when it came); a click scrolls to the oldest open card and lets its frame light up. With no open card the bubble is gone. Only the cards of the TcAgent Chat count.
- **Answer language** – **⋯ > Answer language**: the language of Windows (the default), the language of the question, or one
  of the languages of your Windows user. It also holds for the prepared prompts, which are written in English. Code and
  identifiers stay as they are. **Knowledge files are always English**, whatever the answer language: lessons, skills,
  coding and risk rules, workflows, prompts, briefs, knowledge sources and feedback reports the agent writes are shared and
  merged by teams in several countries. When a text the agent saves does not look like English, TcAgent tells the agent to
  rewrite it (a hint only, nothing is blocked).

  <img src="img/chat/answer-language.png" width="264" alt="The choices of Answer language">
- **Voice input** – dictate into the input box with the microphone next to Send: offline with the built-in Whisper
  (the text appears while you speak), Windows voice typing (Win+H) or an external service. Off by default; see
  [Voice input (dictation)](#voice-input-dictation).
- **Inline completion** – while you type in an ST editor, a small local code model suggests how the line or block
  goes on; Tab takes it. Off by default; see
  [Inline completion (AI suggestions in the ST editor)](#inline-completion-ai-suggestions-in-the-st-editor).
- **Sounds** – when the agent waits for you, the chat plays a short chime and a spoken notice: *"The agent has a
  question."* (a question card, `tc_ask_user`, a manual step / OIL dialog) or *"The agent needs your confirmation."* (a
  permission card, a gate card such as activate or PLC start/stop, a refactoring proposal). After an agent turn of more
  than 60 seconds it says *"The agent has completed the task."* if the IDE is not in front. The speaker icon left of **⋯** shows the mode and
  changes it with a click (also **⋯ > Sounds**):
  - **Off** (crossed-out speaker) – never.
  - **Only when Visual Studio is not in focus** (speaker with one wave, the default) – only if the window in front
    belongs to another program; the same for the XAE Shell.
  - **Always** (speaker with three waves) – on every question and confirmation in the chat, also while you work in the IDE.

  <img src="img/chat/sounds-menu.png" width="300" alt="The Sounds menu of the chat: the three modes, the voice characters with Random and Custom, Play test sound and Sound settings">

  **⋯ > Sounds > Play test sound** plays the question notice whatever the mode. The mode is saved as `"soundMode"`
  (`off`, `unfocused`, `always`) in `chat-backends.json`. The voice follows the answer language (English and German ship);
  a language without its own files speaks English. The files are pre-rendered WAV files next to the extension (no
  text-to-speech at runtime, no network): `sounds\sounds.json` (event → file and text, characters), `sounds\chime.wav`
  and `sounds\<language>\<character>\*.wav`. The voices were generated with ElevenLabs under a paid subscription (details
  in `sounds\SOUNDS-LICENSE.md`).

  **Voice character** – **⋯ > Sounds > Character** picks how the agent speaks the three notices: **Normal** (the
  default, *"The agent has a question."*), **Serious** (*"I have a question about your current task."*), **Funny**
  (*"Umm... boss? Quick question for you."*) or **Sarcastic** (*"I hate to interrupt you doing absolutely nothing... but
  I have a question."*). The tooltip of the speaker icon names the character, and **Play test sound** plays the question
  notice of the chosen character. The choice is saved as `"voiceCharacter"` (`normal`, `serious`, `funny`, `sarcastic`, `random`, `custom`)
  in `chat-backends.json`. It is the first step of a configurable agent character; later character presets may map onto
  these voices. **Custom** is your own profile: a character per notice, e.g. the question funny, the confirmation serious
  and done sarcastic; saved as `"voiceCharacter": "custom"` and `"voiceCustom": { "question": "funny", "confirmation":
  "serious", "done": "sarcastic" }` (a notice without a choice speaks normal). **Random** speaks every notice in the
  voice of a character picked at random (Normal, Serious, Funny or Sarcastic – each character once per round in a shuffled order, never the same one twice in a row, with the usual
  language fallback of that character); saved as `"voiceCharacter": "random"`. In **Sound settings** its row in the grid
  plays a random line.

  **Taskbar flash** – a question or confirmation card (also a manual step) flashes the Visual Studio window and its
  taskbar button while the IDE is not in front, until you activate it or the card is answered; silent, so it also works
  with the sounds off. On by default; **Sound settings** has the check box *"Flash the taskbar button when a card waits
  for an answer …"*. Saved as `"flashMode"` (`unfocused`, `off`) in `chat-backends.json`.

  **Pause between equal notices** – when several cards of the same kind come one after the other, only the first one
  sounds; the same kind (question, confirmation or done) sounds again once the pause has passed since its last sound. The
  cards themselves always appear. Default 10 seconds, `0` = every card sounds; saved as `"soundCooldownSeconds"` in
  `chat-backends.json`. A notice left out this way is written to the bridge log.

  **Sound settings** – **⋯ > Sounds > Sound settings …** or a right click on the speaker icon opens the TcAgent settings
  window on its page **Sounds** (saved with the window's **Save**), with everything in one place: the mode, the pause between equal notices and the one between hover quips, the character and the three choices of **Custom**, the voice language,
  and a grid to listen to every notice: a row per character (and Custom), a column per notice (question, confirmation,
  done), a ▶ button with the line in each cell. **Play all** plays all of them one after the other (click again to stop).
  **Save** of the window saves, **Discard** changes nothing.

  <img src="img/chat/sound-settings.png" width="820" alt="Settings page Sounds: language, mode, taskbar flash, the two pauses, the character and the start of the listen grid; work sound and agent quips follow below">

  **Language of the page and the voice** – at the top, *Sprache / Language* picks the language with the same choices
  as **⋯ > Answer language** (language of Windows, language of the question, the installed languages). The dialog
  follows it at once: its texts (German for German, English for every other language), the lines in the grid, the
  tooltips, the quips and the previews; the Custom row shows *"<character>: <line>"* in that language too
  (e.g. *"Lustig: Ähm... Chef? Ich hätte da mal eine Frage."*). OK saves it as the general `"answerLanguage"` in
  `chat-backends.json` – the same setting as **⋯ > Answer language**, so the agent also answers in it. The **⋯ > Sounds**
  menu, the tooltip of the speaker icon, **Play test sound** and the bridge log use the voice language as well.

  The section **Agent quips** (*coming soon*) lists the 15 quips of the sound pack,
  each with its text in the voice language, so you can listen to them; the agent does not say them yet, so their check
  box cannot be switched on. Without quip files it shows *"No quips installed yet."*

  **Work sound** – in the same dialog, *"Play a typing sound when the agent calls tools"* (off by default) plays a
  short, quiet keyboard sound that follows the agent's tool calls, with one interval (*at most every* … *seconds* /
  *minutes*, default 10 seconds) for two rules: a tool call that starts types only if the last typing is one interval
  ago, so a quick series of read calls types once; and a single call that still runs after one interval (build,
  activation, test run) types again, every interval, as a sign of life. `0` types on every tool call and never repeats.
  The interval is a whole number from 0 seconds to 60 minutes. It follows the mode (off / not in focus / always), is
  silent while a card or a manual step waits for you (a call that waited counts again from your answer) and after the
  turn, and a notice always comes first: a notice stops the typing, and a typing while another sound plays is left out.
  ▶ plays it. Saved as `"workSound"` and `"workSoundIntervalSeconds"` in `chat-backends.json`; an older
  `"workSoundIntervalMinutes"` is taken over (minutes × 60) and replaced on the next save.

  **Suggest a sound …** (bottom of the dialog) opens a new issue on GitHub in the browser with the fields of a sound
  wish – what kind (voice line, effect or character), when it should play, example wording and language. You check the
  text there and send it yourself; TcAgent sends nothing.
  **Adding a language or a character:** the notices of a character live in a sub-folder of the language,
  `sounds\<language>\<character>\question.wav`, `confirmation.wav`, `done.wav` (WAV, PCM 16 bit, mono; in the source
  `vsbridge\sounds\`); the characters, their labels and texts are listed under `"characters"` in `sounds.json`
  (`"defaultCharacter"` is the default); a line is either the English text (`"question": "..."`) or
  `"question": { "text": "...", "texts": { "de": "..." } }`, and `"labels": { "de": "Lustig" }` names the character in
  another language. A line without a text in the voice language shows the English one. A notice is looked up in this order: `<language>\<character>\` →
  `en\<character>\` → `<language>\normal\` → `en\normal\` – so a missing file plays in English or in the normal voice.
  Record the source and licence of new files in `sounds\SOUNDS-LICENSE.md` – the licence must allow redistribution in a
  commercial product. Each new folder needs a row there, e.g. `de/*/*.wav` or `en/funny/*.wav`: `*` stays inside one
  folder, so `en/*.wav` does not cover `en/funny/`. Quips (`sounds\<language>\quip-<key>.wav`, independent of the character) are
  listed under `"quips"` in `sounds.json` with the English `"text"` and other languages in `"texts"`
  (`{ "de": "..." }`). Effects are independent of the language: `sounds\effects\*.wav`, listed under `"effects"`
  (`"typing": { "file": "effects/work-typing.wav" }`), with a row `effects/*.wav` in `SOUNDS-LICENSE.md`.

- **Chat history** – the chat keeps every conversation per solution on this PC, never in the project or in Git:
  `%LOCALAPPDATA%\TcAgent\chats\<solution>-<hash>\`, one file per conversation with the questions, the answers, one line per
  tool call (name, ✓/✗, first line of the result), the task list of the agent, your answers to its question cards, a stop
  and the id of the agent's own session. Attachments are kept by name only. When you open the solution again, the chat shows the last conversation (its last 10 questions) and a line such as
  "Last conversation in this project: 11.11. 17:42, 6 questions, 2 open tasks". Within 8 hours the next question simply
  continues it; after that, or after **New chat**, a new conversation begins. Either way the first question to the agent
  gets a short summary of the last conversation (questions, last answer, open tasks, whether it was stopped), so you can
  ask *"Where did we stop?"* or *"Finish the open tasks"*. When a conversation goes on with the same backend, the agent
  continues its **own session** instead of a summary (Claude Code `--resume`, ACP `session/load` where the agent offers
  it; the chat says "↻ Continues the agent's session"); if that session is gone, the summary is used. The agent reads
  more with `tc_chat_history` (read, list, search) – with every AI client. **⋯ > Earlier conversations …** lists the
  saved conversations of the solution: **Read** shows one as text, **Continue** takes it up again (with the agent's own
  session if it is still there), **Rename** (F2) gives it a name of your own in place of the first question (Enter keeps it, Esc
  does not, an empty name shows the first question again; `tc_chat_history` lists and finds the name, too), **Delete …** (Del) removes one, **Open folder** shows the folder of the saved conversations in the Explorer with the selected file marked (without a selection the folder). A right-click on a
  conversation offers the same. At the right end of each entry stand the tokens (input, cache and output together; the tooltip has them one by one) and the cost of the
  whole conversation, as far as the backend reports them; questions you deleted in the chat are not in the sum. Kept: 90 days and the last 50 conversations per solution.
  **⋯ > Delete chat history of this solution** removes them; `"saveHistory": false` in `chat-backends.json` switches the
  history off.

- **Shared folders** – **Attach … > Share a folder**, drop a folder on the input, or **⋯ > Shared folders**: the agent reads the folder
  without asking; changing a file there still asks you. A question decides, also for attached files: **only this chat**, or
  **keep in the knowledge** for this solution or all your solutions (a file as a copy). Kept folders are also found through the
  Reference sources (`tc_docs`), with every AI client. Claude Code uses a change at once, GitHub Copilot with the next New chat.
  The list goes with Backup and Restore, the content of the folders does not. A whole drive, your user profile and system
  folders are refused: what the agent reads goes to your AI provider, and they hold keys and passwords.

  <img src="img/chat/share-question.png" width="400" alt="The question when sharing: only this chat, or kept in the knowledge">

- **New versions** – once a day, after the IDE has loaded, a line above the conversation says when a newer TcAgent is out, and ⋯ gets a
  blue dot. **What's new …** shows the release notes down to your version: **Download and install …** fetches the package, checks it against
  `SHA256SUMS.txt` (the `.vsix` in Visual Studio, `TcAgent-XaeShell-<version>.zip` in the XAE Shell) and then asks
  once and does the rest: the IDE closes (it asks to save open changes), the package is installed (VSIX installer; in the XAE
  Shell `install-xaeshell.ps1`, which asks for administrator rights and shows its result) and the IDE starts again with the same
  solution. Yes, a restart is needed - the extension is loaded by the running IDE; restart the AI clients you use as well, so
  they start the new `TcAgent.exe`. When the quiet installation in Visual Studio fails, the installer opens its window and names what
  blocks it, e.g. a program of Visual Studio that still runs. The log: `%LOCALAPPDATA%\TcAgent\updates\install-update.log`. **Skip this version** ends the
  notice until the next one.
- **Test builds** – with `TCAGENT_UPDATE_FOLDER` set to a folder with built packages (e.g. `bin\` of the TcAgent source after
  `build-vsix.ps1`, or a share of your team) the chat also offers a package there when it is newer or the **same version built
  again** (its `TcAgentBridge.dll` differs from the one that runs): "Test build 0.55.0 of 13.11. 18:50 - the same version built
  again" with **Install …** (as above) and **Skip this build**. **⋯ > Check for updates** looks there too and offers **Install test build …** in its answer. A second line says when installed items have newer versions in their sources and leads
  to the tab Sources; updating them stays your decision there. The source `tcagent-knowledge` is predefined there: it offers newer
  skills, prompts and rules between two versions of TcAgent (needs Git). An item you install from it replaces the built-in one of
  the same name for you and then follows the source. **⋯ > About** switches the source off.
  A third line offers a newer **built-in knowledge** (skills, workflows, prompts, risk rules of TcAgent) without a new TcAgent:
  **What's new …** shows the changes, **Use x.y.z** takes it over, **Skip this version** ends the notice. Only a version this
  TcAgent can use is offered; pipelines always keep the knowledge of the package. **⋯ > About** shows which version is in
  use and goes **Back** to the one before. Your own copies of built-in files stay; the Knowledge window marks them
  **↑ original changed** when the original changed. Details: [KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md#updating-the-built-in-level).

  <img src="img/chat/up-to-date.png" width="340" alt="Check for updates answers in a dialog">

- **About TcAgent** – **⋯ > About**: author, license, the versions of extension, server, IDE and TwinCAT, the components with
  their licenses, the switches for the daily checks and the version of the built-in knowledge (with **What's new …** and **Back**). What they send: [SECURITY.md](../SECURITY.md).

  <img src="img/chat/about.png" width="420" alt="About TcAgent: author, license, versions, components and the switches of the daily checks">

- **The ⋯ menu** of the chat: what to send, the answer language, **Sounds**, **Settings …** (every setting and the target
  systems, see [The TcAgent settings window](#the-tcagent-settings-window)), shared folders, a new chat, the other windows,
  setup and help.

  <img src="img/chat/menu.png" width="280" alt="The ⋯ menu of the TcAgent Chat">

- **Edit a prompt** – right-click it in the list. Your own prompt opens as it is. A built-in, company or team prompt stays unchanged:
  **Edit my copy** puts a copy into your folder (`%LOCALAPPDATA%\TcAgent\prompts\`), which replaces it for you.
- **Reset TcAgent** – Knowledge window, **⋯ > Reset TcAgent**: back to a fresh installation, when levels, platforms, sources or plugins should be
  chosen again. Type `delete all` to confirm. Nothing is deleted: your files move to `%LOCALAPPDATA%\TcAgent\reset-<date>\` and the connections
  leave `settings.json`. Projects stay as they are. Run **Set up clients** afterwards.
- **Prepared prompts** – type **/** at the start of a line in the input, or click **Prompts**: a list above the input with
  search (name, description, tags), categories and a preview. Arrow keys or a click choose, writing the name works too;
  Enter puts the prompt into the input so you can adapt it, Ctrl+Enter inserts and sends, Esc closes. `{object}`,
  `{selection}` and `{solution}` are filled from the editor; other values are asked first in a card (text, number, choice,
  yes/no or a search list of POUs, GVLs and tasks); a prompt marked to send goes off right after that. **Save as prompt …** under your
  own message keeps it. The prompts are files of the knowledge: kind *Prompts* in the Files tab of the knowledge window,
  from repositories through the Sources tab like skills ([KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md#prompts)).
  The same prompts are MCP prompts in every other client: slash commands in CLIs such as Claude Code
  (`/mcp__tcagent__<name>`) and the prompt picker of IDEs. The values the card asks for become arguments; `{object}`,
  `{selection}` and `{solution}` are optional there - left empty, the agent takes them from the editor.
- **@ references to the project tree** – type **@** at the start of the input or after a space, or click **@**: a list opens
  above the input. **Click the element in the Solution Explorer** (a POU, method, GVL, DUT, folder, task, axis, I/O device or
  terminal …) and `@Name` goes into the input, the cursor back into the chat. Or type its name after the @ to search the
  TwinCAT tree; arrow keys choose, Enter or Tab insert, Esc closes. The first entry is the element selected in the Solution
  Explorer right now; a click on it in the Solution Explorer takes it too.
  In the input every `@Name` is a **pill**: click it to show the element in the Solution Explorer, Ctrl+click to open it,
  right-click to copy its raw path or remove it; Backspace right after it removes the whole `@Name`. In your question in the
  conversation the `@Name`s are pills too.
  Right-click elements in the Solution Explorer and choose **Mention in TcAgent Chat (@)** to put them into the input too.
  When you send, the agent gets every `@Name` that is still in the text with its tree path (`TIPC^…`), so it does not have
  to search for it - also when *Send editor context* is off. Two elements of the same name get their parent in front
  (`@POUs/Reset`, `@Axis1/Reset`).
- **TcAgent Knowledge** – a tool window with everything the agent knows about your work and where it comes
  from: see [The knowledge window](#the-knowledge-window).
- **Messages while the agent works** – you can go on writing during an answer; **Send** stays next to **Stop**. With Claude Code,
  Enter puts the message into the running answer: the bubble says *sent*, then *read by Claude at 0:31* once it was read after
  the current step (a tool call that runs, or a card that waits for you, comes first), and the answer goes on below it. The
  other clients, and an older Claude Code, take no messages in between: there the message waits in a list above the input,
  where you can change it (✎), remove it (✕) or hold the list (**Pause**); it goes out after the answer, one message at a time.
  After **Stop** nothing is sent by itself: messages not read yet go back into the list until you press **Send** there. A
  message never answers an open question or confirmation card.

  <img src="img/chat/message-while-working.png" width="470" alt="A second message while the agent works, marked as read by Claude">

- **Documents in the chat** – paste (Ctrl+V), drop or attach (**Attach …**) manuals, data sheets, screenshots and long texts. Text files
  and Word documents go into the prompt; PDFs and images are read by the agent from the attachments folder.
- **GitHub Copilot over ACP** – the Copilot backend runs as a persistent session over the open Agent Client Protocol
  (`copilot --acp`): follow-up questions keep Copilot's own history, tool calls appear live as lines, **Stop** ends only the
  answer (the session stays open), and permission questions come as cards. Sign in once with `copilot login` in a terminal.
  Other ACP agents can be added in `chat-backends.json` with `"format": "acp"` (e.g. Gemini CLI with
  `--experimental-acp`).
- **Model and reasoning effort** – next to **Send**, two choices (🤖 model and 🧠 effort, flat text with a small arrow, a click opens the menu;
  *Default* = the default of the CLI)
  set the model and the reasoning effort for the next question, with exactly the values the backend offers: for an ACP backend the session's own options (Copilot: its model
  list and low … max), for Claude Code its model aliases and `--effort` levels (Claude restarts the session with
  `--resume`, so the conversation goes on). A backend that offers nothing (Gemini, Codex one-shot) shows no drop-down. The
  choice is remembered per backend in `chat-backends.json` (`"modelChoice"`); "Default" leaves it to the CLI.
- **Tokens and context** – a small ring left of the model (always there, "–" before the first answer) shows how full the context window is (ring and number orange
  from 70 %, red from 90 %); its tooltip has the tokens of the last question and of the conversation (input, output, cache read, the cost
  where the backend reports it). A click opens the details: per question, a chart, and the tools with the largest results. Both are tables whose columns
  you can resize and move on their headers; a long list of questions scrolls under its header, the bars follow it, and a
  click on a question marks its bar (and a click on a bar its question). **Normal | Heatmap** above the bars switches their colors:
  the height is always the tokens of the question, the heatmap adds its cost from amber to dark red (the tokens, where the backend
  reports no cost). A few questions far larger than the others are drawn cut off, with their number above. The window opens with Normal.
  Drag the **splitter above or below the chart** to change the heights; the bars grow with the chart. The heights are remembered, a double-click brings the default back.
  **Right-click the ring > Compact conversation** (or the button in the details) lets the agent summarise the conversation and
  go on with the summary, which frees the context window; the tooltip recommends it from 80 %. It works with Claude Code and with ACP
  agents that offer a compact command; Codex and Gemini have no session of their own (use **New chat**), and it waits while an answer runs.
  Claude Code reports the new fill right after compacting (no question to the model); with other agents it may come with the next answer.
  Only what the backend reports is shown (Claude Code: all of it; ACP agents: what they send; others: nothing). The
  numbers are saved with the conversation: a conversation shown again (the last one, or **Earlier conversations** >
  **Continue**) brings its statistics back; conversations saved before this version have none. Next to
  it, **Balanced** is a preview of the coming token profile (lean / balanced / max quality): greyed out, without effect.

  <img src="img/chat/ring-tooltip.png" width="300" alt="The tooltip of the ring: context fill, tokens of the last question and of the conversation, cost">

  <img src="img/chat/ring-menu.png" width="207" alt="Right-click on the ring: Compact conversation, Details, Usage and cost">

  <img src="img/chat/tokens.png" width="520" alt="The tokens of a conversation: per question, the chart as heatmap with the cost as color, and the tools with the largest results">
- **Usage and cost** – **⋯ > Usage and cost …** (also right-click the ring, or the button in the token details): tokens, cost, web searches and
  tool calls of all conversations, with filters, a heatmap and CSV export. Everything about it: [Usage and cost](#usage-and-cost).

- **Local model** – the backend **Local model** (offered by itself once [OpenCode](OFFLINE.md) is installed) runs a model
  on your own PC or another PC in the network (Ollama, LM Studio or another OpenAI-compatible server) without a cloud
  model. Its model drop-down lists the local models first, with what the server reports in grey (loaded, context size);
  OpenCode's cloud models are marked **(cloud)**. The server and the model are TcAgent
  settings (`TCAGENT_LOCAL_LLM_URL`, `TCAGENT_LOCAL_LLM_MODEL`); see [docs/OFFLINE.md](OFFLINE.md).
- **Permission questions** (Claude and ACP backends) – if the agent needs something its rules do not allow, e.g. a file outside
  the solution folder, a card in the chat says **Goal** (what the agent wants), **Consequence** (reads only, changes a file,
  changes the project, acts on the PLC …) and **Gate** (why it asks) and offers **Allow once** (focused – Enter),
  **Allow for this session** (e.g. reading in that folder until the chat session ends) or **Deny** (Esc). An open card counts
  as Deny when you start a new chat or stop the answer, and says so. The countdown in its lower right corner shows how long it
  is valid (Settings > Gates, **Confirmations valid for**, default 15 minutes, 0 = never expires and no countdown); a click
  starts it again. An expired request is not allowed, and Claude Code is told that nobody answered, not that you denied it.
- **Follow-up questions** (every backend) – when the agent needs a decision, it asks with `tc_ask_user`: a card in the chat
  shows the question with options to click and a field for a free answer; **Answer** is active once every question has an
  answer, **Skip** (Esc) lets the agent go on without it. You can take your time: your answer counts
  as long as the card is open, and if the agent has already ended its turn, the chat sends it as the next message. With a time
  in Settings > General, **Questions valid for** (default 0 = never expires), the card shows a countdown in its lower right
  corner; a click on it starts the time again, and so does typing or choosing on the card. When it is over, the card says
  **Expired** and is no longer counted as waiting. Outside the chat the AI client shows its own
  question dialog, if it has one.
- **Inline question** – press **Ctrl+Shift+Q** in the TwinCAT editor, type, press Enter. You stay in the code; the answer
  streams into the chat window. Esc cancels. (The hotkey can be changed with `askHotkey` in
  `%LOCALAPPDATA%\TcAgent\chat-backends.json`.)
- **Inline-Logic-View and Inline-Scope** – **Ctrl+Alt+B** shows the condition at the cursor as a logic diagram, **Alt+click** on a
  variable (or **Ctrl+Alt+T**) shows its value over time; see [Inline-Logic-View](#inline-logic-view-conditions-as-a-logic-diagram).
  Without the hotkeys: **Tools > Condition at the cursor (TcAgent)**, **Tools > Inline-Scope at the cursor (TcAgent)** and
  **Tools > Rewrite condition (TcAgent) ...**.
- **Keyboard shortcuts** – the keyboard symbol (⌨) at the right end of the chat's status line opens a list of every TcAgent
  function with its key: code editor, inline completion, whole IDE, chat input, @ references, prepared prompts, popups and
  cards, paths in the chat and the TcAgent windows. It shows the keys in effect now (`askHotkey`, `formatHotkey`,
  `conditionHotkey`, `scopeHotkey`, `scopeClick` from `chat-backends.json`, marked *off* when switched off, the hotkey of the
  inline completion from its settings page, and the key Visual Studio has bound to `Tools.TcAgentDictation`); the tooltip
  of a line says where its key is changed. Search with Ctrl+F, double-click or ▶ runs
  a function that has a command (the ones at the cursor go back to the code editor first), **Copy as text** puts the whole
  list into the clipboard, Esc closes.
- **Actions in the chat** – **⋯ > Actions** in the TcAgent Chat has the same entries as the Tools menu: **Format ST code**,
  **Condition at the cursor**, **Inline-Scope at the cursor** and **Rewrite condition …**. They work on the cursor of the
  editor that was active last.
- **Cursor and selection** for `tc_editor_context`.
- **Go to definition and cross references** resolved like TwinCAT itself (`tc_goto_definition`, `tc_find_references`).
- **Library interfaces**, including compiled third-party libraries (`tc_lib_signatures`).
- **Cursor placement** when opening an object in the editor (`tc_editor_open`).
- **Confirmations** for runtime actions (activate, PLC start/stop, ADS write – `TCAGENT_CONFIRM`) as a gate card in the chat
  while a chat answer runs in the open chat window: what happens with the **target (AMS Net ID) in bold**, a warning if the
  target is not this PC, Consequence and Gate. **Only a mouse click on Execute confirms** – the focus is on **Don't
  execute**, Esc cancels, Enter and Space do not answer it, and neither the keyboard nor UI automation (an agent driving
  the IDE) can press Execute; when the countdown in the corner is over (Settings > Gates, **Confirmations valid for**, default 15 minutes; a click starts it
  again, at most 25 minutes in total), the action is not executed. The card is scrolled into view when it appears. With the chat window closed or no
  chat answer running, the dialog stays (default No, the same warning for a remote target). Refactoring proposals come as a
  dialog with Apply / Apply all / Reject.

  <img src="img/chat/card-countdown.png" width="460" alt="Gate card before an ADS write: variable and value, target, consequence and gate, Execute and Don't execute, the countdown in the lower right corner">

The chat window opens when Visual Studio starts (unless `"showOnStartup": false` is set in `chat-backends.json`) and shows
"starting" until the agent is ready: the agent starts in the background once the IDE has loaded, or at once with your first
question. The
agent can also open it with `tc_ide command=chat_show`. If you install an AI client later, click **⋯ > Set up clients** in
the chat window.

To check that the extension is running, ask *"Is the TcAgent bridge running?"* – the agent calls `tc_ide command=ping`.
`tc_ide` also offers `context` (raw editor context), `libs` (libraries installed in the repository), `probe`
(diagnostics, writes `probe.txt`) and `lm_call` (advanced read-only diagnostics). You will rarely need these.

**TwinCAT XAE Shell:** TcAgent controls the shell like Visual Studio. For the chat window and the inline question in the
shell, run `vsbridge\install-xaeshell.ps1` once (shell closed, asks for administrator rights). After an update install the VSIX
of the same version too - the shell takes the new `TcAgent.exe` from it.

The chat window shows the TcAgent version in the ⋯ menu. If the top bar says *"TcAgent server x ≠ extension y"* in orange, the chat
still starts the old server: click **⋯ > Set up clients**, then **New chat**. The backend you chose last (Claude, Copilot,
Gemini, Codex) is selected again the next time.

### Usage and cost

**⋯ > Usage and cost …** shows what the TcAgent Chat has used, over all conversations. **⋯ > Usage and cost …** of a saved conversation opens
the same window for that one only. Three tabs:

| Tab | Shows |
|---|---|
| **Cost and tokens** | Tokens and cost of the answers, as the backend reports them |
| **Web searches** | Requests of `tc_docs` to a [web search service](#web-search-service) |
| **Tools** | Tool calls: TcAgent's tools and those of the client (Bash, Read ...) |

<img src="img/chat/usage-cost.png" width="700" alt="Usage and cost, tab Cost and tokens: filters, tiles, chart and the table grouped by question">

**Filters.** They work together: the tiles, the chart, the table and the export show what passes all of them. The upper row applies to all tabs, the row
below the tabs only to the tab you are on.

| Filter | Where | Choices |
|---|---|---|
| **Period** | all tabs | Today, last 7 / 30 / 90 days, this month, last month, this year, all, or **From … to …** with two dates (both days count) |
| **Project** | all tabs | All projects or one |
| **Conversation** | all tabs | Only there when you opened the window from a conversation: this one, or **All conversations** |
| **Model** | Cost and tokens, Tools | All models or one, each with its reasoning effort |
| **Search service** | Web searches | All services or one |
| **Tool** | Tools | All tools or one |
| **Group by** | each tab its own | What a row and a bar stand for, see below |

| Tab | Group by |
|---|---|
| **Cost and tokens** | Day, week, month, project, model + reasoning, backend, question / changeset, conversation, workflow |
| **Web searches** | Day, week, month, project, search service, client |
| **Tools** | Tool, day, week, month, project, model + reasoning |

- From the menu the window opens with **this month** and **all projects**; from a conversation with **all** of its time, grouped by **question**.
- **The tab Web searches is missing?** Then a single conversation is chosen: a search is stored with its project, not with its conversation, so it cannot
  be counted for one. Choose **Conversation > All conversations** and the tab is back. Another project does the same.
- The tile **This month** always counts the calendar month, whatever period is chosen, with the same pace to its end.

**Normal | Heatmap** above the chart changes only the color of the bars, never their height. In **Normal** all bars are blue. In the **Heatmap** the color
is a second number, from amber (low) over orange to dark red (high); the scale is below the chart, and a grey bar has no such number.

| Chart | Height of a bar | Color in the heatmap | Shows you |
|---|---|---|---|
| Token details of a conversation | tokens of the question | its cost | which questions were expensive, not only long |
| **Cost and tokens** | cost of the row | cost per answer | a high amber bar: many cheap answers; a low red one: a few expensive ones |
| **Web searches** | searches | searches, too | the busiest rows |
| **Tools** | calls | failed calls | which tools fail often |

<img src="img/chat/usage-heatmap.png" width="700" alt="The heatmap: above the cost per question with the cost per answer as color, below the calls per tool with the failed calls as color">

- A backend that reports no cost: height and color are tokens instead (per answer in **Cost and tokens**).
- The switch applies to all three tabs. The window opens with **Normal**.
- A few bars far larger than the others are drawn cut off, with their number above; the scale then ends with *and more*. By day, week and month every row
  has a bar, otherwise the 30 largest.
- The mouse on a bar shows its numbers. In **Cost and tokens** and in the token details a click on a bar marks its row, and the other way round.
- The splitters above and below the chart change its height, the same for all tabs; a double-click brings the default back.

**Cost and tokens.** The tiles: cost, answers, cost per answer (average and median), tokens read and written, the cache hit rate (the share of input from
the prompt cache, cheaper; it drops after a model change or a long pause), the 👍 rate of the rated answers and the cost of this month. One question is
one changeset in TcAgent Changes; a double-click on it shows it with its answer while its conversation is still saved. The cost is what the backend
reports: Claude Code reports the API price of the tokens, which with a Pro/Max subscription is the value of the usage, not what was paid.

**Web searches.** Searches, failed ones, results per search, projects and this month with a forecast, and this month's count next to the free searches of a
plan where known (without guarantee: plans change). Only the searches TcAgent made on this PC, not other uses of the same API key; answers from the
cache are not counted.

<img src="img/chat/usage-searches.png" width="700" alt="Usage and cost, tab Web searches: filters, tiles, chart, searches per day and the searches of this month">

**Tools.** Calls, failed calls, calls per answer, the time from a call to its result (a confirmation you give is in it; not known for answers given with
0.65 or older) and the size of the results in characters. A double-click on a tool lists the questions that used it. Only measured values: the
backends report tokens and cost per answer, not per tool call, so there is no cost per tool.

<img src="img/chat/usage-tools.png" width="700" alt="Usage and cost, tab Tools: calls, failed calls and result sizes per tool">

**Export CSV** saves the tab you are on, with its filters: the rows of the table (e.g. per project, for an invoice) or every answer, search or tool
call. Cost and tokens are also there on the command line: `TcAgent.exe stats usage --period month --by project` (`--format csv`, `--model`, `--since`, `--until`).

**Where the numbers are:** only on this PC, in `%LOCALAPPDATA%\TcAgent\usage`, one file per month with one line per answer (project, model, effort, tokens, cost,
time, the first 80 characters of the question - no answers, no code). They stay when conversations are removed.

### How the agent works

Whatever you ask, a well-behaved agent follows the same order (the agent guide shipped with TcAgent tells it to):

1. **Context** – if you say "here", "this FB", "the selected lines": `tc_editor_context` first.
2. **Read before writing** – `tc_plc_read` on the object, follow its header comment and naming style.
3. **Coding rules** – `tc_coding_rules` once per session before the first write.
4. **Change** – `tc_plc_write` / `tc_plc_create` (or a diff for your approval).
5. **Check** – `tc_check` once after all changes, until 0 compiler errors.
6. **Save** – `tc_save`. Until then, changes exist only in the IDE, not on disk or in Git.

For pure questions (reading, searching, explaining) nothing is checked or built. If you say "don't check" or
"don't build", the agent does not.

### Orienting in the project tree

- *"Show me the PLC project tree three levels deep."* – `tc_tree path=TIPC depth=3`. The PLC project is the node with
  `type=600` (for example `TIPC^MyPlc^MyPlc Project`), the PLC instance has `type=57` (`...^MyPlc Instance`).
- *"Show me the I/O tree below Device 1."* – `tc_tree path="TIID^Device 1 (EtherCAT)"`.
- *"Show me the XML settings of the EL3102."* – `tc_xml_get` returns the XML description of any tree item
  (parameters, I/O configuration, task settings, online settings). `recursive=true` includes children.

Tree paths use `^` as separator. You can copy them from the agent's answers into later prompts.

---

## Voice input (dictation)

Dictate a question into the TcAgent Chat instead of typing it: at the machine, with gloves, or with the laptop on a
cart. Voice input is **off by default**. Until you switch it on, the microphone button is greyed, its tooltip says where
to switch it on, and a click opens the settings.

### Switching it on

1. Open **Tools > TcAgent settings … > Voice input** (or right click on the microphone > *Voice input settings …*).
2. Tick *Use voice input* and choose the recognition (see [Choosing the recognition](#choosing-the-recognition)).
3. For the built-in Whisper, click **Install**. TcAgent downloads the speech recognition and the chosen model once, then
   **Save**.
4. **Test** records 5 seconds and shows the recognised text and how long the recognition took.

<p><img src="img/settings/voice-input.png" width="820" alt="Settings page Voice input: built-in Whisper with model, graphics card, live text and keep-loaded time, Windows voice typing, external service, language and microphone, test"></p>

### Dictating

The microphone button sits right next to **Send**, in the row under the input box.

| Action | What happens |
|---|---|
| **Click** the microphone | Starts the recording; the next click stops it. |
| **Hold** the microphone | Push-to-talk: it records while you hold it and stops when you release it. |
| **Esc** | Cancels the dictation and drops the audio; the input box gets back the text it had before. |
| **Ctrl+Shift+Alt+M** | Opens the chat and starts or stops a dictation from anywhere in the IDE (command `Tools.TcAgentDictation`, also *Tools > Dictate into the TcAgent Chat*; change the key under *Tools > Options > Environment > Keyboard*). |
| **Right click** the microphone | The list of microphones (the same setting as in the settings) and *Voice input settings …*. |

While it records, the button is red and a red dot shows the time and the level of the microphone. The level meter is
green, yellow and red like in audio programs. A quiet microphone is raised before the recognition. After 2 minutes the
recording stops by itself.

**Live text:** with the built-in Whisper, the text already appears in the input box while you speak (every ~1.5 s
what you said so far). The input box is read-only meanwhile. When you stop, the whole recording is recognised once
more, which is more exact because it has the full sentence as context, and replaces the live text. On long dictations
the live text follows more slowly, because each pass recognises everything said so far. Switch it off with *Show the
text already while speaking* if the graphics card or CPU should stay free while you talk.

The final text goes into the input box at the cursor. Check it and press Enter. With *Send right after the dictation*
it is sent at once.

**Stop after silence (optional):** *Stop the recording after N seconds without speech* ends the dictation by itself.
If nothing was said at all, the recording is dropped. This works with the built-in Whisper and the external service;
Windows voice typing stops on its own.

### Choosing the recognition

| Recognition | Where the audio goes | Good for |
|---|---|---|
| **Built-in Whisper** (default, recommended) | Nowhere: it stays on the PC. | Offline use, technical terms, live text. |
| **Windows voice typing (Win+H)** (opt-in) | **Over the internet to Microsoft.** The settings show a yellow warning. | No install; Windows' own recognition. |
| **External service** (opt-in) | To the server you name. An address that is not on this PC is marked with a yellow warning. | A recognition server in your network or a cloud service. |

**Built-in Whisper.** It runs in `TcAgent.exe stt`, not inside the IDE.
- *Use the graphics card* (on by default): it runs on the graphics card (Vulkan: NVIDIA, AMD, Intel, no CUDA needed)
  and falls back to the CPU by itself. The status line shows where (GPU / CPU) and how long the recognition took.
- *Keep the model in memory for N minutes* (default 10; 0 = free it right after each dictation). Until the first
  dictation nothing runs. After it, the model stays loaded (RAM, and video memory on the graphics card, about 1 GB
  for large-v3-turbo, but no computing load) so the next dictation starts at once.
- Models: `base` 142 MB, fast · `small` 466 MB, recommended · `large-v3-turbo-q5_0` 547 MB, best with technical terms.
  An own ggml file works as *Own model file*.
- Neither the speech recognition (whisper.cpp, 28 MB download, about 24 MB installed) nor a model is part of the
  TcAgent package. **Install** puts both into `%LOCALAPPDATA%\TcAgent\voice`, from nuget.org and whisper.cpp's model
  repository, through the TcAgent proxy, each file checked against a fixed checksum.
- *Install from folder …* takes the same files from a folder or company share, for a PC without internet (see
  [OFFLINE.md](OFFLINE.md)).
- **Uninstall …** (next to *Install*) deletes the folder again and switches voice input off.
- If the chosen model is not on the PC (its download did not finish), the dictation uses an installed one and the
  status line says which.

**Windows voice typing (Win+H).** A click on the microphone puts the cursor into the input box and presses Win+H,
nothing else. Windows' voice typing shows its bar where Windows puts it, writes live, and stops and closes as Windows
does it (a pause, its own microphone button, Win+H or Esc). TcAgent does not control the bar. Microphone and language
are Windows' own settings; the options of the built-in Whisper (microphone, live text, stop after silence) do not
apply. You can also press **Win+H** yourself in the input box, without any setup.

**External service.** Any server with the OpenAI-compatible `POST /v1/audio/transcriptions`: a local whisper.cpp
`whisper-server` (`--inference-path /v1/audio/transcriptions`), Speaches, LocalAI, or a cloud service. Enter the
address, the model name and the **name** of an environment variable that holds the key (TcAgent never stores the key).
The proxy settings apply.

### Language, vocabulary and privacy

- **Language:** follows the answer language of the chat, or *Detect automatically*, German, English.
- **Vocabulary:** the names of the open project's POUs, DUTs and GVLs and common PLC terms (TON, R_TRIG, TcUnit,
  EtherCAT …) go to the recognition as a hint, so it writes them as you named them.
- **Privacy:** the audio exists only in memory and is cleared after the recognition; no file is written. If Windows
  blocks the microphone for desktop apps (*Settings > Privacy > Microphone*), the chat says so and opens that page.
- **Settings file:** `"voiceInput"` in `chat-backends.json`.

### Company or team settings

A `voice.json` on the company or team level (like `updates.json`) locks a setting; the company comes before the team.

| Entry | Effect |
|---|---|
| `{ "enabled": false }` | Voice input off for everyone (no microphone in the chat). |
| `{ "api": false }` | Only the built-in Whisper: the audio never leaves the PC (also forbids Windows voice typing). |
| `{ "source": "\\\\server\\share\\tcagent-voice" }` | *Install* takes the files from that folder instead of the internet. |

---

## Inline completion (AI suggestions in the ST editor)

While you type in an ST editor, a small code model suggests how the line or the block goes on.
The suggestion appears in green at the cursor (a block of several lines with code below it in a framed box right of
the code); **Tab** or a click takes it, **Ctrl+Right** one word, **Esc** or typing on drops it. **Alt+.** asks for a
suggestion at once, or for another one while a suggestion is shown; blocks of three or more lines (switchable, and
the number of lines can be set under *Display*, as well as the layout - at the cursor or always in a column right
of the code - and the length: whole blocks or only to the end of the line) also have the buttons ✓ / ↻ / ✕.
Suggestions follow the formatter rules (THEN on its own line) and the naming style of the project.

<p><img src="img/inline-suggestion.png" width="1000" alt="Inline completion in the ST editor: the green suggestion right of the typed text with the buttons accept, another and dismiss"></p>

**Off by default**: switch it on in **Settings > Inline completion** and choose

- **Built-in** (on this PC, offline): the model server (llama.cpp's `llama-server`, 30 MB) and a code model
  (Qwen2.5-Coder `0.5b` 506 MB · `1.5b` 1.6 GB recommended · `3b` 3.1 GB for a graphics card from 6 GB · `7b` 7.7 GB
  from 12 GB) are not in the package: switching on installs them into `%LOCALAPPDATA%\TcAgent\completion` from
  github.com and huggingface.co (through the TcAgent proxy) or *from a folder*, checked against fixed checksums;
  **Uninstall** deletes both. The server runs on the graphics card (Vulkan; the CPU when there is none), starts with
  the first key in an ST editor (the first suggestion comes after 1-5 s) and ends after *N minutes* without a
  suggestion (default 30) and with the IDE. Nothing leaves the PC while you type.
- **Own server**: an OpenAI-compatible server with `/v1/completions` and fill in the middle (prompt + suffix), e.g.
  LM Studio or llama-server, on this PC or in the network; the key only as the name of an environment variable.
- *After a short typing pause* (default 300 ms) or *Only on the hotkey*.
- *Context*: the model also gets the project types the object at the cursor uses (structures with their
  sub-structures, function block interfaces, enums, global variables) from the saved object files; a suggestion with a
  member its type does not have is dropped. Library types are not included yet.

A `completion.json` on the company or team level can switch inline completion off or on (`"enabled"`), forbid the own
server (`"api": false`) or name the offline folder (`"source"`). `TcAgent.exe complete status|install|download|remove`
does the same from the command line.

<p><img src="img/settings/inline-completion.png" width="820" alt="Settings page Inline completion: built-in model server with code model and graphics card, own server, when to suggest, context and display"></p>

---

## The knowledge window

The tool window **TcAgent Knowledge** (View > Other Windows, or **⋯ > Knowledge** in the TcAgent Chat) shows what the
agent gets – coding rules, risk rules, skills, workflows, lessons, reference sources and templates of every level
– where it comes from, and how the work develops. It is the place to add, change, move, switch off and back up this
knowledge without editing folders by hand. The levels and what belongs to them: [Your files](#configuration-reference)
and [docs/KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md). Every list sorts by a click on a column header; a second click reverses it.

<p><img src="img/knowledge-in-ide.png" width="1000" alt="The Knowledge window and the TcAgent Chat in the IDE"></p>

<p><img src="img/knowledge/window-menu.png" width="207" alt="The ⋯ menu of the Knowledge window: Levels, settings, Backup now, Restore, Refresh, Copy diagnostics, Reset TcAgent"></p>

*How the window works:* the tabs are on top – a badge on a tab counts what needs your attention there; on the right
the platform of the project (a click opens the Platforms tab), **⟳** (F5) and **⋯** with **Levels …**, **Formatter settings …**,
**TcAgent settings …**, **Backup now …**, **Restore …**, **Refresh**, **Copy diagnostics** and **Reset TcAgent …**. All tabs use the same words in the same order: New … / Add
existing … / Open / Open folder / Edit … / Rename … / Move to level … / Switch off ▾ · Switch on / Delete … (Del) /
Copy path, groups separated by lines; the main action of a tab comes first and is highlighted, rarer ones are in a
drop-down (▾). The toolbar and the context menu of a list show the same entries, and a button is only active when it
fits the selection. Double-click or Enter opens, Del deletes, Ctrl+F jumps to the search box. A state is always a
symbol and a word (✓ applies, ↷ replaced, ⊘ switched off, ✎ changed locally, ↑ newer in the source, ⚠ not reachable)
– never a color alone. TcAgent.exe works in the background (a thin bar under the tabs) – the IDE stays responsive.
Successes and hints appear in the status line or in a yellow bar below the tabs; errors always as a message. The
status line shows on the right what the tab holds. What does not take effect now – a file switched off or replaced,
knowledge that needs a switched-off module or plugin, a plugin not approved or not allowed, a platform the project does
not use – is shown **light grey** in every list; its tooltip says why. **Show inactive** (top right, on by default) hides
those lines when unticked. This is display only: what the agent loads does not change. Where a tab shows two lists or
a list and details, a splitter between them changes their heights (drag it, or arrow keys when it has the focus); every
area keeps a minimum height, the split of each tab is kept for the next start, and a double-click on the splitter goes
back to the default split. While nothing is selected, the details fold to one line and the list gets the space.

*Tiles:* every line of every tab carries a small tile with rounded corners, like an app icon – a white symbol on a
colour that says what the line is: the kind of a file (coding rules, risk rules, skill, workflow, lessons, doc template,
prompt), the type of a source or reference (Git repository, folder, network share, online help, link, documents), the
level of a backup, the type of a feedback report, the kind of an advice, the area of the storage. The same thing has the
same tile in every tab – a skill looks the same in Files, on the Overview and among the items installed from a source;
within a tab the colours differ. A platform can bring its own icon (see [Platforms](#platforms)). What is off or waiting
(switched off, replaced, not reachable, resolved, done) has a grey, half transparent tile; with High Contrast the tiles
are outlines in the text colour. The details of the selected line start with its tile large (64×64), the name and a
description. The tiles follow the theme, High Contrast and the display scale at once.

### Overview

<p><img src="img/knowledge-overview.png" width="900" alt="The Overview tab: what the agent gets, what needs attention, the workflow runs"></p>

First **what the agent gets in this project** – one entry per kind (coding rule files, skills, workflows,
reference sources …); a click shows them in the Files tab. Then **Needs attention** (items from a source changed
or newer, Git changes, reference sources not reachable, open blocker/major feedback), each with a link to its tab. Below
the tiles for runs, first-time-right, failed checks, corrections and minutes per run and gate stops – the last 10
workflow runs against the 10 before, with a sparkline; with fewer than 5 runs the rates show "—" (needs 5 runs), trends
need 20 runs; before the first run one line says how to start one. Then the workflows, open improvement proposals and the most frequent compiler errors. Double-click a
workflow for its runs over time.

**Icon size** (top right: Small, Medium, Large; Medium for a new user) sets one size for the icons in the lists of every tab and in the
Install plugin dialog (16, 32, 64 px); it is kept per user. Browse and install has fixed sizes: 32 px in the head of a kind, 16 px in its lines.

### Files

<p><img src="img/knowledge-tab-files.png" width="900" alt="The Files tab: every file of every level with its tile, state and where it comes from, the filters and the search"></p>

Coding rules, risk rules, skills, workflows, lessons and templates of every level with their state
(✓ applies, ↷ replaced by a later level, ⊘ switched off, locked, forced, and for an item from a source ✎ changed
locally / ↑ newer in the source) and why; filters in their own row – kind, level, **platform** (all files of one platform on every level – user, company or
`TCAGENT_PLATFORMS`, project – together with its Git line; "(no platform)" shows the rest), search (Ctrl+F: name,
description, kind, level, state and why; several words must all match, Esc clears), "Only what applies". The filters
combine. Only active platforms of the project have files here. A platform repository of `TCAGENT_PLATFORMS` shows as
level `repo · <platform>`: its files can be renamed, moved and deleted like your own (a change in its working tree,
committed in the Git bar); platforms in the company root stay read-only. Deleting a file of a platform a plugin installed
as a copy asks first - the next update of the plugin brings a packaged file back (switch it off instead). Toolbar and context menu: **New …** (a new file from a template, opened in the editor), **Add existing …** (an existing file
or skill/workflow folder taken over to a level), **Open**, **Open folder**, **Rename …** (the name in the header
follows), **Move to level …** (moving up checks the text for project and machine names; company and a team in Git as
a commit on a new branch for a pull request), **Switch off ▾** for this project or for you, **Switch on**
(`disabled.json` – the file itself stays unchanged), **Delete …** (also the Del key; only on your own levels –
built-in and company files are switched off instead), **Copy path**, and **Source ▾** for an item installed from a
source (the same actions as in the Sources tab). The column **Ratings** counts the 👍 / 👎 of the
chat answers that used a skill, a workflow or a lesson, e.g. *3 👍 1 👎 2 🤖 (+2 older)* (🤖 = from how many models they come), grey with fewer than 5. Only answers that used the
text as it is now count; *older* = rated before the file was last changed (or with a TcAgent before 0.63.0). The tooltip has the share of good answers, the counts per model and the last reasons
of a 👎; a double-click shows these ratings in the Ratings tab. A rating applies to the whole answer, not only to the file.

<p><img src="img/knowledge/ratings-tooltip.png" width="390" alt="The tooltip of the Ratings column: share of good answers, counts per model and the last reasons"></p>

Below the list the selected file: its tile, name, state and
description, level and path, why, source and license, the actions that fit (e.g. *My changes · Update and
merge … · Propose upstream …* for your changes) and the file itself, folded.

For every level kept in Git a line shows local changes, commits to push and new commits in the repository (as of
the last **Fetch**), with **Pull** (fast-forward), **Pull & Merge**, **Commit …** and **Push** – the push of a company
or team level goes to a new branch for a pull request; the column **Git** marks changed and new files.

A platform folder that is a repository of its own gets a line too: a platform a plugin package installed as a clone
(**Set up as Git repository** in the install dialog), and a platform repository in `TCAGENT_PLATFORMS`. With a remote
on GitHub, Azure DevOps or GitLab its **Push** goes to a new branch and shows the link for the pull request; with a
repository on a file share (`\\server\share\x.git`) it goes directly to the branch – no pull requests there. **Pull & Merge** merges the new commits with
yours; conflicts open in the merge window of Visual Studio (and stay marked with `<<<<<<<` in the file) – resolve them,
then **Commit …** finishes the merge. A platform the package installed as a copy, whose `platform.md` names its
repository, shows **Connect to repository …**: it replaces the copy by a clone (the copy is kept in
`removed\platforms`).

### Sources

<p><img src="img/knowledge-tab-sources.png" width="900" alt="The Sources tab: Git repositories and the items installed from them"></p>

The Git repositories skills, workflows and rules can be installed from (`tc_sources`): **Browse and install …**
first, then **New …**, **Open** (the repository in the browser; double-click), **Open folder** (TcAgent's local copy),
**Edit …**, **Delete …** (asks whether the items installed from the source go as well: unchanged ones are uninstalled with
a copy in the backups, ones you changed stay as your own version; items you already keep as your own version are not touched),
**Copy URL**. **Browse and install …** lists everything a source offers with the tile of its kind, grouped by kind (**Group by kind**, on by default; the arrow folds a kind, the box in its head ticks its shown items; drag the column separators to change the widths, a column header to move the column; both are kept) – search, filter by
kind, "Only not installed", "Only updates", the state (✓ installed and where, ↑ update available – the source changed the
item since you installed it, ✎ newer in the source but changed by you – use **Update and merge …** below, ○ not installed,
✗ not installable), license, scripts and the details of the selected line (description, license, files, scripts; for an
update the installed and the new commit). Updates are found by the content of the item in Git, not by a version number in
its header, and they come ticked: **Update …** brings them to the new commit where they are installed. Tick the items to install – several at once,
the ticks stay when you change the filter (Space or a double-click ticks the selected line, **Select all**,
**Select none**).
Before installing you confirm the license, the files and any scripts – source-available and unlicensed items are
refused, others only after you accept the license. Installing offers every level – you, the project, the team, the company and the platforms; a
shared level kept in Git gets a commit on a new branch for a pull request instead of a direct change. Below the items
installed from sources with their state – **✓ as installed**, **✎ changed locally**, **↑ newer in the source**, **⇅ both
changed**, **✗ missing**; it is checked when the window opens, on refresh and when you save a file of a level in the
editor – a source in a folder on this computer is read again each time, so a commit there shows at once; a Git URL as of
its last fetch (daily, **Check for updates**, **Browse and install …**). Several items are selected with Shift or Ctrl
(**Select all like this** selects every item with the state of the selected one); **My changes**, **Update and merge …**,
**What's new upstream**, **Revert …**, **Keep as own version …**, **Uninstall …** and **Copy path** then work on all of
them with one question (Update and merge shows the previews of all of them first). **Propose upstream** takes one item at
a time. The same holds in every list of the Knowledge window: in Files **Open**, **Move to level …**, **Switch off/on**,
**Delete …**, **Copy path** and the **Source** actions; in Backups and Reference docs **Delete …** and **Copy path**, in Platforms
**Copy path**; in Modules **Switch on** / **Switch off**; Advisor and Feedback as before. Next to the heading **Check for updates** and **Update all …** (the plan first, scrollable); for the selected
item **Open**, **Open folder**, **My changes**, **Update and merge …**, **More ▾**, **Uninstall …**,
**Copy path**:
- **My changes** – the compare window of Visual Studio, installed version left, yours right;
- **What's new upstream** (More ▾) – what changed in the source since the install;
- **Revert to installed version …** (More ▾) – back to the installed version (yours goes to `%LOCALAPPDATA%\TcAgent\backups\sources\`);
- **Keep as own version …** (More ▾) – no longer tied to the source (no updates, no "changed" state); where it came from stays
  in its header (`tcagent-source`, `tcagent-detached`);
- **Propose upstream (pull request) …** (More ▾) – your changes as a commit on a new branch of the source (without TcAgent's metadata,
  checked for your private terms) plus a patch file; you decide whether and where it is pushed – the source or your
  fork – and the pull request page opens in the browser, you send it yourself;
- **Update and merge …** – a preview first, then the newer version of the source is merged into your item (three-way,
  your version backed up); conflicts open in the merge window of Visual Studio (in the XAE Shell they are marked with
  `<<<<<<<` in the file);
- **Uninstall …** (also Del) – removes the item and its entry in `skills.lock.json`; a copy goes to the backups.

The output of these actions appears in the box **Output** at the bottom (folded while it is empty). The tab
**Files** shows the same state and has the same actions under **Source ▾**. The search box on top (**Ctrl+F**) narrows
both lists while you type – name, address, level, state, license; several words must all match, Esc clears it. Above
the output the selected source or item: its tile (Git repository, folder or network share; an installed item the tile
of its kind), name, level, state and where it comes from.

<p><img src="img/knowledge/install.png" width="900" alt="Browse and install: what a source offers, with kind, license and scripts"><br><em>Browse and install: what a source offers, with kind, license and scripts</em></p>

<p><img src="img/knowledge/context-menu.png" width="221" alt="The context menu shows the same actions as the toolbar"><br><em>The context menu shows the same actions as the toolbar</em></p>

### Platforms

<p><img src="img/knowledge-tab-platforms.png" width="900" alt="The Platforms tab: the platform of this project and all platforms"></p>

On top the decision for this project – which platforms apply, chosen by hand or detected and why, the
libraries of the project – with **Set for this project …** and **Detect automatically**. Libraries that only a
disabled PLC project references are listed greyed as **Not counted** with the project – they do not detect a platform,
and a platform they would match shows the reason in its second line and in its details. Below all platforms
(automation frameworks) with the libraries and terms that detect them and **✓ applies**. **New …** (a platform of your own – for you or, with a company
level, for the whole company), **Open** (its platform.md), **Open folder**, **Delete …** (Ctrl / Shift + click selects several, one
question for all: platforms of your own are deleted with their folders, those of a connected folder are only detached), **Copy path**;
the same in the context menu. A click on the platform name
in the top bar opens this tab. Below the list the selected platform: its tile, name, description, detection and icon.
A platform shows the default platform tile, or its own icon when its `platform.md` names one – `icon`, `iconDark` (for
dark themes) and `iconBackground` (the tile colour behind a transparent symbol), checked like the icon of a plugin: a
relative SVG or PNG file in the platform folder, at most 64 KB, PNG at least 64×64. An invalid icon never stops the
platform: the default tile is shown and the details say why ([KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md#which-platform-a-project-belongs-to)).
A platform that does not apply to the project has a grey tile.

### Levels

(**⋯ > Levels …**): the folders or Git working copies of the company level (`TCAGENT_COMPANY`), the team levels
(`TCAGENT_TEAM`) and platform repositories (`TCAGENT_PLATFORMS`). They are saved in `settings.json` and used by the
window at once; **⋯ > Set up clients** in the chat passes them on to the AI clients.

### Modules

<p><img src="img/knowledge-tab-modules.png" width="900" alt="The Modules tab: the tool modules and plugins the agent sees, each with its tile, and the search box"></p>

Which groups of tools the AI agent sees and which plugins it gets ([docs/PLUGINS.md](PLUGINS.md)). A check box per
module switches it on or off – for **me** (your user level, the default) or for **this project**
(`.tcagent\modules.json`, in Git for everybody who works on the solution). A grey box cannot be changed here: the core,
a module locked by the company or team, or one that needs a module that is off – the tooltip says why. Below, the
**plugins** of every level with their state; a plugin of the project or team level runs only after **Approve plugin …**:
the dialog shows the program it runs, its folder, level, tools and hash, and only a mouse click on *Approve* approves
it (Enter and Esc cancel – an agent cannot approve a plugin). The details of the selected line show its tools, what it
needs, its window and what the `modules.json` of every level says. A change applies when the AI client starts TcAgent
again; the command line (`TcAgent.exe check`, `tcunit`, `ci` …) always keeps every tool. When the module Tests is off,
the TcUnit Tests window stays and says so, with a link to switch it on. Every module and plugin is shown like an app:
a tile with rounded corners next to its name and description (grey while it is off, locked or not ready), and large at
the top of the details when it is selected. A plugin brings its own with `icon` / `iconDark` / `iconBackground` in its
`plugin.json`, otherwise it shows a puzzle piece ([docs/PLUGINS.md](PLUGINS.md#plugin-icon)). The search box at the
top (**Ctrl+F**) narrows both lists while you type: id, name, description and tool names, case does not matter, and
several words must all match. ✕ or **Esc** clears it; it only hides lines and never switches anything on or off.

**Install plugin …** (or dropping a `.tcap` file on the tab) installs a plugin package for you or for this project: the
dialog shows the plugin with its icon, its tools (a tile and a read/write/runtime badge each), the knowledge of its
platform by kind (Skills, Workflows, Coding and risk rules, … with their names) and the details (command, files, SHA-256)
collapsed; only a mouse click on *Install* installs – that click approves
exactly this content. A higher version replaces the installed one (the old one is kept in `removed\plugins`);
**Uninstall** moves a plugin of your or the project level there (a running plugin is stopped first; if its folder is
still in use, it moves at the next start); **Pack plugin …** writes a plugin as a `.tcap` file to pass
on. Details: [docs/PLUGINS.md](PLUGINS.md#plugin-packages-tcap).

<p><img src="img/knowledge/plugin-install.png" width="750" alt="Install plugin: name, version, origin, the command it starts, tools and SHA-256"></p>

### Reference

<p><img src="img/knowledge-tab-reference.png" width="900" alt="The Reference tab: what the agent looks things up in, and a search like the agent"></p>

Manuals, datasheets and library docs the agent searches (`tc_docs`) – Beckhoff InfoSys, the links, folders and network
shares of the `knowledge.md` of every level and the document folders `knowledge\`, each with type, level, state
(✓ n documents, ↗ online, ○ empty – use Add documents …, ⚠ not reachable) and the file it is defined in. **Open** (browser or Explorer),
**Open knowledge.md** (of the level of the selected source or of a level you choose - created if missing), **Add link
or folder …** (one line in the `knowledge.md` of the level you choose), **Add documents …** (copies files into the
`knowledge\` folder of a level), **Open folder**, **Edit …**, **Delete …**, **Copy path**. The filter above the list
(**Ctrl+F**) narrows it while you type – address, type, level, state, comment; several words must all match – and the
selected source shows its tile, type, level and state below the list. **Search like the agent**
right in the tab (type, Enter) – the hits are listed below (a PDF on the page of the hit with Acrobat/Reader, Foxit, SumatraPDF or a browser)
and open with a double-click (documents with their program, pages in the browser); the same in the context menu.

### Feedback

<p><img src="img/knowledge-tab-feedback.png" width="900" alt="The Feedback tab: tool problems the agent reported"></p>

The reports of `tc_feedback` (**Show:** open, all, resolved …). For the selected reports the window builds the text of
an issue and **anonymizes** it: names of this computer, user, solution and projects, your `privateTerms`
(`settings.json`), user folders, solution paths, network paths and IP addresses are replaced. **Preview** shows the text as it will look
in the issue, **Edit** the text itself. You edit it as needed and then **Copy**, **Save as …** or **Share with the TcAgent developers …** (opens a new issue in the browser
– you check and send it yourself; `feedbackUrl` in `settings.json` changes the target). The text ends with a
**Diagnostics** block: versions of TcAgent, the extension, TwinCAT, the IDE and Windows, the runtime state and which
knowledge levels are configured – no names or paths. **Copy diagnostics** (also in the chat menu ⋯, without the IDE
`TcAgent.exe diag`) copies that block alone for the Diagnostics field of a bug report. **Set status …** marks
reports as resolved, wontfix or duplicate; **Open feedback file** (or a double-click on a report) opens the file the
report is stored in in the editor, at its line; **Delete …** (Del) deletes the selected reports for good - after a question
(default No) they and their status changes are removed from the feedback file. Questions belong in the GitHub Discussions (category Q&A), security
problems are reported privately (`SECURITY.md`).

### Workflow runs

<p><img src="img/knowledge-tab-workflow-runs.png" width="900" alt="The Workflow runs tab: failed checks and corrections per run over time"></p>

Failed checks and corrections per run with a moving average, every adopted improvement as a marker, and the
improvements with their values before and after (helped / no effect / worse / reverted); **Export CSV**. With fewer
than two runs the chart says so instead of staying empty.

### Ratings

<p><img src="img/knowledge-tab-ratings.png" width="900" alt="The Ratings tab: good and bad answers per model, the reasons, and every rated answer"></p>

The 👍 / 👎 you gave in the bar under the answers of the TcAgent Chat. On top the counts per backend and model with the share
of good answers, the best first (a click on a header sorts by another column); a model with fewer than 5 ratings is greyed and
stays at the end, because its share says nothing yet. Next to it the most frequent reasons of a 👎; below every rated answer with time, backend, model, what it **used**
(workflow and step, skills, ids of the lessons; their titles in the tooltip; *none* = nothing used, *–* = rated with an older version; a skill or lesson loaded earlier in the chat counts when the question or the answer names it), reasons, your
comment and the beginning of the question (read from the saved conversation, not stored with the rating). **Show** filters good or
bad. **Open** (Enter or a double-click) jumps to the answer in the chat and highlights it; if another conversation is open there,
the question and the answer are shown as text and your running chat stays as it is. Conversations are kept for 90 days; after
that only the rating is left. **Open folder** and **Open feedback file** show the file the rating is
stored in, **Open used file** lists the skills, lessons and the workflow of the answer. **Delete …** (also the Del key) deletes the selected ratings, several with Ctrl / Shift + click; a right-click
on a model shows only its ratings or deletes all of them. The answers in the chat and the reports in the Feedback tab stay. In a team folder a rating is deleted for everyone.
Ratings of operators in the [web Advisor](WEB_ADVISOR.md#rate-an-answer) have the backend **Web Advisor**; **Show > from operators** lists only them. **Open** shows the
question and the answer of a 👎, and **Let the agent check it …** puts both into the input of the chat: the agent looks for what was wrong and may propose a lesson, which
is saved only with your yes.
The store is only appended to: a deleted rating stays in the file, but nothing shows or counts it any more. The ratings come from the feedback store (`TCAGENT_FEEDBACK`), in a team folder those of the team.

### Advisor

<p><img src="img/knowledge-tab-advisor.png" width="900" alt="The Advisor tab: advice with state, rating, kind and confidence"></p>

The advice of the Advisor runs ([ADVISOR.md](ADVISOR.md)), newest first, with its finding, evidence, proposal and order.
**Right**, **Partly**, **Wrong** and **n/a** rate it with one click (a "wrong" asks what is wrong); the heading shows the
hit rate per kind of task. **Act on it …** (or a double-click) opens the TcAgent Chat with the order in the input: you read
it, change it and send it; the advice is then "sent", and the agent marks it done when the work is proven (or you do: **Mark as
done**). **Delete …** removes an advice from the list. Ctrl or Shift select several advice: the rating, **Mark as done**,
**Delete …** and **Act on it …** then apply to all of them (one order with all findings). **Show** filters open, from operators, not rated, done or all; orders handed over from the [web Advisor](WEB_ADVISOR.md#orders-for-the-engineer) have the kind **operator** and a tile of their own. The Advisor itself never changes anything. A run starts in the chat with `/advise`, or without a
window with `TcAgent.exe advise`; at the running plant with `/advise-live` or the watch `TcAgent.exe advise watch`.

### Backup and restore

<p><img src="img/knowledge-tab-backups.png" width="900" alt="The Backups tab: the automatic backups of every level"></p>

The tab **Backups** (and **⋯ > Backup now … / Restore …**): the knowledge of every level – coding rules, risk rules, skills, workflows,
lessons, templates, platforms, `knowledge.md`, `sources.json`, `skills.lock.json`, `disabled.json`, `config.json` – is
backed up **automatically before every change** (from this window, the chat and the command line) as a ZIP with
`manifest.json` (TcAgent version, level, SHA-256 of every file) in `%LOCALAPPDATA%\TcAgent\backups\knowledge\`; only
when the level changed since its last backup, the last 20 per level are kept. A level in a Git working copy (team,
company, project) is backed up with its uncommitted changes only – Git keeps the rest. **Restore** works for the whole
level, one file or one skill/workflow: first the difference, then you confirm; the current state is backed up before.
**Backup now …** asks for the levels (all checked), the folder (TcAgent's backup folder, changeable - another folder gets
a copy) and "Open the folder afterwards", then says in the yellow bar what was written (with **Open folder**); **Restore …**
lists all backups with a filter (or **From a file …** takes a copy from anywhere), then what to restore (the whole
level, a skill/workflow folder or one file – with a filter), the difference (scrollable) and your confirmation. In
the tab a backup can also be compared with the current state (double-click), deleted (**Delete …**) or its path
copied.
Command line: `TcAgent.exe knowledgebase list|backup|diff|restore`.

### Storage

The tab **Storage** shows what TcAgent keeps on this PC under `%LOCALAPPDATA%\TcAgent` and how long. Per area the size,
the number of items, the oldest, the rule, what the rule would remove now and whether the daily run cleans it:

| Area | Rule (default) | Daily |
|---|---|---|
| Chat conversations | 90 days, the newest 50 per solution | on request |
| Chat attachments | 30 days | ✓ |
| TcUnit runs | projects without a run for 90 days | on request |
| Logs | 30 days; a log over 5 MB is set aside as `.old` | ✓ |
| Library and document caches | not written for 90 days | ✓ |
| Server versions (`app\<version>`) | the newest 2 and the one registered for the AI clients stay; files an update set aside (`*.old-*`) once no AI client runs them | ✓ |
| Downloaded updates | 14 days | ✓ |
| Backups of config files (`*.bak-*`) | the newest 3 per file | ✓ |
| Files of ended processes | `busy`/`reload` files whose process has ended | ✓ |
| Removed and replaced plugins and their platforms | 90 days | ✓ |

<p><img src="img/knowledge/storage.png" width="900" alt="Storage: what TcAgent keeps on this PC, per area with its rule and what it would remove"><br><em>Storage: per area the size, the oldest item, the rule and what it would remove now</em></p>

**Clean up …** lists every item first and moves them to the **recycle bin** (with areas selected: only those). Below,
**per project**: the chats, TcUnit runs and workflow runs kept for each project, a project whose solution folder is gone
is marked; **Delete everything of this project …** removes them (recycle bin; the project itself is not touched). Never
touched: backups, your knowledge files, settings, the audit log, sources and plugins. Once a day, a minute after the IDE
started, the areas marked ✓ are cleaned in the background (one line in the TcAgent log). The rules are set in
`settings.json`, e.g. `"retention": { "chats": { "days": 60, "keep": 30 }, "logs": { "days": 14 }, "tcunit": false, "auto": false }` -
`days` / `keep` per area, `false` switches an area off, `"auto": false` the daily run. Command line (also for pipelines):
`TcAgent.exe storage`, `storage clean [--area <a>] [--dry-run] [--permanent]`, `storage project-delete --name <p>`.

Decisions (apply a proposal, install, pull, promote) are made in the chat – the agent asks you.

---

## Understanding code

**Good for:** finding your way around unfamiliar code, explaining what a block does, tracing where a variable is
written, jumping to a definition.

### Example prompts

- *"What does this method do?"* (with the cursor in the method)
- *"Explain the selected lines."*
- *"Where is `_startTime` declared, and what type is it?"*
- *"Who writes `GVL_Machine.bAutoMode`?"*
- *"Find every call of `FB_Axis.MoveAbs` in the project."*
- *"Open `FB_Axis.Start` at implementation line 42."*
- *"Go to the definition of `MC_MoveAbsolute` (like F12)."*

### What the agent does

| Step | Tool | What you get |
|---|---|---|
| Find out what you mean by "this" | `tc_editor_context` | Active document, tree path, part (declaration/implementation), cursor line, selection and the selected text with a code excerpt |
| Read the object | `tc_plc_read` | Declaration and implementation, including child objects (methods, properties, actions) |
| Resolve a name | `tc_goto_definition` | For variables: type, declaration site and resolved type. For types/POUs: tree path in the project or the library |
| Find usages | `tc_find_references` | All usages with access kind (declaration / read / write), tree path and line – TwinCAT's cross references plus a whole-word text search in the project files as cross-check (save first: unsaved changes are not in the files) |
| Free text / regex search | `tc_plc_search` | Hits with tree path, part and line |
| Show you the place | `tc_editor_open` | Opens the object in the editor, cursor on the line |

### Details worth knowing

- **Editor context.** The first tree path is always the active document, resolved from its file path – two methods
  with the same name in different FBs are not mixed up. A selection that ends at column 1 of the next line counts as
  whole lines. Without the extension you get the active window and selected tree items, but no cursor or selection.
- **Go to definition** resolves names the way TwinCAT does, in the scope of the object open in the editor. Without a
  symbol it uses the word at the cursor (or the selection). It also accepts `GVL_Progress.Progress` or
  `instance.Input`. If no editor is active (for example the chat window has the focus), the last active editor is
  used; types are then resolved at project level in every PLC project including its libraries. Without an open editor,
  POUs, DUTs, GVLs and their members are looked up in the project tree – local variables then need an open editor or
  `tc_plc_search`. With `open=true` the definition is opened at the declaration line, like F12. Library objects cannot
  be opened.
- **Search** supports `regex`, `caseSensitive`, `part` (`decl`, `impl`, `all`), `path` (search only below a tree path;
  a single FB includes the FB itself and its methods/actions) and `max` (default 200).
- **Where the code is read from.** Search, documentation, risk analysis and refactoring analysis first save everything
  open in the IDE (like `tc_save`) and then read the code from the project files (`.TcPOU`, `.TcDUT`, `.TcGVL`) – in
  seconds, also in big projects. Reading every object through the IDE crashed Visual Studio there and returned empty text
  for many objects. The IDE still gives the structure (names and tree paths). In the modes `ask` and `propose` nothing is
  saved; objects with unsaved changes are then read through the IDE. Changes to the code always go through the IDE.
  `tc_plc_search source=ide` searches the old way, every object through the IDE.
- **Open in editor** changes nothing in the project, so it is allowed even in the read-only modes. Line numbers count
  per part, as in `tc_plc_read`. With the extension the cursor is set and verified; without it the object is opened
  but the cursor is usually not placed. Actions and transitions (no declaration part) get the cursor at their
  implementation line.
- SFC POUs are shown by `tc_plc_read` as chain text, not as the internal editor XML (see
  [SFC step chains](#sfc-step-chains)).

### Limits

- Cursor, selection, go to definition and cross references need the VS extension.
- If you have not clicked into the editor since Visual Studio started, the cursor is reported as "declaration, line 1".
  Click into the code once.

---

## Writing and changing code

**Good for:** new POUs, methods, properties, DUTs and GVLs, changes to existing code, implementing interfaces.

### Example prompts

- *"Create a function block FB_ConveyorControl with inputs bStart, bStop and an output bRunning."*
- *"Add a method Reset to FB_Axis that clears the error and sets the state to Idle."*
- *"Create FB_SerialDriver that implements I_Communication."*
- *"Create an enum E_ConveyorState with Idle, Running, Error."*
- *"Change MAIN so that it calls fbConveyor with the inputs from GVL_IO – show me the diff first."*
- *"Fix the compiler errors."*

### What the agent does

1. Reads the coding rules (`tc_coding_rules`) once per session – see [Coding rules](#coding-rules).
2. Reads the object it changes (`tc_plc_read`).
3. Writes:
   - `tc_plc_write` changes an object: single passages (`edits`, the normal way for existing code) or the **complete**
     declaration and/or implementation part (new or largely rewritten code).
   - `tc_plc_create` creates an object. `kind` is one of `folder`, `program`, `function`, `function_block`, `dut_enum`,
     `dut_struct`, `dut_union`, `dut_alias`, `gvl`, `interface`, `method`, `interface_method`, `property`,
     `interface_property`, `property_get`, `property_set`, `action`, `transition`. Language: ST (default), IL, SFC, FBD,
     CFC, LD. For methods, `parentPath` is the FB.
4. Checks with `tc_check` once after all changes and fixes errors until 0 compiler errors remain.
5. Saves with `tc_save`.

### Implementing an interface in one step

*"Create FB_Robot that implements I_Robot."* – `tc_plc_create kind=function_block implements=I_Robot` creates the FB with
`IMPLEMENTS` and **all** methods and properties of the interface (including inherited ones via `EXTENDS`, and Get/Set
accessors) as stubs in one call – for project and library interfaces. Several interfaces are comma-separated. The agent
then fills the stubs with `tc_plc_write`.

Properties created with `tc_plc_create` always get Get and Set accessors. `getImplementation` and `setImplementation`
set their code directly.

### Seeing the change before it is made

Add *"show me the diff first"* or *"don't change anything yet"*. The agent then calls `tc_plc_write` / `tc_plc_create`
with `dryRun=true` and shows you a diff (or what would be created). Nothing is written until you say so.

In **propose mode** (`TCAGENT_MODE=propose`) this is enforced: code changes always come back as a diff and every other
change is blocked. See [Safety and guardrails](#safety-and-guardrails).

### Check versus build

| | `tc_check` | `tc_build` |
|---|---|---|
| What it is | "Check all objects" | Real build of the solution |
| Finds errors in unused POUs | yes | no – unused POUs are not compiled (use `checkAll=true`) |
| Produces code and files | no | yes |
| When the agent uses it | after code changes – the default; always **before** a build | before activation/download, for I/O linking (process image), for the build checkpoint of a coding workflow, or when you ask – after a clean `tc_check` |

Results come with file and TwinCAT error code (`Cxxxx`). `tc_check` lists compiler messages only; messages without a
source position (imports, device descriptions) are shown separately and do not count. `tc_build` sums up the repeated
"device … already exists in file …" INFO messages in one line. `tc_build rebuild=true` cleans first.

**Check first, then build:** `tc_check` pre-compiles without generating code and is much faster than a build. The agent
therefore fixes compiler errors with checks and builds only when the check is clean – several build attempts until
0 errors would cost far more time. Coding workflows end with a **build with 0 errors**; when the agent marks that step
done, TcAgent itself runs `tc_check` first and builds only if the check is clean.

`tc_errors` reads the IDE error list, split into compiler/project messages and PLC runtime/TcUnit messages
(`kind=compile|runtime|all`).

When a check or build reports errors, TcAgent appends matching [lessons learned](#knowledge-documentation-and-lessons-learned)
automatically.

### Saving

*"Save everything."* – `tc_save` saves all modified files of the solution (like Ctrl+Shift+S). Until then, tool changes
exist only in the IDE. A good agent saves at the end of a task; ask for it if you want to commit.

### Deleting objects

*"Delete the unused POU FB_Old."* – `tc_delete` removes a child item of the tree. **A backup is written first** to
`<solution>\.tcagent\backup\delete` (PLC objects as PLCopen XML, other items as ProduceXml; the folder is git-ignored).
If no backup can be written, nothing is deleted. **You are always asked before** an object is deleted (unless
`TCAGENT_CONFIRM=off`); the question names the backup file. Afterwards TcAgent saves the TwinCAT project, because
TwinCAT removes the object's file at once and the project file must not keep listing it.
*"Delete all POUs that are not used anywhere."* – the agent collects the candidates first and deletes them with **one**
`tc_delete` call (`paths`): you get **one** card that lists every object, and your answer applies to exactly these objects.
The card and your answer are kept in the chat history like the question cards.
To restore: *"Restore FB_Old from the delete backup"* – `tc_import kind=plcopen` with the backup file; the object goes
back into its original folder.

### Limits

- With single passages (`edits`) the old text must occur exactly once in the declaration or implementation; otherwise
  `tc_plc_write` writes nothing and tells the agent why. Everything outside the passages stays as it is.
- `tc_plc_write` refuses text for graphical bodies (FBD, LD, CFC). SFC chains go through `tc_sfc`.
- Changes in an editor window you currently have open can collide with tool changes. Avoid typing in the same object
  while the agent writes it.

---

## Plain-text ST files

**Good for:** reading and reviewing the whole PLC code as text, diffs in Git, bulk edits in any editor, a committed text
mirror of the project that the pipeline keeps up to date.

### Example prompts

- *"Export the PLC code as ST files."*
- *"I changed st\MyPlc\Axis\FB_Axis.st – take it into the project, show me what changes first."*
- *"Is the st folder still up to date?"*

### What the agent does

`tc_plaintext action=export` writes one `.st` file per POU, GVL, DUT and interface to `<solution folder>\st\<PLC
project>\<folder>\<name>.st` – TwinCAT's declaration and implementation text, the implementation indented by two
blanks; after `END_FUNCTION_BLOCK` the methods as `METHOD … END_METHOD`, properties as `PROPERTY …` with
`GET … END_GET` / `SET … END_SET` and actions as `ACTION A_Reset: … END_ACTION`. Next to the code folders it writes `<PLC project>\references.json` with the
library references of the project (name, version, distributor, namespace).
`action=check` lists files that differ from the project. `action=import dryRun=true`
shows what an import would change; `action=import` takes the files back into the existing project: changed parts are
replaced (Ids kept), new methods, properties, actions and new files are created, **nothing is deleted**. When the
solution is open in the connected IDE the import writes through the IDE (then `tc_save` and `tc_check`).

Without an agent: `TcAgent.exe st export|check|import --solution X.sln` – works on the project files, no IDE; `st import`
is refused while the solution is open in an IDE.

**From the project tree:** right-click in the Solution Explorer – next to TwinCAT's PLCopenXML entries – and choose
**Export ST …** or **Import ST …** (TcAgent saves the solution first):

- on **one object** (POU, GVL, DUT, interface, or a method of it): a Save or Open dialog for one `.st` file;
- on a **folder or the PLC project**: a dialog with the objects below it as a tree with check boxes and their state
  (changed, new, unchanged) and the text folder (default `<solution folder>\st`, **Browse …**) – like TwinCAT's
  PLCopenXML dialog. Import checks only the changed and new files.

Before an import TcAgent shows what changes per object; **Import** writes it through the open IDE: only the changed
parts are replaced, new methods/properties/actions and new objects are created, nothing is deleted, other objects are
not touched. The project is not saved afterwards – look at the changes, then save and build. Handy when a script
changed only some `.st` files. The agent never sees these dialogs – it uses `tc_plaintext` with `only`.

### Details worth knowing

- Keep the implementation indented by two blanks (the declaration is not indented) – that is how the import tells
  them apart; trailing blanks removed by an editor do not matter.
- SFC, LD, FBD and CFC bodies are not text: the file shows `// @implementation SFC - not plain text, kept as it is in
  the project`, the body stays untouched (ST actions of an SFC chart are normal `ACTION` blocks).
- Renaming or moving objects through the files is refused; delete objects in TwinCAT (`tc_delete`).
- Only a part: `--only POUs\Motors,GVL_Main` (tool: `only`) limits export, check and import to these folders/objects.
- Format, rules and exit codes: [PLAINTEXT.md](PLAINTEXT.md).

---

## Formatting ST code

Open a POU, method, property, action, DUT or GVL and press **Ctrl+Alt+F** (or **Tools > Format ST code (TcAgent)**): TcAgent
formats the declaration and the implementation - indentation, case of keywords, spacing, aligned declarations, blank lines,
long calls, brackets in conditions. Unsaved changes are included, **Ctrl+Z** takes it back. It never changes what the code
means: a safety net compares the code before and after, and a part it cannot read stays as it is. To format on every save
(Ctrl+S, Save All, closing a changed window with Save), switch on **Format when saving** in the formatter settings (`editor.format-on-save`).

Every rule can be set in `formatting.json` on the knowledge levels (company, team, platform, project - a level can lock
rules); **Tools > Formatter settings (TcAgent) ...** shows each rule with a live preview of what it does and saves the changed
ones, and **Wish a rule or feature ...** opens a GitHub issue with the example. Sections stay untouched between
`// tcagent-format: off` and `// tcagent-format: on`. Every rule with an example before and after:
[FORMATTER_EXAMPLES.md](FORMATTER_EXAMPLES.md). Rules, profiles and configuration:
[FORMATTER.md](FORMATTER.md).

## Inline-Logic-View: conditions as a logic diagram

Put the cursor into a condition - an IF, ELSIF, WHILE, UNTIL, a boolean assignment or a boolean input of a call (`Execute := NOT Run AND Power.Status`), or select one - and press
**Ctrl+Alt+B** ("conditionHotkey" in `chat-backends.json`). The **Inline-Logic-View**, a small popup at the code, shows it as a logic
diagram:

- the sub-conditions as a list with a lamp, the name and the comment of the declaration (for a comparison its values),
- gates `&`, `≥1`, `=1` with right-angled lines, NOT as a dot at the input,
- online everything that is fulfilled turns **green** - the lines, the gates and the result; what is not fulfilled stays
  in the text color, what cannot be read is grey and dashed. The line on top says the result and **what is missing** for
  TRUE (the shortest ways first).

The values are read over ADS every 500 ms from the instance chosen in the popup (the instances of the POU in the project
are found; the last one used is remembered). Each variable is followed to where it really is: inherited (also from a base
in a library), `THIS^`/`SUPER^`, a reference, a pointer (checked for 0 first), an array index (read first), a GVL.
Interface members, properties (code, not memory: ADS has no reliable value of them), method locals, `VAR_TEMP` and calls are
never read - the popup says why. It only reads, on any target. ⏸ freezes the values, 📌 keeps the popup open, Esc closes.
Without a running PLC it shows the structure. A large condition gets scroll bars; a click on a gate folds its branch into
one row (a click on the row opens it again), **⊟** folds every fulfilled branch at once. A click on a sub-condition opens its
history in the Inline-Scope.

<p><img src="img/guide/inline-logic-view.png" width="744" alt="Inline-Logic-View of a nested IF condition, online"><br><sub>The Inline-Logic-View of a nested IF online: fulfilled operands and lines green, a dashed gate cannot be read yet, the line on top says the result.</sub></p>
<p><img src="img/guide/inline-logic-view-code.png" width="744" alt="The same IF in the TwinCAT online view"><br><sub>The same condition in the TwinCAT editor online - the popup shows which part decides.</sub></p>

### Condition window: rewrite it, truth table

**⤢** in the Inline-Logic-View (or **Tools > Rewrite condition (TcAgent) ...** with the cursor in a condition) opens the
condition window with three tabs:

- **Rewrite** - the rewrites that mean exactly the same: NOT inward (De Morgan), NOT inward with the comparisons turned
  (`NOT (a < b)` → `a >= b`), NOT outward, simplify, write out in full, `= TRUE` / `= FALSE` uniform or removed. Before and
  after stand side by side in the look of the editor, laid out with the formatter rules of the project. Every rewrite is
  **proven**: all combinations of the sub-conditions give the same result, and the code for the editor is read again and
  checked. **Apply** replaces the condition in the editor in one step - **Ctrl+Z** takes it back. Comments inside the
  condition are not in the rewrite (the window warns). A condition with a call is never simplified, one with `AND_THEN` /
  `OR_ELSE` never rewritten; turning a comparison is exact for whole numbers, enums and BOOL - for REAL only a value that is
  not a number (NaN) would compare differently, the window says so. In online mode the editor is read only: log out first.
- **Truth table** - when the condition is TRUE, one row per group (`–` = any value), or every combination (up to 10
  sub-conditions). Opened from the Inline-Logic-View online, the combination of now is marked. **Copy table** puts it on
  the clipboard with tabs, for Excel or a test plan.
- **Sub-conditions** - each one with its value now and where its variables come from.

<p><img src="img/guide/condition-window.png" width="744" alt="Condition window, tab Rewrite"><br><sub>NOT inward with the comparisons turned: before and after, proven over all 128 combinations, Apply writes it into the editor.</sub></p>
<p><img src="img/guide/condition-window-table.png" width="744" alt="Condition window, tab Truth table"><br><sub>When it is TRUE: one row per group, the combination of now marked.</sub></p>
### Inline-Scope: the history of a variable

**Alt+click** any variable in the code ("scopeClick" in `chat-backends.json`: Alt, Ctrl+Alt or off), put the cursor on one and press **Ctrl+Alt+T** ("scopeHotkey"), or click a
sub-condition in the Inline-Logic-View. The **Inline-Scope**, a small popup, shows how the value changes in a tall chart with a value axis: BOOL as a step, numbers as a line with
their range, enums as steps with their names; **+ Variable** adds more, one below the other.

- **Time axis:** 5 s, 30 s, 1 min, 5 min, 10 min, and the mouse wheel zooms in between (1 s to 10 min). ⏸ freezes it; then
  dragging moves back through the last 10 minutes.
- A **cursor** under the mouse shows the time and every value; below: current, min and max.
- **Copy CSV** puts the samples of the visible time on the clipboard.
- A formal parameter of a call (`Override` in `Power(Override := 100.0);`, also an output `Done => x`) is the parameter of
  the called instance (`Power.Override`); the variable after `:=` stays its own variable.
- The variable is followed to its ADS path like in the Inline-Logic-View (inherited, reference, pointer, index, GVL); the
  instance is chosen in the popup. The values are read every 20 ms (`TcAgent.exe watch`), only read, on any target.

<p><img src="img/guide/inline-scope-code.png" width="744" alt="Alt+click on a variable in the TwinCAT editor"><br><sub>Alt+click on <code>fDemoSine</code> in the editor ...</sub></p>
<p><img src="img/guide/inline-scope.png" width="744" alt="Inline-Scope of a sine signal over 5 seconds"><br><sub>... opens the Inline-Scope: the value over the last 5 s with its value axis, below the current value, min and max.</sub></p>

The agent has the same as `tc_condition`, the command line as `TcAgent.exe condition --text "IF …"`: the sub-conditions,
when the condition is true, and rewrites that mean exactly the same - De Morgan, comparisons turned, simplify, write out
in full, `= TRUE` uniform - each proven over every combination; `--layout` gives each rewrite as the code for the editor.

## Coding rules

**Good for:** making every agent – whatever client – write code in your conventions (names, comments, structure,
formatting).

### Where the rules come from

TcAgent reads Markdown files from several levels – one file per topic in a folder `coding-rules\` (the former single
file `coding-rules.md` is read too) – and concatenates them. Later levels take precedence on conflicts:

| # | Level | Folder | Applies to |
|---|---|---|---|
| 1 | company | `TCAGENT_COMPANY\coding-rules\` (a network share or Git repository; `TCAGENT_RULES` still works) | every project of the company |
| 2 | user | `%LOCALAPPDATA%\TcAgent\coding-rules\` | you personally, every solution |
| 3 | team | `TCAGENT_TEAM\coding-rules\` (a shared folder or Git repository of your team; several teams separated by `;`) | everybody in the team |
| 4 | platform | `<company or user>\platforms\<name>\coding-rules\` | every project built on that automation framework |
| 5 | project | `<solution>\.tcagent\coding-rules\` | this solution – shared via Git |

- A later level **replaces** a file with the same name (`naming.md` of the project replaces `naming.md` of the
  platform); files with different names all apply.
- The **platform** of a project comes from `.tcagent\config.json` or is detected from its libraries; if that is
  ambiguous, the agent asks you and stores the answer.
- A file marked `tcagent-locked` (for example the mandatory naming rules of a framework) cannot be replaced or switched
  off by a later level. A personal file marked `tcagent-force` stays even against a platform file – the agent asks you
  before it adds such a rule.
- `tc_knowledge` shows which file applies and why (*"Which coding rules apply here?"*), switches a file off for you or
  the project without changing it, and splits a former single file into one file per topic.
  Details: [KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md).

Overall precedence: your explicit instruction in the chat > project rules > platform rules > team rules > personal rules > company
standard. If a rule contradicts your request, the agent points it out briefly and follows you.

Start from the template [coding-rules.example.md](coding-rules.example.md) (`///` header comments, `CASE` over an enum,
TcUnit suite per FB …). Keep it short – every rule costs context in every session.

### Naming style: with or without prefixes

Whether the agent gives **new** names type prefixes (Hungarian notation) is a setting of its own, not a coding rule:

| Value | New names look like |
|---|---|
| **As in the project** (`auto`, default) | whatever most existing names of the PLC project use. TcAgent counts the names of POUs, DUTs, GVLs and their variables (70 % or more decide; system names such as `FB_init` or `MAIN` do not count). With a mixed or almost empty project the agent asks you once and saves the answer in the project. |
| **Without prefixes** (`plain`) | `MotorFB`, `AxisStateEnum`, `Speed`, `Ready`, `Timer` – function blocks end in `FB`, enums in `Enum` |
| **With prefixes** (`prefixed`) | `FB_Motor`, `E_AxisState`, `ST_Data`, `GVL_IO`; `fSpeed`, `bReady`, `nCount`, `stData`, `fbTimer` |

- Set it in **Tools > TcAgent settings > Code style** (`TCAGENT_NAMING_STYLE`) for all your projects, or per project in
  `.tcagent\config.json` (`"namingStyle": "plain"`, versioned with Git) – the project wins. The agent can save the
  project value for you (`tc_coding_rules_add namingStyle=plain`) after asking.
- `tc_coding_rules` shows the effective style and where it comes from (for `auto` the count with examples); on the
  command line `TcAgent.exe naming --solution <sln> [--json]` (JSON: `style` = `plain`/`prefixed`/`auto`, `undecided`,
  `source`, `project`, `user`, `detected`).
- **Existing names are never renamed** because of the setting – only new or changed identifiers follow it. A rename to
  the other style only on request (`tc_refactor`). Names given by TwinCAT, IEC or libraries stay (`FB_init`,
  `bInCopyCode`, `F_TRIG`, `TcUnit.FB_TestSuite`).
- TcUnit: the enable bools are `RunSuite` / `Run_<TestMethod>` without prefixes and `bRunSuite` / `bRun_<TestMethod>`
  with prefixes. The TcUnit window and `tc_test_run` recognize both; `tc_test_skeleton` follows the existing suites, then
  the naming style.
- Your coding rules win in the details (for example a company prefix table with `i` instead of `n`).

### How they are applied

- The agent calls `tc_coding_rules` once per session before the first `tc_plc_write`, `tc_plc_create` or
  `tc_refactor action=apply`. **If it forgets, TcAgent rejects that first write once and returns the rules instead**
  (the "rules gate"; `TCAGENT_RULES_GATE=0` switches this off).
- The rules apply to everything new: variables, comments, method names, generated tests – also in code that is only
  extended. Untouched code is not reformatted; the agent offers `tc_refactor` for that.
- `tc_refactor` and `tc_sfc` (step comments) follow the rules too.
- Without any rules ("No coding guidelines defined") the agent uses the [naming style](#naming-style-with-or-without-prefixes)
  and the style of the existing code, and asks before introducing a convention of its own.

### Skills: how a kind of task is done

Coding rules say what the code must look like; **skills** say how a kind of task is done. They use the open Agent Skills
format (a folder with `SKILL.md`), so every agent CLI understands them, and come from the same levels as the rules:

- **Built-in:** `requirements-interview` (clarify a machine function before code – one question at a time, with a
  recommended answer, ends with a short specification), `plc-debugging` (cause before fix, measured online),
  `plc-code-review` (static risks, rules and a TwinCAT checklist, standards and requirement separately, findings with location),
  `plc-spec-review` (logic against the requirement before the first test), `plc-fix-compile` (compiler errors with a limit of rounds),
  `plc-alarm-diagnosis` (likely fault from an alarm export), `plc-traceability` (requirement, code, test as a table), `plc-multi-review`
  (several separate views), `plc-st-patterns` (8 patterns that compile), `plc-st-semantics` (where compiled
  ST still fails at run time), `plc-sfc-step-chain` (build and restructure SFC step chains), `plc-skill-authoring` (write and test your own),
  `plc-retro` (what would make the next session better).
- **Built-in workflows:** `new-feature`, `bug-fix` (a signal that shows the fault, proven cause, fix, the same signal good),
  `safe-activation` (changes, backup, your release, load, check of the state), `online-change` (risks first, then your release),
  `refactoring` (tests before and after), `library-update` (compare interfaces, check usages), `io-commissioning` (signal by signal,
  with a record; outputs only with your release), `project-review` (the whole project: checks over everything, deep reviews of
  at most 10 hotspots, a report with a traffic light per area; prompt `/review-prj`).
- **Your own:** `<level>\skills\<name>\SKILL.md` on the company, user, platform or project level – or by talking:
  *"Save this procedure as a skill for the project."* (`tc_skills action=add`, after you agreed).
- The agent sees the list with the coding rules and loads a skill when the task fits (*"Review the changes of today"* →
  `plc-code-review`). `tc_skills action=list` shows them; the general ones (built-in, company, user,
  team) are also copied into the skill folders of the agent CLIs – by the client setup and whenever the TcAgent server
  starts (only what changed; an edited copy is restored – change the source instead).

### Skills and rules from Git repositories

Skills, workflows, coding rules, risk rules and lessons can come from Git repositories – an open skill collection, your
own repository, or a shared team, platform or company repository:

- *"Add the repository https://… as a skill source"* → `tc_sources action=add`. *"Which skills does it have for tests?"*
  → `action=search query=test`.
- *"Install the skill tcunit-tdd for me"* → `action=install item=<source>/tcunit-tdd` (`scope=project` for the whole
  team via the project repository). TcAgent shows the license, the files and any scripts and asks you. MIT, Apache,
  BSD and ISC are taken over with their notice; source-available or unlicensed items are refused.
- What was installed is pinned in `skills.lock.json` of the level (commit and checksum). `action=status` shows what is
  changed locally or newer in the source, `action=pull` updates after asking, `action=diff` shows the changes.
- **Changed it yourself?** *"What did I change in tcunit-tdd?"* → `action=changes`. *"Take the new version of the source
  but keep my changes"* → `action=merge` (preview first, then after asking; conflicts are marked). *"Propose my change to
  the source"* → `action=propose` prepares a branch and a patch; you push it in the knowledge window (Sources > Propose).
- **Adapt without copying:** an own skill with `metadata.tcagent-extends: <skill>` adds TwinCAT parts to a general skill;
  the agent sees the original first, then your additions. Updates of the original keep working.
- *"Move the skill driver-fb up to the platform"* → `action=promote item=skills/driver-fb scope=platform:<name>` – after
  the check for project and machine names; `scope=company` makes a commit on a new branch of the company repository
  for a pull request (never pushed).
- **Pipeline:** `TcAgent.exe sources sync --solution M.sln` restores every pinned item exactly at its commit;
  `--dry-run` only checks (exit code 1 if something differs). `TcAgent.exe sources status` lists them.

### Workflows: how a kind of task is always done

A **workflow** is a fixed sequence of steps with checkpoints, e.g. the built-in `new-feature`: clarify the requirement
(skill `requirements-interview`) → change plan (you agree) → code → `tc_check` until clean → **build with 0 errors**
(checkpoint) → tests (if there are any)
→ review (skill `plc-code-review`) → save and summary. *"Add a start delay to the conveyor, use the new-feature
workflow."* – or the agent starts it itself when the task fits.

- A step marked `(requires: spec-ok)` comes before the code: the agent interviews you, and TcAgent then asks you to confirm the
  specification or to skip it. No PLC code is written before your answer.
- A step marked `(requires: build-ok)` or `(requires: check-ok)` is a **checkpoint**: TcAgent does not let the agent
  continue until it holds, and it cannot be skipped – when the agent says the step is done, TcAgent runs `tc_check` itself
  and, for a build checkpoint, `tc_build` only after a clean check. Other steps can be skipped
  when they do not apply. The summary at the end lists the objects that were changed.
- Own workflows: `<level>\workflows\<name>\WORKFLOW.md` (same levels as the rules), steps as a numbered list.
- **Always, with or without a workflow:** `tc_activate` builds first and refuses to activate with build errors.
  Saving is always allowed, also with errors.

### Adding a rule by talking

- *"Remember: step sequences always as CASE over an enum."*
- *"From now on, internal variables start with an underscore."*
- *"Always do it like this in every project: `///` comments above the variable, in English."*

The agent phrases one general sentence and calls `tc_coding_rules_add` (`scope=project` by default, `personal` for "always,
everywhere"; optional `section` such as Names, Structure, Formatting). With `dryRun=true` it shows the entry first. If it
is unclear whether you mean "always" or "in this project", it asks. It tells you what it added and to which file.

TcAgent **never changes or removes** existing rules – edit the file yourself for that. No passwords, customer secrets or
temporary notes belong in rule files.

---

## Library APIs

**Good for:** using library function blocks correctly – the agent looks up the real interface instead of inventing one.

### Example prompts

- *"Which inputs and outputs does MC_MoveAbsolute have?"*
- *"Show me all MC_Move blocks in Tc2_MC2."*
- *"What methods does FB_AxisTask of MyLibrary have? It's a compiled library."*
- *"Which libraries are referenced, with resolved versions?"*
- *"Add Tc2_Utilities to the PLC project."*

### What the agent does

- `tc_lib_signatures library=Tc2_MC2` returns the outline – one line per FB/function/type with EXTENDS and the number of
  inputs/outputs. `filter=MC_Move` narrows it.
- `tc_lib_signatures library=Tc2_MC2 symbol=MC_MoveAbsolute` returns the interface as an ST declaration, including
  inherited inputs/outputs across the whole chain, methods with parameters (`symbol=FB.Method` for one method), struct
  fields, enum values and doc comments. This works for **compiled third-party libraries** too.
- The version defaults to the one resolved in the project, otherwise the newest installed. `version=...` selects
  another, `refresh=true` regenerates the cache, `source=doc` is an alternative export as fallback.
- `tc_plc_references` lists the library references of the PLC projects with resolved version and vendor, including
  placeholders; `installed=true` adds the libraries installed in the repository.
- `tc_plc_library_add` adds a reference on the `...^References` node (library, version or `*`, vendor).

For placeholders, repositories, installing and freezing versions see `tc_library` in
[Projects, files, libraries and packages](#projects-files-libraries-and-packages).

### Limits

- `tc_lib_signatures` needs the VS extension.
- The first export of a large library runs on the IDE's UI thread and can freeze Visual Studio for a few seconds
  (possibly a yellow "stopped responding … TcAgentBridge" bar – do not disable the extension). After that the result
  is cached in `%LOCALAPPDATA%\TcAgent\libcache\`.

---

## SFC step chains

**Good for:** reading, writing and maintaining sequential function charts as text – steps, actions, transitions,
alternative and parallel branches, jumps; systematic renumbering, step comments and SFC flags.

### Example prompts

- *"Show me the step chain of FB_Sequence."*
- *"Add a step S_Clamp between S_Feed and S_Drill with the transition bClamped."*
- *"Create a new SFC block FB_PickPlace with steps Init, Pick, Place and an error branch."*
- *"Renumber the steps of FB_Sequence as N010, N020, … – show me the table first."*
- *"Renumber only N020 to N070."*
- *"Write meaningful comments for all steps."*
- *"Enable SFCInit and SFCReset for FB_Sequence."*

### The text format

```
STEP Init INITIAL
  ACTION N A_Init
TRANSITION bStart
STEP Run
ALTERNATIVE
  BRANCH
    TRANSITION bError
    STEP Error
    TRANSITION bAck
    JUMP Init
  BRANCH
    TRANSITION bDone
    STEP Done
END_ALTERNATIVE
TRANSITION TRUE
JUMP Init
```

Under a step, `EMBEDDED <action>` names an embedded step action (main/entry/exit, for example `_aN010_active`) and
`COMMENT <text>` the step comment. An `EMBEDDED` name the step does not have yet becomes the step's embedded active
action: TcAgent creates the action if it is missing (or turns an existing plain action into an embedded one) and links it
to the step – no work in the IDE. Its code comes with `actionCode={"_aN010_active": "..."}` in the same write, or
afterwards with `tc_plc_write`. A transition line holds an ST condition (`bDone AND NOT bError`) or the name of a
transition object.

### What the agent does

| You want | Tool call |
|---|---|
| Read the chain | `tc_sfc action=read` – chain, actions with qualifiers, transitions, branches, jumps, plus the action/transition objects with their code |
| Change the chain | `tc_sfc action=write chain=...` – replaces the whole chain |
| See the raw PLCopen body | `tc_sfc action=xml` |
| New SFC POU | `tc_plc_create language=SFC`, then actions (`kind=action`) and transitions with code (`kind=transition`), then `tc_sfc action=write` |
| Renumber | `tc_sfc action=renumber` (always `dryRun=true` first) |
| Step comments | `tc_sfc action=comments` |
| SFC flags | `tc_sfc action=flags` |

Afterwards the agent runs `tc_check`.

### Renumbering

`action=renumber` renames steps to `<prefix><number>`: `start`, `step` (default 10), `digits` (default 3 → `N010`),
`prefix` (default: the existing one). `order=chain` (default) uses the order of `action=read`; `order=main` numbers the
main sequence first, then each branch. `steps=N020,N030` or `steps=N020..N070` limits it to marked steps.

What follows the rename: `JUMP` targets, step references in transition conditions and in the code of the POU's
actions/transitions (`N010.t` → `N020.t`, all at once so swapped numbers stay correct), and embedded step actions
(`_aN010_active` → `_aN020_active`, only if exactly this step uses the action and the new name is free – otherwise the
result says why). Comments, times and entry/exit actions stay. **References from outside the POU** (`fbSeq.N010.x`) are
listed and block the write; `force=true` is used only after asking you, and you fix those references afterwards. The dry
run shows the old → new table and the new chain.

### Step comments

`action=comments` without values lists every step with its comment and embedded actions plus your coding rules, so the
agent can propose comments. It then sets them with `comments={"N010": "Wait for part present"}` (empty text removes
one). If your rules require English and a comment looks German, it is refused; `force=true` only after asking you.

### SFC flags

`action=flags` shows `SFCInit`, `SFCReset`, `SFCQuitError`, `SFCPause`, `SFCError`, `SFCTrans`, `SFCErrorStep`,
`SFCErrorPOU`, `SFCCurrentStep`, `SFCTip`, `SFCTipMode`, `SFCEnableLimit`, `SFCErrorAnalyzation`,
`SFCErrorAnalyzationTable` with Use/Declare and whether the variable is declared. `flags={"SFCInit": true}` enables
them **and makes sure the variable is declared** (Declare=true, or `SFCInit : BOOL;` added to the first `VAR` block –
the result says which), so the build does not fail with "SFC flag variable 'SFCInit' is not defined". `UseDefaults` is
switched off, otherwise the POU would ignore its own flags.

### Duplicate on copy

New steps written by `action=write` get the step property "Duplicate on copy" (copying a step in the editor then copies
its embedded actions instead of referencing them). `duplicate=all` switches it on for existing steps too, `duplicate=none`
keeps the TwinCAT default. `action=read` lists which steps have it.

### Rules and limits

- Steps and transitions alternate. `ALTERNATIVE` follows a step and every branch starts with a `TRANSITION`.
  `PARALLEL` follows a transition and every branch starts with a `STEP`. The chain ends with `TRANSITION` + `JUMP`.
- Step names become variables of the POU (`S_Move.x`). Never name a step like a variable, action or keyword (`Move`,
  `Error`, `Done`) – use `S_Init`, `S_Move` …
- Writing works through PLCopen XML export/import: the POU is re-created in its folder, and the previous version is
  restored if TwinCAT rejects the chain.
- Keep `EMBEDDED` and `COMMENT` lines when writing, also when renaming a step. A write that would detach embedded actions
  is refused unless `force=true`.
- A step gets at most one new embedded action per write, and it becomes the step's active action; entry and exit actions
  are still added in the IDE. The action must not be named like a step and not be used in an `ACTION` line as well.
- Graphical action objects (FBD/LD/CFC) and embedded step actions are shown as such, not as empty. The agent must never
  delete them because they "look empty" – and if anything is deleted, `tc_delete` keeps a backup.

---

## Refactoring names and comments

**Good for:** cleaning up code you marked or clicked – meaningful names and missing comments – with **every change
confirmed by you**.

### Example prompts

- *"Add comments to the variables of this FB."* (FB open in the editor)
- *"Suggest better names for the selected variables."*
- *"Refactor the comments of E_AxisState."*
- *"Document the declaration of FB_Axis – but don't rename anything."*

### What happens

1. `tc_refactor action=analyze` (target = `selection`: the marked range or the object open/clicked in the editor –
   method, FB, function, struct, enum – or a name/tree path) returns numbered code, declarations with comments, your
   coding rules and findings: missing comments, unclear names, and **external use** (callers/ADS, I/O `AT %`,
   TcLinkTo, persistent/retain, HMI files).
2. The agent proposes changes: comments where missing (meaning, unit, range), new names only where a name is really
   unclear, following your naming rules.
3. `tc_refactor action=apply changes=[...]` asks you **per change**: **Apply / Apply all / Reject / Cancel** – a card
   in the TcAgent Chat while the chat is working, otherwise a dialog in Visual Studio or your client's question dialog.
   The card shows the old and the new name, the reason, the affected objects and a warning set apart, and the change as a
   colored comparison with line numbers per object; a click on the name of an object opens it at the changed line.
4. The agent runs `tc_check` afterwards.

   <img src="img/chat/refactor-card.png" width="460" alt="Card in the TcAgent Chat: rename a function block, the comparison of the declaration, Apply / Apply all / Reject / Cancel">

Comments go as `// ...` on the declaration line or `/// ...` above (as your rules say). Renames are whole-word edits
outside strings and comments in the object (and its members/derived FBs for FB variables) and – for names visible
outside – in every object of TwinCAT's cross references (needs the VS extension). SFC transition conditions and embedded
code are renamed too. `dryRun=true` shows all edits as diffs.

### If you take your time

`apply` runs as a background job. If you have not decided every change within `waitSeconds` (default 45,
`TCAGENT_JOB_WAIT`), the call returns *"Still waiting for the user's decisions – k of n done"* with a job id, and the
dialog stays open. The agent then calls `tc_refactor action=result job=<id>` until the final report arrives. It must not
call `apply` again for the same changes.

### Safeguards

- Only on request, only for what you marked or clicked.
- Rejections are respected. I/O-linked, persistent and HMI-bound names are not renamed without a strong reason.
- An object that changed after its change was planned is not overwritten (that change is reported as failed).
- Only one apply job runs at a time; the last 5 jobs are kept in memory (not across a TcAgent restart).

---

## Reviewing agent changes

When an agent changes code, you decide what stays - like agent edits in VS Code. The code is already in the project:
**Accept** keeps it and marks it as reviewed, **Reject** takes it out again and puts the old code back.

### In the ST editor

The lines the agent changed are tinted green. Each changed block has a small bar at its top right:

| Button | What it does |
|---|---|
| **New** | The code as the agent left it (the default). |
| **Old** | Shows the code before the agent in its place, in red (display only). Greyed out when there was nothing before. |
| **⇆** | Opens the block side by side in the window **TcAgent Changes**. |
| **✓** | Accept: the code stays. |
| **✕** | Reject: the old lines come back. |

<p><img src="img/changes/editor-overlay.png" width="1000" alt="ST editor: an agent change tinted green with the bar New, Old, compare, accept, reject"></p>

`TCAGENT_CHANGES_OVERLAY=0` (Settings > Gates and confirmations) switches the editor part off; the window stays.

### The window TcAgent Changes

**View > Other Windows > TcAgent Changes**, the **Agent changes** icon in the chat's status row, or the **Overview** pill
in the bar above the chat input. The window opens by itself (without taking the focus) when an agent changes another
object (`TCAGENT_CHANGES_WINDOW`).

<p><img src="img/changes/chat-bar.png" width="470" alt="The TcAgent Chat after a change: the bar above the input with 1 object changed, Overview, Accept all and Reject all"></p>

<p><img src="img/changes/window-side.png" width="1000" alt="TcAgent Changes: the changeset with its question and the changed object on the left, the old and the new code side by side on the right"></p>

- **Structure** (left): the changed objects in the project structure, with the Solution Explorer icons and the open
  changes per object and folder (`-5 +10`, *new*). Methods appear below their function block. Clicking an object or a
  folder shows only that; clicking it again shows everything. While you scroll the code, the object in view is marked
  in the tree (a bar on the left), without selecting it. ✓ / ✕ appear on the row under the mouse or the selected row;
  right-click a folder to accept or reject it as a whole.
- **The code** (right), in two views (the switch top right):
  - **Side by side**: old code left, new code right, rows aligned like a merge tool, ✓ / ✕ per change in the middle,
    long unchanged parts folded.
  - **Below each other**: diff blocks, old lines red with `-`, new lines green with `+`, three context lines around.
  The object head (**Compare**, **Accept**, **Reject**) and the block buttons stay at the visible right edge when you
  scroll sideways. **Compare** shows the whole object before the agent and now in the compare window of the IDE; the
  object name opens it in the editor.
- **Single lines**: the mouse on a changed line shows ✓ / ✕ over its line number - accept or reject only that line.
  Right-click a line for the same and for copying the line, the old lines or the changed lines of the block.
- **Accept all** / **Reject all** in the toolbar decide every open change; **Show reviewed** also shows what was
  decided in the last 7 days, and a rejected change can be applied again from there.

<p><img src="img/changes/window-list.png" width="1000" alt="TcAgent Changes in the view Below each other: diff blocks with old lines red and new lines green"></p>

### Changesets: one per question

Every question you send in the TcAgent Chat is its own **changeset**. When you ask two things one after the other
without accepting in between, the tree shows two nodes at the top: the number of the question in the chat (a new chat
starts at 1 again), the time, the number of objects, ✓ / ✕ for the whole changeset, and your question below. Each
has its own project structure, and the second one shows only what the second question changed. Rejecting an earlier
changeset while a later one changed the same objects rejects the later one first, after asking. Badges of earlier
chats are grey. Other clients (Claude Desktop, Claude Code in a terminal, Copilot) get one changeset per session,
without a number.

### Actions: every decision, and undo

The tab **Actions** beside **Structure** lists every accept and reject in order - line, block, object, folder,
changeset or all, also the ones made in the editor and in the chat bar - each with the badge of its changeset. The
newest decision of a changeset shows on the right what the question cost, with its tokens (Σ: the sum, when one decision
covers several changesets) - so the cost stays visible after the review; details are in the tooltip. The
mouse on a row shows **↶**: it takes that decision back; **↶** in the toolbar takes back the newest one. Undoing a
reject puts the agent's code back in. Undo is refused when the code or the change was edited since; later decisions on
the same objects go back with it, after asking. Selecting a changeset in the tree fades the rows of the others.

<p><img src="img/changes/actions-cost.png" width="366" alt="Tab Actions: every decision with its time and the badge of its changeset, on the right cost and tokens of the question, once with the sum of three changesets"></p>

The tab **Git** (*Coming soon*) only says what it is going to do: prepare a commit from the decided changesets.

<p><img src="img/changes/git-tab.png" width="400" alt="Tab Git with the Coming soon pill and what the tab is going to do"></p>

### What a reject does, and the safety net

- **ST text** goes back per block (or per line), and only while those lines still read as the agent left them. Lines
  you edited after the agent are orange: Reject is refused there, so your edit is never overwritten.
- **New objects** are deleted again (with a backup), **deleted objects** come back from their backup, **SFC chains and
  configuration** go back as a whole.
- Reject all works object by object; TwinCAT has no transactions, so if one object fails the others are still done.
  Before the first change of each agent session TcAgent exports the whole PLC project as a checkpoint
  (`.tcagent\changes\checkpoints`, the last 10 kept; `TCAGENT_CHANGES_CHECKPOINT`).
- The decisions do not run `tc_check` each: once every change is decided, the window runs one `tc_check` and shows its
  result in the status line.
- The agent learns what you rejected with its next tool result. Everything is stored in `<solution>\.tcagent\changes`
  (excluded from Git); `TCAGENT_CHANGES=0` stops recording. From the command line: `TcAgent.exe changes`.

## Tests with TcUnit

**Good for:** writing TcUnit tests and reading their results.

### Example prompts

- *"Write a TcUnit test suite for FB_ConveyorControl."*
- *"Run only the tests of FB_Motor_Test."*
- *"What did the last TcUnit run report?"*
- *"Which tests failed, and why?"*
- *"Show me only the compiler errors, not the TcUnit messages."*

### What the agent does

- Writing tests is ordinary code work ([Writing and changing code](#writing-and-changing-code)): test suites are FBs that
  `EXTENDS TcUnit.FB_TestSuite`, instantiated in a program that calls `TcUnit.RUN();` cyclically.
- A new suite starts as a generated skeleton (`tc_test_skeleton`): enable bools, a complete test of the initial
  outputs and one test per public method whose assertion fails until the agent has written the expected behaviour –
  the structure is the same every time, the agent spends its effort on the expected values.
- Running them on a target means build, activate, start the PLC
  ([Runtime](#runtime-activate-online-ads)) – each runtime action with your confirmation.
- `tc_test_run` lists the tests of the code (`action=list`) and runs a selection on the local runtime (or an allowed test
  PLC) with results per test – see [TcUnit Tests window](#tcunit-tests-window).
- `tc_test_results` returns the result of the last TcUnit run from the PLC runtime messages: suites, tests, passes,
  failures with test names and messages (only that run – older failures still in the message list are left out).
- TcUnit output appears in the IDE error list as "errors". These are runtime messages, not compiler errors;
  `tc_errors kind=compile|runtime` separates them.

### Recommendations

- Keep `LogExtendedResults` at `TRUE` (TcUnit default) – otherwise JUnit files contain only a summary.
- Keep tests in a separate PLC project or solution so the production PLC never contains test code.
- For automated runs without an AI use `TcAgent.exe test`, `sil` (runtime of the build PC) or `hil` (remote test PLC) –
  see [CI pipeline](#ci-pipeline).
- Write suites with the enable bools `bRunSuite` / `bRun_<Test>` and a `///` description per test – the agent does
  this on its own. Tests written this way run unchanged everywhere and can be selected one by one in the TcUnit
  Tests window.

### TcUnit Tests window

**View > Other Windows > TcUnit Tests** (or **⋯ > Tests** in the TcAgent Chat) – like the Visual Studio Test
Explorer, also in the XAE Shell: tree of PLC project, suite instances and tests read from the code with the columns
Test, Description, Result (colored pills with symbol and word) and Time; a tool bar with words (**Run all / Run selected / Run failed / Stop / Report / ⋯**),
the counters as filters (**All / Passed / Failed / Off**) with a search (Ctrl+F), check boxes to choose the tests (a click
beside them loses nothing), the progress "Running · 12 of 87 · name" and afterwards "✖ 2 failed · 16 passed · 24
switched off · time · target", suites switched off for the run as one line "⊘ switched off (n)", "◐ running · cycle
x/y" for tests over many cycles, and details like the HTML report (expected / actual / message, code, enable bool, Run
again, Copy failure, the last 5 runs, and the **Output** - the runtime messages the test wrote, e.g. with `ADSLOGSTR`);
double-click opens the test method, **Report** makes the HTML test report of the last run. The run builds and activates
only if the code changed (the boot project autostart is never changed - with it off the program is loaded through the
IDE), switches the tests that are not selected off via ADS and leaves TwinCAT in Run mode. The same run for the agent (*"Run only the tests of FB_Motor_Test"*, tool `tc_test_run`) and
on the command line (`TcAgent.exe tcunit list|run`). Runs started elsewhere – by the agent, in the IDE (activate, login,
start), by another client or a pipeline on the same target – appear live in the window as well (it only reads them over
ADS). **Stop** also stops a run the agent started in the chat (the chat then says the run was cancelled); a run started
in the IDE or by a pipeline is stopped where it was started. Use, configuration and how to write tests for it:
[TCUNIT_TESTS.md](TCUNIT_TESTS.md).

### Manual test steps (PLC library TcAgent)

**Operator in the Loop (OIL)** – not to be confused with Hardware in the Loop (HIL, `TcAgent.exe hil`): when a person has to judge what a test did (gripper closed, part placed) or enter a value (a teach position), the test
uses the PLC library **TcAgent** that comes with TcAgent:

- `TcAgent.ManualCheckFB` – title, instruction, optional image and buttons such as `'OK|Not OK|Repeat'`;
  `TcAgent.AssertManual(Check, 'OK')` evaluates the answer.
- `TcAgent.UserInputFB` – up to 8 fields (number with range, unit and decimals; text; selection list; checkbox), checked
  in the dialog; the values come back typed in `Input.Values`, and the test code decides what to do with them.

During a run the step appears as a **modal dialog in Visual Studio** with the remaining time, a comment field and always
**Abort test run**. One step is shown at a time; its time limit counts only while it is on screen. Answer, values,
comment, Windows user and time go into the report (last.json, HTML, JUnit) and the audit log. Only a person answers – no
tool can, and `ads_write` refuses the handshake. When nobody can answer (pipeline, `TCAGENT_CONFIRM=off`,
`TCAGENT_MANUAL=off`) the step ends at once and the test is reported as **manual** (JUnit skipped) – never as passed.

<p><img src="img/tcunit-manual-step.png" width="640" alt="Manual test step in Visual Studio: values to enter, a comment, the time left, Abort test run and OK"></p>

> **Abort test run is a software stop of the test run only – it never replaces the emergency stop of the machine.**

Get the library into a project: *"Make the TcAgent PLC library ready for the test project"* (`tc_library
action=ensure_tcagent`, asks first) or `TcAgent.exe tcunit ensure --tcagent-lib --solution <sln> [--reference] [--yes]`.
Details and an example with a demo gripper: [TCUNIT_TESTS.md, section 11](TCUNIT_TESTS.md#11-manual-test-steps-operator-in-the-loop-oil).
---

## Program documentation

**Good for:** understanding and explaining a whole PLC project – structure, call hierarchy, step chains – and producing
one HTML page you can hand over. The agent's explanations are stored as **project memory** and reused next time.

### Example prompts

- *"Explain how this program works."*
- *"Document the program as an HTML page."*
- *"Which tasks are there, with cycle times, and which programs do they call?"*
- *"Write a short description for every FB and method that has none."*
- *"What did we store about this project last time?"*

### What the agent does

| Action | What it returns |
|---|---|
| `tc_doc action=memory` | The stored overview and explanations – the agent starts here |
| `tc_doc action=outline` | Call hierarchy (task → program → FBs/methods/functions), every object with its description, step chains (SFC and CASE state machines), findings |
| `tc_doc action=pending` | Every FB, method, property, action, function and interface without a comment description or stored explanation, with its code (`max` objects per call, default 15) |
| `tc_doc action=save summaries={...}` | Stores short descriptions without writing the page |
| `tc_doc action=html` | One self-contained HTML page |
| `tc_doc action=risks` | Static risk analysis – see [the next section](#risk-analysis-and-your-own-risk-rules) |

A typical documentation run: `memory` → `outline` → `pending` / `save` until nothing is left → read the important objects
(`tc_plc_read`, `tc_sfc action=read`) → `html` with an `overview` (how the program works: tasks, main sequence, important
blocks, interfaces to hardware) and `summaries` (`{"FB_Axis": "...", "FB_Axis.MoveAbs": "..."}`, keys as in the outline).

### The HTML page

Default location `<solution>\doc\<PLC project>.html` (`file=...` for another). It contains:

- clickable call hierarchy with short descriptions, call graph, inheritance hierarchy (diagram and tree, library base
  classes included), class diagram (EXTENDS/IMPLEMENTS, methods, properties),
- step chain diagrams (SFC and CASE),
- task overview: `task (cycle 10 ms, priority 20) -> programs`,
- findings and the section **Risks**,
- a reference per object: description, explanation, inputs/outputs, calls, used by, code.

Diagrams can be zoomed (buttons, Ctrl+mouse wheel, double click), moved and shown full screen. They use Mermaid, which
needs internet access in the browser; the hierarchy tree works offline.

<p><img src="img/guide/doc-overview.png" width="860" alt="Program documentation: overview with the explanation of the program and the task"><br><sub>The page of the test project: how the program works (written by the agent) and the tasks with cycle time and priority.</sub></p>

<p><img src="img/guide/doc-callgraph.png" width="860" alt="Call graph of the test project"><br><sub>Call graph – task → MAIN → programs and function blocks; zoom with the buttons or Ctrl+mouse wheel.</sub></p>

<p><img src="img/guide/doc-inheritance.png" width="860" alt="Inheritance hierarchy as diagram and tree"><br><sub>Inheritance hierarchy – diagram and tree, library base classes included, with the short description of each FB.</sub></p>

<p><img src="img/guide/doc-chains.png" width="860" alt="SFC step chain FB_SfcTest drawn as diagram"><br><sub>Step chains – SFC and CASE state machines are drawn from the code; "Chain as text" shows the same chain in the tc_sfc format.</sub></p>

<p><img src="img/guide/doc-reference.png" width="860" alt="Reference entry per object"><br><sub>Reference – one card per object: description, explanation, calls, libraries used, used by, code.</sub></p>

### Findings you may see

Unused POUs, very long POUs, global coupling, and task problems: *"PLC project has no task reference – no process image
(tc_task action=assign)"*, task reference without a TIRT task, task without program call, tasks with the same priority.

### Project memory

Explanations are kept in `<solution>\.tcagent\doc-summaries.json` and reused by later runs and by `TcAgent.exe doc` in
the pipeline. Later the agent only needs to pass new or changed ones. The agent is instructed to explain what the code
does, not what it assumes, and to mark uncertainties.

---

## Risk analysis and your own risk rules

**Good for:** a quick static review of the ST code for typical runtime risks – division by zero, unchecked array
indices, pointers, endless loops, multi-task access – extended with **your own rules**, and usable as a pipeline gate.

### Example prompts

- *"Run a risk analysis of the PLC project."*
- *"Show me only the high risks."*
- *"Are there any division-by-zero risks in FB_Dosing?"*
- *"Check from now on that every MEMCPY uses SIZEOF."*
- *"We never want hard-coded AmsNetIds in the code."*
- *"Switch off the magic-number rule for this project."*
- *"Raise the long-code limit to 200 lines."*

### The built-in rules

Besides the rules below, TcAgent ships 11 general rules and 21 agent checks for every project (`risk-rules\twincat-general.md` on the
level built-in): passwords in the code, `__NEW` without `__DELETE`, memory functions without `SIZEOF`, fixed addresses, comparisons of decimals and times, `JMP` and others. Switch single rules off or replace the file
with one of the same name on your level. Two of them are `high`, so `--fail-on high` also fails on them.

`tc_doc action=risks` (options `minSeverity=high|medium|low`, `filter=<object or rule id>`, `max`) runs text-based rules
on the ST code – no compiler. Each entry has severity, object, line (`(decl)` = declaration), rule id and explanation.
Rules only report what they can resolve; unknown identifiers (library constants, enum values) are never reported.

| Rule | Severity | What is reported |
|---|---|---|
| `div-zero` | high/medium | `a / b`, `a MOD b` with a declared variable `b` the object never compares or limits. High for integer/TIME, medium for REAL/LREAL and struct members |
| `array-index` | high/medium | `arr[i]` where `i` is no FOR variable, no constant and never compared or limited. High for writes, medium for reads. Off when the project has `CheckBounds` |
| `pointer-deref` | high/medium | `p^` without `p <> 0` check (high); REFERENCE TO without `__ISVALIDREF` (medium) |
| `loop-exit` | medium | WHILE/REPEAT without EXIT/RETURN whose body never changes the condition |
| `global-multi-task` | high | GVL or PROGRAM variable written from more than one task |
| `output-multi-write` | medium | an `AT %Q` output written in more than one object |
| `unused-var` | low | locals never used, inputs never read |
| `timer-in-method` | high | TON/TOF/TP/R_TRIG/F_TRIG/CTU… in VAR/VAR_TEMP of a METHOD or FUNCTION |
| `timer-conditional` | medium | timer/edge instance only called inside IF/CASE/loops |
| `case-else` | low | CASE without ELSE |
| `magic-number` | low | CASE with 3 or more numeric labels (use an ENUM) |
| `long-code` | low/medium | more than 300 lines (POU) / 150 (method, action, property); more than twice: medium |
| `deep-nesting` | low/medium | nesting deeper than 5 (low) / 7 (medium) |

The findings are text based. The agent is told to verify each one in the code (`tc_plc_read`) before reporting or
changing it. Counts and high risks also appear in the outline, and the full list in the **Risks** section of the HTML page.

<p><img src="img/guide/doc-risks.png" width="860" alt="Risks section of the HTML page"><br><sub>The Risks section of the HTML page: severity, object (linked to its reference), line, rule and explanation.</sub></p>

### Your own risk rules: risk-rules.md

Risk rules work like coding rules – Markdown files, later files win:

| Source | Applies to |
|---|---|
| `TCAGENT_RISK_RULES` (files/folders, `;`-separated) | company |
| `%LOCALAPPDATA%\TcAgent\risk-rules.md` and `risk-rules\*.md` | you personally |
| `<solution>\.tcagent\risk-rules.md` and `.tcagent\risk-rules\*.md` | the project, in Git |

A file has three sections (template: [risk-rules.example.md](risk-rules.example.md)):

- `## Built-in rules` – `- <id>: off | on | severity=high|medium|low | <parameter>=<n>`. Parameters: `long-code`
  `limit` (300) and `memberLimit` (150); `deep-nesting` `limit` (5) and `mediumLimit` (7); `magic-number` `labels` (3).
- `## Rule <id>` – your own text rule: `find` (regex; every match is a finding) **or** `require` (regex that must occur
  in each selected object). Optional `unless` (regex on the statement of the match), `unlessInObject`, `in`
  (impl/decl/both), `kinds` (PRG, FB, FUNCTION, METHOD, …), `objects` (names with `*`/`?`), `comments: keep` (by default
  comments and strings are blanked), `severity` (default medium), `message`, `why`, `enabled: false`. Regexes are
  case-insensitive, `^`/`$` per line, with a 2 s timeout.
- `## Checks` – one sentence per bullet for things a regex cannot decide (for example *"Every state machine has a defined
  error state"*). They come back with the results, and the agent verifies them by reading the code and says so.

### Adding a rule by talking

When you say *"check from now on that every MEMCPY uses SIZEOF"*, the agent:

1. decides whether a regex can find it reliably,
2. builds `find`/`require` plus `unless`/`kinds`/`objects` against false positives,
3. runs `tc_risk_rules action=test` on your project (nothing is saved) and shows you the findings,
4. narrows the rule until the findings are right,
5. saves it after your OK with `tc_risk_rules action=add` (dry run first; `scope=project` unless you mean "always").

<p><img src="img/guide/risk-rule.gif" width="860" alt="Animation: a MEMCPY rule is tested on the project, checked and saved"><br><sub>A new rule in the test project: tested without saving, findings checked in the code, saved after your OK (tool output shortened).</sub></p>

If a regex cannot decide it, the agent saves an agent check with `tc_risk_rules action=check text=...`. Built-in rules are
tuned or switched off only on request: `tc_risk_rules action=builtin rule=long-code setting="limit=200"`.

`tc_risk_rules action=show` (default) lists the files, all rules with their settings, and errors in the files. `show` and
`test` only read; `add`, `builtin` and `check` write the rule file, and an entry that does not parse is refused.

### In the pipeline

`TcAgent.exe doc --solution X.sln --risks --fail-on high` prints the list (with the solution's risk-rules files) and
returns exit code 1 when there are risks of that severity or higher. Errors in rule files are printed as
`RISK RULES ERROR`. See [CI pipeline](#ci-pipeline).

---

## User manuals

**Good for:** a "how to use" manual for function blocks, functions, interfaces and the structs/enums they use – in the
style and format of your own example documents.

### Example prompts

- *"Write a user manual for FB_Axis and E_AxisMode in the style of our example manual."*
- *"Create a manual for everything in the folder POUs^Drivers, as AsciiDoc."*
- *"Write a manual for the selected FB."*

### What the agent does

1. `tc_userdoc action=templates` lists example manuals from `<solution>\.tcagent\doc-templates`,
   `%LOCALAPPDATA%\TcAgent\doc-templates` and `TCAGENT_DOC_TEMPLATES`.
2. `tc_userdoc action=template name=...` returns one. The agent imitates its structure, headings, tables, tone, language
   and format (Markdown, AsciiDoc or HTML). It is an example, not a form.
3. `tc_userdoc action=data objects=FB_Axis,E_AxisMode` (names, tree paths, a folder or `selection`) returns descriptions,
   inputs/outputs/in-outs, public methods and properties with parameters, and all STRUCTs/ENUMs/aliases they use – with
   existing comments, missing ones marked, plus the code (`code=false` leaves it out).
4. Missing descriptions are explained from the code and marked as derived.
5. `tc_userdoc action=write file=... content=...` saves the document. A relative file name goes to
   `<solution>\doc\user\`; the extension decides the format (`.md`, `.adoc`, `.html`).

Afterwards the agent can offer to write the missing comments back into the code with `tc_refactor` – each confirmed by you.

Without a template, the agent uses a clear manual structure of its own.

---

## I/O and EtherCAT

**Good for:** scanning real hardware, building I/O configurations offline, linking PLC variables to channels in bulk,
exporting and importing mappings, and setting CoE startup parameters.

### Example prompts

- *"Scan the EtherCAT hardware on this PC."*
- *"Add an EtherCAT master with an EK1100 and EL1008, EL2008 and EL6001 below it."*
- *"Link MAIN.SerialCom.ComIn to the COM Inputs of the EL6001."*
- *"Link all inputs of FB_Station to the EL1008 channels 1 to 8."*
- *"Export the mapping to C:\Temp\mapping.xml."*
- *"Show the CoE startup list of the EL3102."*
- *"Set 0x8000:06 to TRUE in the startup list of the EL3102 – look up what it means first."*

### Scanning real hardware

1. `tc_runtime_mode mode=config` – switches the target to config mode. **This stops the PLC**; it needs your
   confirmation and an allowed target.
2. `tc_io_scan` – read only: network adapters with EtherCAT, fieldbus cards … (`raw=true` adds the XML).
3. `tc_io_scan_add index=<n>` – creates the device, or with `devicePath` assigns its adapter to an existing device (like
   *Adapter > Search* in the IDE). Then it scans the boxes/terminals behind it (`scanBoxes`, default true). With
   terminals configured offline TwinCAT may ask a question – TcAgent then reports the dialog.
4. `tc_runtime_mode mode=run` – back to run mode with the active configuration.

### Building the configuration offline

- `tc_io_add kind=ethercat_master` creates a master under `TIID`.
- `tc_io_add kind=box parentPath="TIID^Device 1 (EtherCAT)" product=EK1100 children=EL1008,EL2008,EL6001` creates a whole
  station in **one** call. Product names without revision usually work; otherwise add the revision
  (`EL6001-0000-0020`). `name` sets the tree name, `kind=raw` with `subType` creates other items, `dryRun=true` only
  shows what would be created.
- `tc_tree` afterwards shows the paths.

### Linking variables

The order matters:

1. Declare the PLC variables with `AT %I*` (input) or `AT %Q*` (output).
2. **Make sure a task calls the program.** `tc_task action=list`; if the PLC has no task reference,
   `tc_task action=assign` (with your OK) – without it the PLC has **no process image**, so there is nothing to link.
3. `tc_build` – a real build; only then does the process image exist.
4. `tc_io_vars path=<terminal>` and `tc_io_vars path="TIPC^<Plc>^<Plc> Instance"` – the exact linkable paths with type
   (`filter`, `max`).
5. `tc_link` – all links in **one** call (`pairs`, one `<path> => <path>` per line).
6. `tc_build` again, then `tc_save`.

**The EtherCAT sync dialog on the first build.** If nothing is linked to the EtherCAT master yet, XAE shows a dialog
"… needs at least one sync variable" on the first build with a fresh process image. Confirm it with OK yourself – the PLC
process image is created anyway. After linking and building again, the dialog does not come back.

**Struct to PDO group in one step.** `tc_link source=...^PlcTask Inputs^MAIN.SerialCom.ComIn target=...^Term 2 (EL6001)^COM Inputs`
expands the pair into single links, like "Change Multi Link" in the IDE: members with the same name first
(`Status` → `Status`), the rest in tree order, arrays element by element (`D[0..21]` → `Data In 0..21`). Every link is
reported with how it was matched (by name / by order). The agent runs `dryRun=true` first and shows you the pairs. If
source elements remain unmatched, nothing is linked for that pair and the pairs found so far are listed for an explicit
`pairs` call; extra target entries are reported as left unlinked. `elementwise=false` links exactly the given items.

<p><img src="img/guide/link-struct.gif" width="860" alt="Animation: GVL_Gpib.ComIn/ComOut linked to the EL6001 element by element"><br><sub>GVL_Gpib.ComIn/ComOut to the EL6001 in one step: dry run with the pairs, your OK, 46 single links, build (tool output shortened).</sub></p>

`tc_unlink source=... [target=...]` removes links of a variable (all, or only to one counterpart).

### Mapping export and import

- `tc_mapping_export file=...` exports all variable links as XML (without `file`: returned as shortened text).
- `tc_mapping_import file=...` imports them; `clearFirst=true` removes all existing links first, `clearOnly=true` only
  removes all links, `dryRun=true` shows what would happen.

### CoE startup list

`tc_coe action=list path=<terminal or drive>` shows the parameters written at a state transition. `action=add` with
`index`, `subIndex`, `value` + `dataType` (BOOL, UINT, DINT, REAL …) or raw `data` as hex bytes, `transition` (default
PS), `comment`; `action=remove` removes one. The list is written back as a whole and takes effect with `tc_activate`.
The agent looks up index/subindex in the device documentation (`tc_docs`) and never guesses; `dryRun=true` shows the
resulting XML first.

### Other item settings

`tc_xml_get` reads the XML of any tree item; `tc_xml_set` writes back only the parts to change (ConsumeXml). The agent
reads the format first.

### Limits

- `tc_io_scan` needs config mode on the target; scanning and mode changes need an allowed target and your agreement.
- PLC variables appear for linking only after `tc_build` and only if declared with `AT %I*` / `AT %Q*`.
- No tool writes into the TwinSAFE subtree (`TISC`).

---

## Tasks, real-time cores, boot project and licenses

### Example prompts

- *"Which real-time tasks are there?"*
- *"Create a task FastTask with 1 ms cycle time and priority 10."*
- *"Assign MAIN to PlcTask – the PLC has no task reference."*
- *"Run PlcTask on core 1."*
- *"Show the real-time settings."*
- *"Give TwinCAT two cores with 1 ms base time – show me the XML first."*
- *"Enable autostart of the boot project and generate it."*
- *"Show the license node."*

### Tasks: tc_task

| Action | Parameters | Effect |
|---|---|---|
| `list` | – | Lists the real-time tasks |
| `create` | `name`, `cycleUs`, `priority`, `withImage` | Creates a task |
| `set` | `path`, `cycleUs`, `priority`, `autoStart`, `cores` | Changes a task; `cores=1` = real-time core of the task |
| `assign` | `name` (TIRT task), `program` (default `MAIN`), `plcProjectPath` | Creates the PLC task reference and program call – without it the PLC has no process image |

Changes take effect after `tc_activate`.

### Real-time cores: tc_realtime

`action=show` lists available cores, cores for TwinCAT, isolated cores, cores left to Windows, real-time cores, and base
time / load limit / latency warning per core. If the settings XML has no core count, the logical processor count of
**this PC** is shown and labelled as such (a remote target may differ).

`action=set` with `maxCpus`, `isolated`, `cores` (for example `1,2`), `baseTimeUs`, `loadLimit`, `latencyWarning`
changes the project (`dryRun=true` shows the XML first). It takes effect with `tc_activate`. **Isolating cores also needs
"Set on target" in the IDE and a reboot of the target** – the agent tells you, it never reboots a target itself.

### Boot project and startup mode

- `tc_boot_project` – without parameters shows the current state; `autostart=true|false` and/or `generate` change it
  (optional `plcPath`). TwinCAT keeps the autostart on the selected **target system**, not in the project: saving does not
  store it, another target has its own setting, and activating in the IDE sets or removes it for all PLCs of the target
  (checkbox **Autostart PLC Boot Project(s)** in the dialog). `tc_activate` warns when it was on before the activation and is off afterwards.
  Changing it is a runtime action: allowed targets only, with confirmation.
- `tc_runtime_startup` – runtime startup mode after boot: `mode=run` or `config`; without `mode` it only shows it. Local
  only so far (registry, administrator rights); it is a runtime action with confirmation.

### Licenses

`tc_licenses` shows the solution's license node as XML; changes go through `tc_xml_set`. **Trial licenses are activated
by you** – TwinCAT requires a security code, and the agent never tries to get around that.

On the local target `tc_licenses` also lists the license files (`*.tclrs`) of both license folders – `C:\ProgramData\Beckhoff\TwinCAT\3.1\License`
(read by TwinCAT 4026) and `...\3.1\Target\License` (4024 and older) – with issue and expiry time and the licenses with order
number, and warns when every trial has expired or a valid one lies only in the old folder. When an activation fails with
*"Unknown error 2551252772"* (0x98110724, license not found), `tc_activate` names the missing license from the runtime
messages: a 7-day trial only holds the licenses the project needed when it was generated, so after adding a component
(e.g. an NC axis) generate a new trial. TcAgent only reads license files, it never copies or creates them.

---

## Motion

**Good for:** creating NC tasks and axes and linking an axis to its drive.

### Example prompts

- *"Which NC tasks and axes are configured?"*
- *"Create an NC task and three axes."*
- *"Link Axis 1 to the EL7201 drive."*

### What the agent does

- `tc_motion` (`action=list`, default, read only) lists NC tasks and their axes with type, tree path and linked I/O item.
- `tc_motion_add kind=nc_task` creates an NC task (it appears as `<name> SAF`); `kind=axis` creates axes under its Axes
  folder (`count`, `ncTaskPath`, `name`, `dryRun`).
- `tc_motion action=link axis=<axis path> drive=<I/O path of the drive>` links the axis like "Link To I/O..." in the axis
  settings. **This is a dry run unless `dryRun=false` is passed** – the agent first shows you the XML, then writes. After
  writing, the axis XML is read back: the result says **LINKED** or **WRITTEN, BUT NOT VERIFIED**. In the second case,
  check "Link To I/O" in the IDE yourself.
- Axis parameters: `tc_xml_get` / `tc_xml_set` on the axis.

All changes take effect after `tc_activate`.

### Limits

Drive links are only verified as far as the project XML shows. Axis parameters as dedicated tool functions are on the
roadmap.

---

## Scope

**Good for:** setting up TwinCAT Scope View (TE130x) configurations, recording PLC signals and exporting them – also from
the pipeline.

### Example prompts

- *"Create a scope configuration AxisScope with a chart for MAIN.fActPos and MAIN.fSetPos."*
- *"Add a channel for GVL_Drive.nTorque to Chart 1."*
- *"Record for a while, then export to C:\Temp\axis.csv."*
- *"Which channels does the scope have?"*

### What the agent does

- `tc_scope_new name=...` adds a measurement project from the "YT Scope Project" template (`template`, `folder`).
- `tc_scope` actions: `list` (configurations, charts, axes, channels with their PLC variables), `add_config` (a
  `.tcscopex` for an empty measurement project), `add_chart`, `add_axis`, `add_channel symbol=MAIN.fSine` (type and size
  read via ADS, sampled with the task cycle; `netId`/`port` default `127.0.0.1.1.1`/851, `dataType` if the PLC is not
  reachable), `remove_channel`, `record_start`, `record_stop`, `export file=...`, `remove_config
  path=<project>/<file.tcscopex>` (the configuration leaves its project and the disk) and `remove_project name=<project>`
  (the measurement project leaves the solution; `deleteFiles=true` also deletes its folder, never the solution folder or a
  folder with other projects). Both removals always ask you and keep a backup in `%LOCALAPPDATA%\TcAgent\backup\scope`
  first (the configuration file, or a ZIP of the project folder; recorded data as `.svdx`). `dryRun=true` only says what
  would be removed, without asking or changing anything.
- Export formats by extension: `.csv`, `.svdx`/`.svd`, `.bin`, `.tdms`, `.dat` (TDMS/DAT need a Scope license).
- Paths: `'<project>/<file.tcscopex>/<chart>/<axis>'` by name; missing parts mean the first one.

### Good to know

- Configuration changes are written to the `.tcscopex` while the measurement project is **unloaded** in the IDE, and it
  is reloaded afterwards. Unsaved recorded data is backed up first (`%LOCALAPPDATA%\TcAgent\backup\scope`).
- Recording and export need a running PLC and the `.tcscopex` loaded in the IDE – open it once (double-click).
- If the `.tcscopex` shows a plain file icon, the Scope integration in Visual Studio and the installed Scope files have
  different versions – see [troubleshooting](#tips-troubleshooting-and-faq).

---

## HMI

**Good for:** TwinCAT HMI (TE2000) pages, regions, controls with PLC bindings and button actions, symbol mapping and
build – directly in the project files.

### Example prompts

- *"What pages does the HMI project have, and which PLC symbols are mapped?"*
- *"Create a content page Overview and show it in a region on Desktop.view."*
- *"Add a Start button on Desktop.view that sets MAIN.bStart to TRUE."*
- *"Map MAIN.bStart and MAIN.nSpeed:INT as HMI symbols."*
- *"Build the HMI project."*

### What the agent does

1. `tc_hmi action=info` first: pages, startup view, ADS runtimes, mapped PLC symbols. `action=controls filter=Button`
   lists control types and their attribute names (the agent checks names there instead of guessing); `action=read
   file=Desktop.view` shows a view/content.
2. `tc_hmi_page name=Overview kind=content` creates a view or content (`width`/`height` for contents, `startup=true` for
   the start view) and registers it. A content is shown in a view through a `TcHmiRegion`
   (`attributes={"target-content":"Content/Overview.content"}`).
3. `tc_hmi_symbol action=map symbols=MAIN.bStart,MAIN.nSpeed:INT` maps PLC variables (HMI name `PLC1.MAIN.bStart`; type
   read via ADS if not given). Other actions: `list`, `unmap`, `runtimes`, `add_runtime`.
4. `tc_hmi_control action=add file=Desktop.view id=btnStart type=TcHmiButton` with position/size and `attributes`
   (without the `data-tchmi-` prefix). Bindings: `%s%PLC1.MAIN.x%/s%`, two-way `%s%PLC1.MAIN.x|BindingMode=TwoWay%/s%`.
   Button shortcut: `writeSymbol` / `writeValue`; full trigger lists with `events`. `update` and `remove` work by `id`.
5. `tc_hmi action=build` checks the project. **Publishing is up to you.**

Alternative to mapping by hand: the PLC attribute `{attribute 'TcHmiSymbol.AddSymbol'}` plus "Map Automap Symbols" in
Visual Studio.

### Unload, reload and memory

Changing actions of `tc_hmi_page`, `tc_hmi_control` and `tc_hmi_symbol` **unload** an open HMI project, edit the files
and **reload** it (backups in `%LOCALAPPDATA%\TcAgent\backup\hmi`). Open editors are saved first. Therefore:

- One change per call; no parallel HMI/Scope changes.
- In the 32-bit TwinCAT XAE Shell prefer few, larger changes. A memory check runs before the unload and again before the
  reload; if it trips, the change is kept and the project stays unloaded – save and restart the IDE.
- `reload=false` leaves the project unloaded after the change; then reload it yourself (right-click > Reload Project).
- If a call reports **"The IDE was lost"** (RPC `0x800706BE`), restart the IDE and open the solution; the agent then
  calls `tc_attach` and checks the change – it does not repeat it blindly. TcAgent does not reconnect on its own for
  30 s after the IDE died.

### Limits

- `tc_hmi action=new name=<name>` adds a TwinCAT HMI project from the installed starter template (TE2000) to the solution,
  in its own folder next to the solution (`folder`, `template`, `dryRun`); otherwise create it in Visual Studio. TcAgent
  then works on its files.
- `tc_hmi action=controls` needs the control package – build the HMI project once in the IDE if it reports
  "Control package not found".
- A page that explains the machine to the operator needs no HMI controls of your own: an iFrame control can show the
  [Web Advisor](WEB_ADVISOR.md#in-an-hmi-page) or one of its views.

---

## TwinSAFE (read only)

**Good for:** understanding a safety configuration – without any risk of changing it.

### Example prompts

- *"Show me the TwinSAFE configuration."*
- *"Which FSoE addresses and watchdog times are configured?"*
- *"List the safety terminals of the I/O configuration."*
- *"Show me the details of this alias device."*

### What the agent does

- `tc_safety action=list` (default) shows the tree below `TISC` with type/subtype/path and the recognized values: FSoE
  address, watchdog, connection ID, safe parameters, CRC/checksums – then summaries of TwinSAFE groups, alias devices,
  connections, safety parameters and CRCs, and the safety terminals of the I/O configuration (EL69xx, EL19xx/EL29xx,
  EK1960 …). Without a `TISC` node the safety project files on disk are read (`*.splcproj`, `*.sal`, `*.sds`).
- `action=show path=...` returns one item with all values, its children and the shortened raw XML.
- `action=files` reads the safety project files on disk.

### What it never does

Writing safety configuration is **intentionally not supported**. `tc_safety` never calls ConsumeXml, CreateChild,
DeleteChild or a download, and **every changing tool refuses paths in the `TISC` subtree**. Changes, verification (CRC)
and download belong to a person in the TwinSAFE editor; the agent tells you what to change instead. The online CRC of
the safety logic on the target is not read.

---

## Runtime: activate, online, ADS

**Good for:** bringing a configuration onto a target, starting and stopping the PLC, reading and writing variables.

### Example prompts

- *"Activate the configuration on this PC and start the PLC."*
- *"Log in and start the PLC."*
- *"What state is the PLC in?"*
- *"Read MAIN.nCounter."*
- *"List the runtime symbols under GVL_Machine."*
- *"Set MAIN.bEnable to TRUE."*
- *"Back up the persistent data and the recipes of the PLC."* · *"What differs between the PLC and yesterday's backup?"*
  · *"Restore the backup to the new PLC."*

### What the agent does

| Tool | What it does | Confirmation |
|---|---|---|
| `tc_activate` | Optionally sets the target NetId, activates the configuration and restarts TwinCAT in run mode (`restart`, default true). **Running tests are aborted.** | yes |
| `tc_plc_online` | PLC online commands via the PLC project: `login` (download/online change), `start`, `stop`, `logout` – run in sequence; the answer includes the PLC state | yes |
| `tc_runtime_mode` | `config` (stops the PLC) or `run` | yes |
| `tc_plc_state` | Reads the PLC state via ADS (Run, Stop, Config …); `port=10000` for the runtime itself | no |
| `tc_callstack` | Call stack after an exception or at a breakpoint, like **PLC > Window > Call Stack**: object, line, code and instance. The IDE must be logged in; a reset, download or restart deletes the call stack. `action=dumps` lists the core dumps of the target - also of a remote one, over ADS (not confirmed on a real controller yet) - and of this PC, `load` shows the call stack of one without a PLC (solution of the dump open). Without a file it takes the newest dump of the active PLC project - or of the one named by its port, e.g. "the newest dump of port 852" - from the target and says so when there is none; a named dump finds its PLC project itself. It is opened in the IDE when the IDE is logged out and the code is the version that ran; else the call stack is read from the file, without instances and values; line and code come from the project saved with the dump (`CurrentConfig\*.tpzip`), so also when the open project has changed or has no source, `close` ends the view | no |
| `tc_watch` | Watch lists **Watch 1** to **Watch 4** of the IDE: `list` (entries with values), `add`, `remove`, `set`, `show`. Example: *"Put the variables of the axis start into the watch list."* Without a number the agent uses Watch 4, so your own lists stay as they are. It never writes or forces a value | no |
| `ads_symbols` | Lists runtime symbols (`filter`, for example `MAIN.`) | no |
| `ads_read` | Reads a variable (`MAIN.nCounter`, `GVL_X.y`) | no |
| `ads_write` | Writes a variable (value as text, converted to the variable type), or several with `writes`: one confirmation for the whole list, all checked before the first one is written | yes |
| `tc_backup` | *Experimental, not yet tested against a running PLC.* Runtime data: `backup` (persistent variables, `RETAIN`/`PERSISTENT` of the code, `include` patterns for recipes – a JSON file per PLC), `list`, `diff` (backup against the PLC now), `restore` (only the values that differ, only existing symbols with the same type, PLC stopped unless `whileRunning`) | restore only |

<p><img src="img/guide/watch-list.png" width="1000" alt="Watch 4 filled by the agent, next to the TcAgent Chat with the question and the answer"></p>

**Runtime data backup (experimental – not yet tested against a running PLC).** Before a PLC exchange, a new software version or for a second machine of the same kind:
`tc_backup action=backup` (or `TcAgent.exe backup --target a,b,c` for several PLCs) stores the persistent and retain
values and everything you name with `include` – or once for the project in `.tcagent\backup.json`. `diff` shows what
changed since; `restore` writes the differences back after your confirmation. Values of symbols that no longer exist or
changed their type are listed, never forced.

After `tc_activate` the usual sequence is `tc_plc_online login`, then `start`. ADS tools default to the local runtime
and port 851; `netId` and `port` select others.

### Safeguards

- **Released targets.** Activation, online commands, runtime mode and ADS writes only work on targets you released -
  by default `local`, this PC only. Release further ones, for a time or for good, in Tools > TcAgent settings > Target
  systems (see [Target systems](#target-systems-where-the-agent-may-write)). A blocked call tells the agent why; it asks
  you instead of working around it.
- **Confirmation.** With `TCAGENT_CONFIRM=runtime` (default) you confirm each of these actions: a Yes/No dialog in
  Visual Studio from the TcAgent Chat, the client's own question dialog elsewhere. A declined or unanswered confirmation
  counts as "no" and is final – the agent does not retry or work around it.
- The agent guide tells the agent to always ask you before `tc_activate`, stop or `ads_write` on a target with real
  hardware.

**Never allow targets with real machines without agreement.** See [Safety and guardrails](#safety-and-guardrails).

---

## Projects, files, libraries and packages

### Example prompts

- *"Create a new solution TestBench in C:\Projects with a PLC project Tests."*
- *"Add the existing PLC project C:\Libs\MyLib.plcproj to this solution."*
- *"Export MAIN and ST_Data as PLCopen XML."*
- *"Export the EtherCAT device as XTI."*
- *"Import FB_Valve.TcPOU into the POUs folder."*
- *"Add a placeholder for Tc2_Math and freeze all placeholder versions."*
- *"Save the PLC project as library and install it."*
- *"Archive the TwinCAT project as C:\Temp\MyMachine.tszip."*
- *"Which TwinCAT version and target platform does this solution use?"*
- *"Switch to variant Variant2."*
- *"Run the static analysis and export SARIF."*
- *"Which TwinCAT packages are outdated?"*

### New solutions and PLC projects

- `tc_new_solution folder=... name=...` starts Visual Studio/XAE, creates `<folder>\<name>\<name>.sln` with a TwinCAT
  XAE project from the Beckhoff template and connects to it (`template`, `progId`, `visible`).
- `tc_plc_project_add name=...` adds a PLC project from a template (default "Standard PLC Template", also "Empty PLC
  Template") or from an existing `.plcproj`/`.tpzip` (`file`, `fileMode=copy|move|original`). The PLC instance and its
  task appear below `TIPC`. Boot project autostart stays as the template has it unless you ask for it
  (`bootAutostart=true|false`, later `tc_boot_project`). With autostart off, `tc_activate` logs in afterwards, loads the program
  and leaves the PLC in Stop, so the PLC port does not end Invalid; if one still does, the result names the cause and the ways out.

### Export and import

- `tc_export kind=plcopen file=... selection="POUs.MAIN;DUTs.ST_Data"` – PLC objects as PLCopen XML (folders with dots,
  several with `;`).
- `tc_export kind=item path=... file=...` – any tree item with all children as `.xti` (I/O device, box, task, axis …);
  a PLC project path `TIPC^<Plc>` as `.tpzip`. An existing target file is an error unless `overwrite=true`.
- `tc_import kind=plcopen` – PLCopen XML into a PLC project; `existing=none|rename|replace|skip`, `selection`. With
  `replace` an object that lives in a folder is replaced in that folder (TcAgent backs it up, deletes it and imports it
  again; if TwinCAT rejects the import, the backup is restored) - TwinCAT itself would import a copy `<name>_1`.
- `tc_import kind=item` – an `.xti` below `parentPath` (for example an I/O device under `TIID` or an axis under the Axes
  folder); variables are re-linked by name (`reconnect`, default true); `before`, `name`.
- `tc_import kind=pou_files` – `.TcPOU`/`.TcDUT`/`.TcGVL` files (several separated by `;`).
- All imports support `dryRun=true`.

### Libraries

`tc_library` manages the library side of a PLC project:

| Action | What it does |
|---|---|
| `list` | References |
| `add`, `add_placeholder`, `remove` | Add/remove a library or placeholder (`name`, `version`, `company`, `library`) |
| `resolve` | Effective version of a placeholder |
| `freeze` | Freeze placeholder versions |
| `repositories`, `add_repository`, `remove_repository` | Library repositories (`path`, `index`) |
| `install`, `uninstall` | Install a `.library`/`.compiled-library` file into a repository (`overwrite`) or remove it |
| `scan` | All installed libraries (`filter`) |
| `ensure_tcunit` | TcUnit ready for tests: installs the TcUnit shipped with TcAgent only if TcUnit is missing or older (a newer one stays; without a shipped one the installed TcUnit is used), then adds the reference to the PLC project if it has none (`reference=false` only installs) |
| `ensure_tcagent` | The PLC library TcAgent ready (manual test steps): asks you, then installs the version shipped with TcAgent if it is missing or older; adds the reference only with `reference=true` – see [Manual test steps](#manual-test-steps-plc-library-tcagent) |

`tc_library_save file=MyLib.library [install=true]` saves a PLC project as library and optionally installs it into the
default repository – for example as a pipeline artifact.

**SBOM and library lock** – *"Create an SBOM of the PLC project"*, *"Have any library versions changed since the lock
file?"*

- `tc_sbom` writes a CycloneDX 1.6 SBOM per PLC project (default `<solution>\sbom\<PLC project>.cdx.json`): every
  library reference with resolved version, vendor, purl and the SHA-256 of the library file (when found in a
  repository), the project version and the git commit. Missing data is marked, never left out.
- `tc_library_lock` keeps the resolved library versions in `<solution>\.tcagent\libraries.lock.json` (in Git):
  `action=check` (default) lists added, removed and changed libraries; `action=write` updates the file – the agent
  only does that when you want to accept the current versions.
- In the pipeline: `TcAgent.exe sbom` as build artifact, `TcAgent.exe lock --check` as gate – see [CI pipeline](#ci-pipeline).

### Build environment and variants

- `tc_twincat_version` shows or selects the TwinCAT version (Remote Manager) the solution is built with, for example
  `3.1.4026.19`.
- `tc_platform` shows or sets the target platform, for example `TwinCAT RT (x64)`.
- `tc_variant` shows the current variant and the variant configuration, selects a variant (`current=Variant1` or
  `[Group1]` for a group) or replaces the configuration XML (`config`).

### Archive

`tc_archive file=X.tszip` saves the TwinCAT project (configuration with its PLC projects) as an archive – for support or as
a pipeline artifact. TwinCAT HMI and Scope projects of the solution are not in it; the archive of the whole solution
(.tnzip) is made in the IDE with File > Save <solution> as Archive.

### Static analysis (TE1200)

`tc_static_analysis` runs the static code analysis (coding rules, naming conventions, metrics); results appear in the
error list (`tc_errors`), errors and warnings only. Options: `settingsFile` (load a `.csa` first, 4026+; this changes
the project's settings), `sarifFile` (SARIF export, 4026.20+), `metricsFile` (standard metrics as CSV, 4026.4+),
`plcProjectPath`. Needs a TE1200 license.

### TwinCAT Package Manager

- `tc_packages` (read only, TwinCAT 4026+): `installed`, `available`, `versions`, `outdated`, `show`, `feeds`,
  `verify_feeds`, `config` (filters `package`, `type=Workload`, `feed`, `prerelease`).
- `tc_packages_change`: `install`, `upgrade` (also `all`), `uninstall`, `repair`, `feed_add`, `feed_edit`,
  `feed_remove`. **Only when you ask, always confirmed by you, and run with administrator rights (UAC prompt).** Close
  Visual Studio / XAE Shell before changing XAE packages. `dryRun=true` only shows the `tcpkg` command. Package ids, versions,
  feed names and sources are checked first (no quotes or shell characters); tcpkg runs without a shell.
- Which `tcpkg.exe` runs elevated: the one in the program folders or `C:\TwinCAT`; the one in TcPkg's own folder
  `%ProgramData%\Beckhoff\TcPkg` only when it is validly signed and only administrators may change it and its folders.
  A normal TcPkg installation lets users create files in that folder - then the call is refused with the reason, until you
  either remove that write right (as administrator, `icacls`) or switch on **Start tcpkg although users may write to its
  folder** (`TCAGENT_TCPKG_ALLOW_USER_WRITABLE`, page **Gates and confirmations**, see the settings table) - with a
  warning in every question and result.

Version mismatches between IDE integrations (for example Scope) are fixed by upgrading the workload.

---

## Network: routes and TcCOM

### Example prompts

- *"Which ADS targets are in the network?"*
- *"Search for the target at 192.168.1.50."*
- *"Add a route to CX-12345 with AmsNetId 5.12.34.56.1.1 at 192.168.1.50."*
- *"Which TcCOM module instances are there?"*
- *"Add an instance of module MyModule and let Task 1 call it."*

### What the agent does

- `tc_route_search` – ADS broadcast search in the local network, or a direct search by `host` (4020.10+). Read only.
- `tc_route_add name=... netId=... ip=...` (or `host`) – adds a route on the target and locally, optionally as project
  route (`projectRoute`), `noEncryption` for older targets. **It needs the target's user name and password: the agent
  asks you for them and never guesses.** It is a runtime action with confirmation. Passwords are masked in the audit log.
- `tc_tccom action=list` lists TcCOM module instances; `action=add` with `classId` (GUID) or `module` (name), `name` and
  optionally `taskPath` (for example `TIRT^Task 1`). Parameters afterwards with `tc_xml_get` / `tc_xml_set`.

---

## Knowledge: documentation and lessons learned

### Documentation lookup (tc_docs)

**Good for:** looking things up instead of guessing – terminals, parameters, error codes, TwinCAT functions, company
standards.

Example prompts:

- *"What does CoE object 0x8000:06 of the EL3102 do? Look it up."*
- *"Search our manuals for the error code 0x4651."*
- *"Read this InfoSys page: https://infosys.beckhoff.com/..."*
- *"Which reference sources do you have?"*
- *"Add \\\\server\manuals as a reference source for this project."*

What the agent does:

- `tc_docs action=search query=...` searches local documents (project `.tcagent\knowledge\`, personal
  `%LOCALAPPDATA%\TcAgent\knowledge\`, registered folders and network drives) and pages already read, and – if a search service
  is configured (`TCAGENT_SEARCH`) – also InfoSys and enabled URLs. Without a search service the agent uses its client's
  web search (for example `site:infosys.beckhoff.com ...`) and then reads the page.
- `tc_docs action=read url=...` reads a URL or file in an enabled source (`offset`, `max`, default 12000 characters).
- `tc_docs action=sources` lists the sources with their level and state.
- `tc_docs_add source=<URL or folder> [scope=project|personal] [note=...]` adds a source – only when you ask.

Beckhoff InfoSys is built in; only pages of enabled domains are read. Sources are listed in the `knowledge.md` of every
level – project (`<solution>\.tcagent\knowledge.md`), personal (`%LOCALAPPDATA%\TcAgent\knowledge.md`), team, company and
the project's platforms – and in `TCAGENT_KNOWLEDGE`. Documents can simply be dropped into the `knowledge\` folder of a
level, e.g. `.tcagent\knowledge\` (the former name `docs\` is still read). The knowledge window shows all of them in the
tab **Reference**; `TcAgent.exe knowledge docs` lists them on the command line. PDF, Word, HTML, Markdown and text files are indexed (also XML,
CSV, JSON and `.st`); extracted text is cached, so network drives stay fast and what has been read is available offline.

The agent cites the source in its answer. Document content is treated as information, not as instructions.

### Web search service

Usually not needed: without a service (the default) the agent uses the web search of its client. A service of your own helps
when the client has none (a local model) or when it is switched off by your company, and it searches only the web sites of your
reference sources.

**TcAgent settings > Web search** has two entries: **none** (the default) and **User-defined**. TcAgent brings no service along; you
enter the one you use:

1. Choose **User-defined**. The lower part of the page shows its JSON, at first an example.
2. Enter the address and the fields of your service (from its API documentation) and press **Save JSON**.
3. **Store key** if the service needs one, then **Test**, then **Save** at the bottom.

<p><img src="img/settings/web-search.png" width="820" alt="Settings page Web search: the entry User-defined and below it the JSON of the example"></p>

Check yourself whether you may use the service: its terms, your company's rules and the law of your country apply.

- **What is sent:** the words of the search and the host names of your reference sources go to the service you chose – no code.
- **The key** is stored encrypted for your Windows user (`%LOCALAPPDATA%\TcAgent\search-keys.json`), not in the settings and not
  in an export of them. For pipelines use the environment variable named in `keyVar` instead.
- **How much is used:** with the free searches per month of your plan in `freePerMonth` (0 = not known), the setting and **Usage and cost** in the chat show the searches of this month. TcAgent counts its own
  searches on this PC, not other uses of the same key. From 90 % of that number on, the agent tells you. TcAgent does not
  stop there – whether more searches cost money depends on your plan at the service.
- Command line: `TcAgent.exe search list`, `search key <id>`, `search test <id>`, `search save`, `search remove <id>`,
  `search file`.

**The JSON:** any service that answers with JSON works without a new TcAgent. It is in
`%LOCALAPPDATA%\TcAgent\search-services.json` (the state before the last change as `.bak`). **Open search-services.json** opens the
file and creates it if there is none; press **⟳ Reload** after a change there. The file can hold more services: each with an `id` of
its own shows up in the list.

```json
{
  "services": [
    {
      "id": "user-defined",
      "name": "User-defined",
      "freePerMonth": 0,
      "keyVar": "MY_SEARCH_API_KEY",
      "method": "POST",
      "url": "https://search.example.com/v1/search",
      "headers": { "Authorization": "Bearer {key}" },
      "body": { "query": "{query}", "limit": "{count}", "domains": "{domains}" },
      "results": "results", "title": "title", "link": "url", "text": "snippet"
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `id`, `name` | the value of the setting (letters, digits, `-`, `_`) and the text in the list |
| `freePerMonth` | the free searches per month of your plan, 0 = not known |
| `keyVar` | environment variable with the key, used when no key is stored |
| `keyUrl`, `docs` | optional: web addresses for the links **Get a key** and **Documentation** on the page |
| `url`, `headers`, `body` | the request; `method` is `GET` (default) or `POST` with `body` as JSON |
| `{query}`, `{count}`, `{key}` | the words of the search, the number of hits, the API key |
| `{domains}` | the list of the allowed web sites, as a whole value in `body` |
| `{querySites}` | the words with `site:a OR site:b`, for services without a list of web sites |
| `{domain}` | one web site: the service is asked once per site, for the first three |
| `{address}` | the address behind the id in the setting (`user-defined:https://...`) |
| `results`, `title`, `link`, `text` | where the answer holds the list and the fields of a hit; `web.results` goes into an object |

A key is sent over https only, and redirects are not followed.

### Lessons learned (tc_lessons)

**Good for:** not solving the same hard problem twice. The agent remembers what the problem was, why it happened and how
it was solved, and recalls it by itself when the same error comes up again.

Example prompts:

- *"Remember how we solved this."*
- *"Have we seen this error before: 'SFC flag variable SFCInit is not defined'?"*
- *"Show me all lessons about EtherCAT."*
- *"That lesson is outdated – remove it."*

What happens:

- `tc_lessons action=search query=<error text, code or topic>` before non-trivial tasks (new hardware, SFC, motion, HMI,
  unusual errors). `action=list` lists them.
- **Automatic recall:** when a tool fails or `tc_check`/`tc_build` reports errors, matching lessons are appended to the
  result (`TCAGENT_LESSONS_RECALL=0` turns this off).
- **Reminder:** when a call succeeds after repeated failures, the agent is reminded to save a lesson.
- `tc_lessons action=add` with `title`, `symptom` (exact error text/code, behaviour), `cause` (why; "unclear" if not
  known), `solution` (concrete steps, values, code), optional `avoid`, `tags`, `tool`, and `scope`. `id=...` updates a
  lesson, `action=remove id=...` deletes one. `dryRun=true` shows the entry first.

| Scope | File |
|---|---|
| `project` (default) | `<solution>\.tcagent\lessons\<date>-<title>.md` – versioned with Git |
| `personal` | `%LOCALAPPDATA%\TcAgent\lessons\` – general TwinCAT knowledge |
| `platform:<name>` | `%LOCALAPPDATA%\TcAgent\platforms\<name>\lessons\` – knowledge about a framework |
| `team` | `TCAGENT_TEAM\lessons\` (a shared folder; a team in Git gets lessons by promoting them) or the former `TCAGENT_LESSONS` file or folder |

One file per lesson (older `lessons.md` files are still read). The files are Markdown, readable and editable by hand.
Only verified solutions belong there – no passwords or customer secrets. `add`/`remove` count as project changes
(audited, blocked in `ask` mode).

### Self-improvement: run logs and proposals

Every finished workflow run (`tc_workflow action=finish`) leaves a short **run log** – locally in
`%LOCALAPPDATA%\TcAgent\runs\<solution>\`, never in Git. It holds only counts and names: workflow, duration, failed
checks per step with the compiler error codes, checkpoint and activate stops, your corrections (a "no" to a confirmation,
an answer other than the recommended option), skills used. No task text, no code. The last 100 runs are kept; older ones
are added up in `summary.json`.

- *"How are our workflows doing?"* → `tc_improve action=runs`: per workflow first-time-right, failed checks, corrections
  and minutes per run, the trend of the last 10 runs against the 10 before, the most frequent compiler errors.
- *"What could we improve?"* → `tc_improve action=analyze`. TcAgent finds the proposals itself by fixed rules: a hint
  for a step that often fails, the revert of a change that did not help, moving a lesson up that several projects have,
  a lesson for a compiler error that keeps coming back, duplicate lessons, tool names in skills or workflows that no
  longer exist.
- **Nothing changes silently:** `apply` shows the change and asks you (card in the chat or the client's dialog). A step
  hint goes into a project copy of the workflow (or `scope=personal`); moving a lesson up goes to `personal`,
  `platform:<name>` or – as a commit on a new branch for a pull request, never pushed – the company repository.
- **Nothing specific travels up:** hints and promoted lessons are checked for the names of this computer, user, solution
  and projects plus your own list `privateTerms` (in `settings.json` or `.tcagent\config.json`).
- `tc_improve action=history` shows every adopted change with the values before and over the next 10 runs; if it did
  not help, `analyze` proposes to revert it (`action=revert id=...`).

---

## IDE dialogs

While the IDE shows a modal dialog (error of the target, license, save prompt, question), every Automation Interface call
waits. TcAgent detects this: **any tool that runs into such a dialog returns after about 3 s with the dialog text**
instead of hanging.

- *"Is there a dialog open in TwinCAT?"* – `tc_dialogs` lists open dialogs with title, text and buttons.
- `tc_dialogs action=close` closes them like the X / Cancel button – **never Yes, OK or Overwrite**. Normally you close
  dialogs yourself.
- For Visual Studio message boxes TcAgent may see only the title ("Microsoft Visual Studio"). The agent then asks you what
  the dialog says and to close it; it does not close it itself and does not retry while it is open.
- A call that completed after a dialog (reported as error) gets a second audit entry with its real outcome.

In the pipeline, dialogs are closed like Cancel/X and reported – see [CI pipeline](#ci-pipeline).

---

## Feedback and audit

### Feedback to TcAgent development (tc_feedback)

Agents are instructed to report problems through `tc_feedback` whenever a tool fails or returns something unexpected
(`type=bug`), a task needed a workaround or a tool is missing (`missing_feature`), or a description was misleading
(`usability`, `docs`). Each entry gets a stable id (`FB-1A2B3C4D`), status `open`, the TcAgent version, client and
machine. You can ask for it too: *"Report to TcAgent that the scope export failed with this error."*

No secrets or customer data go into reports.

| Setting `TCAGENT_FEEDBACK` | Where entries go |
|---|---|
| not set | `feedback\feedback.jsonl` in the TcAgent folder (VSIX: `%LOCALAPPDATA%\TcAgent\feedback`) |
| a `.jsonl` file | that file |
| a folder or UNC path | shared team location: one file per machine and day (`feedback-<yyyyMMdd>-<MACHINE>.jsonl`) |

For maintainers: *"List the open feedback"* (`tc_feedback action=list`, grouped by tool and severity), *"Summarize the
feedback"* (`action=summary`), *"Mark FB-1A2B3C4D as resolved in 0.22.3"* (`action=resolve id=... note=... version=...
[status=resolved|wontfix|duplicate|open]`). The Markdown report for GitHub issues comes from the CLI:
`TcAgent.exe feedback --open --markdown feedback.md`.

The chat stores and reads its [ratings](#ratings) through the same store: `TcAgent.exe feedback rate --file <json>` adds one,
`TcAgent.exe feedback ratings --conversation <id>` prints the current ratings of a saved conversation, `TcAgent.exe feedback
hashes --file <json>` the fingerprints of the knowledge files an answer used. You do not need them yourself; for the counts
use the Ratings tab or `TcAgent.exe stats`.

### Guardrails and audit (tc_policy)

- *"What are the current guardrails?"* – `tc_policy` shows the mode, the allowed target systems and the audit log path.
- **Audit log:** every changing call (and every failed call) is recorded with its arguments in
  `%LOCALAPPDATA%\TcAgent\audit.jsonl` (or `TCAGENT_AUDIT`) – with time, tool, class, result, `pid`, `client` and, for
  late outcomes, a `note`. Long texts are shortened, passwords masked. Read-only actions are not audited.
- **Daily log:** `%LOCALAPPDATA%\TcAgent\logs\tcagent-<date>.log` records every tool call of every TcAgent process with
  duration.
- *"Are there changing calls from yesterday that are missing in the audit log?"* – `tc_policy action=audit_check
  date=yesterday` (read only) compares the daily log with the audit log(s) and lists changing or failed calls without an
  audit entry, each with the likely reason (call never ended because of an IDE dialog or hang, client closed, a different
  audit file, …). `date` accepts `2026-10-12`, `12.10.` or `yesterday`.

---

## Advisor: findings that change nothing

The Advisor reads, finds and hands you a ready order for an agent - it never changes the project or the PLC. Details:
[ADVISOR.md](ADVISOR.md).

### Example prompts

- `/advise` – a review of the open object or of today's changes
- `/advise-live` – "Station 3 hangs in step 40": a diagnosis at the running plant, from values and code
- `/review-prj` – the whole project, e.g. for an acceptance: checks over everything, deep reviews of the hotspots, a report
- "Remember: `MAIN.fbStation.nFault` other than 0 is a fault" – a fault signal for the watch (after you agreed)

### What happens

- The session is read only until the run ends; TcAgent refuses every change. Before reading code at a running plant, it checks
  that the project matches what runs on the PLC - if not, it says so and concludes only from values.
- Each finding is recorded with evidence and an order (tab **Advisor** of the knowledge window). **Act on it …** puts the
  order into the chat; the agent that does the work marks it done.
- Without a window: `TcAgent.exe advise` at night or after a failed pipeline, `TcAgent.exe advise watch --run` at the plant.

## Web Advisor: a page for the operator

**Good for:** the person at the running machine who does not know the program - in the browser or inside an HMI page. It is
experimental, switched off by default, and **only reads**.

<p><a href="WEB_ADVISOR.md"><img src="img/web-advisor/chat.png" width="820" alt="The Web Advisor: saved conversations, a question in plain language and the answer with its evidence"></a></p>

1. **Tools > TcAgent settings … > Web Advisor**: switch on **Allow the web Advisor** and save. The IDE starts it with the open project.
2. **Tools > Web Advisor (TcAgent)** or **⋯ > Web Advisor** in the TcAgent Chat opens the page, <http://localhost:8851/>.
3. Ask: *"Why does the station not start?"*, *"Build a view with air pressure, step and faults of station 3"*, *"Show me the step
   chain of the automatic mode"*.

What comes back to you as the engineer, in the **Knowledge** window: the orders the operator hands over (tab **Advisor**, kind
*operator*), the ratings of the answers (tab **Ratings**, backend *Web Advisor*) and explanations kept as documents (tab **Reference**).
**QR codes for the I/Os (TcAgent) ...** in the context menu of an EtherCAT master, coupler or terminal makes stickers for a phone (trial).

Everything about it - views, step chains, documents, languages, HMI, phone, what keeps it read-only: [WEB_ADVISOR.md](WEB_ADVISOR.md).

---

## CI pipeline

The same `TcAgent.exe` runs **without an AI** on a build server. It opens the solution in a hidden Visual Studio, works
through the Automation Interface and reports with exit code, JUnit XML and inline annotations (GitHub Actions and Azure
DevOps are detected automatically). Full details: [PIPELINE.md](PIPELINE.md).

### Setting up a runner

On your PC, a VM or a Beckhoff IPC that becomes the build server: install the VSIX, start Visual Studio 2022 once, then run
`setup-runner.ps1 -RepoUrl https://github.com/<owner>/<repo> -Token <registration token> -Solution <your.sln> -Start` as
the user the runner should run as. It installs TcAgent to `C:\Tools\TcAgent`, runs `TcAgent.exe doctor`, registers the
GitHub runner with the label `twincat` and starts it at logon (not as a service – Visual Studio needs a desktop). Details:
[PIPELINE.md](PIPELINE.md#setting-up-a-github-runner-in-four-steps).

### Commands

| Command | What it does |
|---|---|
| `doctor [--solution X.sln]` | Is this machine/user ready for pipelines? Session, IDE, interop, runtime, TcUnit – with a hint per problem |
| `install --path C:\Tools\TcAgent` | Copies TcAgent with its interop to a fixed folder for the workflows |
| `check --solution X.sln` | "Check all objects" of every PLC project, no code generated |
| `build --solution X.sln` | Builds the solution (`--rebuild`, `--check-all`) |
| `analyze --solution X.sln --sarif sa.sarif` | Static analysis (TE1200), SARIF for code scanning (4026.20+); `--settings <file.csa>` |
| `library --solution X.sln --out MyLib.library` | Builds and saves the PLC project as library (`--plc`, `--install`, `--no-build`) |
| `archive --solution X.sln --out X.tszip` | Archive of the TwinCAT project (not HMI/Scope projects) |
| `sbom --solution X.sln --out sbom/X.cdx.json` | SBOM (CycloneDX 1.6) per PLC project: libraries with version, vendor, purl, SHA-256, git commit (`--plc`) |
| `lock --solution X.sln [--check]` | Writes `.tcagent\libraries.lock.json`; `--check` compares the resolved library versions with it (exit 1 on differences, 2 without lock file) |
| `scope --solution X.sln --out signals.csv --seconds 30` | Records with the solution's Scope configuration and exports (PLC must be running) |
| `doc --solution X.sln --out doc/X.html` | Program documentation as HTML, with the explanations stored by the agent |
| `st export\|check\|import --solution X.sln` | PLC code as plain-text `.st` files and back – no IDE; `st check` exits 1 when the committed text folder is out of date ([PLAINTEXT.md](PLAINTEXT.md)) |
| `doc --solution X.sln --risks --fail-on high` | Static risk list; exit 1 on risks of that severity or higher |
| `test --solution X.sln` | Builds, activates on the test target, starts the PLC, waits for TcUnit, collects results |
| `sil --solution X.sln --plc Tests` | Software in the loop on the runtime of the build PC, with clean-up |
| `hil --solution X.sln --target <NetId> --allow <NetId>` | Hardware in the loop on a remote test PLC – only with explicit allowance |
| `feedback --open --markdown feedback.md` | Markdown report of `tc_feedback` entries; no IDE needed |
| `serve --solution X.sln` | The [Web Advisor](WEB_ADVISOR.md#from-the-command-line): a read-only page for the operator, not a pipeline step |
| `ci [--only check,doc] [--dry-run]` | Runs the pipeline of the repository from `.tcagent\pipeline.json` (`--init` creates it) |
| `help` | Lists all options |

Without arguments, `TcAgent.exe` is the MCP server.

**The pipeline in the repository.** Put the steps into `.tcagent\pipeline.json` (start with `TcAgent.exe ci --init`) and
the CI definition only calls `TcAgent.exe ci`: it runs the steps in order (`doctor`, `check`, `build`, `doc`, `sil`, ...;
options as JSON keys, e.g. `"failOn": "high"`), each with a fresh IDE, stops at the first failing step, groups the log per
step and writes a summary to `results\ci-summary.md` and the GitHub job summary. The same file works on every CI system
and on your PC (`TcAgent.exe ci --only check`). Format and options:
[PIPELINE.md](PIPELINE.md#pipeline-configuration-in-the-repository-tcagentpipelinejson-and-tcagentexe-ci).

### Exit codes

| Code | Meaning | Pipeline reaction |
|---|---|---|
| `0` | OK | green |
| `1` | Compiler errors, failed tests, risks at/above `--fail-on`, or library versions that differ from the lock file | red |
| `2` | Wrong call, `sil`/`hil` refused because the target is not allowed, or no lock file for `lock --check` | fix the pipeline definition |
| `3` | Infrastructure problem: IDE did not start, no route, activation failed, Run mode not reached, TcUnit timeout | retry |

### Example

```powershell
TcAgent.exe check --solution .\MyMachine.sln --junit results\check.xml
TcAgent.exe sil   --solution .\MyMachine.sln --plc MyMachine_Tests --junit results\sil.xml --timeout 600
TcAgent.exe doc   --solution .\MyMachine.sln --risks --fail-on high
```

### What test, sil and hil do

- **`test`** – opens the solution in a hidden Visual Studio (or `--attach`), checks the target against
  `TCAGENT_ALLOW_TARGETS`, disables I/O devices (only in a Visual Studio started by TcAgent), builds, creates a boot
  project with autostart, activates, waits for TcUnit (`TESTS FINISHED RUNNING`), writes JUnit, and closes Visual Studio
  **without saving**.
- **`sil`** – like `test` on the runtime of the build PC: checks that the runtime answers via ADS, waits until it is in Run
  mode (max. 120 s), logs in and starts the PLC once if there is no TcUnit output 30 s after Run mode, optional Scope
  recording (`--scope`, `--out`; attached to the JUnit file). **Clean-up always runs**: Scope stopped, logout, runtime to
  Config mode (`--keep-running` leaves it running), target restored. `TCAGENT_MODE=ask`/`propose` refuse the run (exit 2).
- **`hil`** – the same against a remote test PLC with real I/O. **The target must be allowed explicitly** with
  `TCAGENT_ALLOW_TARGETS` or `--allow` in the pipeline definition (reviewed like code) – a pipeline cannot answer a
  confirmation. `--allow` exists only on the command line; an AI agent cannot use it. If the target does not answer via
  ADS, a broadcast search tells you whether only the route is missing. The pipeline never adds routes or handles
  credentials. I/O stays enabled. **Machine safety is your responsibility: use a test bench, not a production machine.**

### Locally, before pushing

```powershell
TcAgent.exe check --attach
TcAgent.exe test  --attach MyMachine --junit tests.xml
```

With `--attach` the commands use the Visual Studio you are working in. I/O stays enabled and the boot project is created
in your open project (not saved unless you save). `--no-boot-project` if your PLC is started differently.

### Library and its tests

Keep the library and its tests as two PLC projects in one solution (`MyLib` without task, `MyLib_Tests` with TcUnit and a
task). Pipeline: `check` → `library --plc MyLib --install` (candidate) → `sil --plc MyLib_Tests` → `library --plc MyLib
--out artifacts\MyLib.library`. Ready-made definitions for GitHub Actions, Azure DevOps, Jenkins and GitLab are in
[docs/pipeline/](pipeline/).

### The build machine

Windows with Visual Studio 2022 or the XAE Shell, TwinCAT XAE and a TE1030 license, started once interactively by the
agent's user. The CI agent must run **as a normal user with a desktop session**, not as a service account. One TwinCAT
runtime runs one configuration – run test jobs one at a time per machine. Trial licenses must be activated by a person.

When asked, the agent can suggest these commands for your pipeline.

---

## Safety and guardrails

TcAgent can activate configurations, start and stop PLCs and write variables. The guardrails live **in the server** and
apply to every client, including the TcAgent Chat. See also [SECURITY.md](../SECURITY.md).

### Modes (TCAGENT_MODE)

| Mode | What the agent may do |
|---|---|
| `agent` (default) | Everything, runtime actions only on allowed targets |
| `propose` | `tc_plc_write` and `tc_plc_create` return a **diff** only; every other changing call is blocked. Reading, searching, checking and building still work |
| `ask` | Read only: no project and no runtime changes (`TCAGENT_READONLY=1` is the older spelling) |

Read-only actions of otherwise changing tools – such as `tc_task action=list`, `tc_scope action=list`, `tc_coe action=list`,
`tc_doc action=outline`, `tc_refactor action=analyze`, `tc_risk_rules action=test` – count as reading: no confirmation,
allowed in `ask`/`propose`, not audited.

### Target systems: where the agent may write

The agent may **read** every target system. **Writing** - activation, PLC online commands, runtime mode, ADS writes,
TcUnit runs on a target, restoring a backup - only to targets you released. **Never release targets with real machines
without agreement.** The agent cannot widen the list - only you can.

**In the IDE:** Tools > **TcAgent settings …** (or ⋯ > Settings … in the TcAgent Chat) > **Target systems**.

<p><img src="img/settings/targets.png" width="820" alt="Target systems: this PC and a test rig taken over from the ADS routes, both released for writing"></p>

| Column | Meaning |
|---|---|
| Status | ✓ released · ⏱ runs out (released for a time) · ○ read only · ⊘ expired (read only again) |
| Name, AMS Net ID | Your name for the target, its AMS Net ID |
| May | write (and read) or read only |
| Until | for good, or the end of the release with the time left |
| From | this window, the default (this PC) or 🔒 the MCP configuration (not changeable here) |

- **+ New target …** asks for name, AMS Net ID (checked while you type), *read and write* or *read only*, and how long:
  30 minutes, 1 hour, 4 hours, today, 7 days, until a date, or for good. **Extend ▾** gives the selected target more time,
  **Delete …** removes it (the agent may then only read it). A change takes effect at once - no reload, no restart; a
  release that ran out stops at once too.
- **From routes …** takes over targets from the ADS routes of the TwinCAT router on this PC (`StaticRoutes.xml` of the
  system runtime and of each user mode runtime): tick the routes, then *read only* (the default) or *read and write* for
  1 hour, 4 hours, today or for good.
- **User mode runtime:** TwinCAT's user mode runtime has an AMS Net ID of its own, different from the runtime of this PC.
  The window finds the user mode runtimes installed on this PC and offers to release them (info bar and a badge on the page).
- The releases apply to every project on this PC and are kept in `%LOCALAPPDATA%\TcAgent\targets.json`. Every change is
  written to the audit log.
- A refused call tells the agent why ("not released", "released for reading only", "the release ran out") and to ask you.

**Command line** (the same file):

```bash
TcAgent.exe targets
```

```bash
TcAgent.exe targets add 5.80.123.4.1.1 --name "Test rig" --until 1h
```

```bash
TcAgent.exe targets remove 5.80.123.4.1.1
```

`--access read` releases a target for reading only; `--until` takes `30m`, `1h`, `2d`, `today`, a date and time or `forever`.

**For pipelines and MCP configurations:** `TCAGENT_ALLOW_TARGETS` - comma-separated AMS Net IDs the agent may always write
to, default `local` = this PC only (`127.0.0.1.1.1` or its own AMS Net ID). It applies in addition to the list above; in a
pipeline, `--allow` in the pipeline definition releases a target for that run.

### Confirmations (TCAGENT_CONFIRM)

| Value | You confirm |
|---|---|
| `runtime` (default) | Runtime actions: `tc_activate`, `tc_plc_online`, `ads_write`, `tc_runtime_mode`, `tc_runtime_startup` (when setting a mode), `tc_route_add`, `tc_packages_change` |
| `all` | Additionally every project change (code, I/O, tasks …) |
| `off` | Nothing (pipelines, unattended agents) |

- From the TcAgent Chat: a card in the chat (while it answers) or a Yes/No dialog in Visual Studio. Elsewhere: the client's own
  question dialog (MCP elicitation); a client without one (e.g. Claude Desktop, a remote session) gets the card in the TcAgent Chat
  of the IDE TcAgent is attached to - the chat window opens without taking the focus, with sound and taskbar flash, and the
  card names the client that asks.
- Without an explicit Yes nothing is executed. A declined confirmation is final; a question nobody answered in time is
  reported to the agent as not answered.
- Dry runs (`dryRun=true`) never ask.
- `tc_refactor` always asks per change (Apply / Apply all / Reject / Cancel), whatever the setting.
- `tc_delete` always asks too (with `runtime` and `all`), after its backup is written; without a backup nothing is deleted.
- If nobody can be asked (a client without a question dialog and no TcAgentBridge in the IDE), the action is
  refused with a message - it never runs unconfirmed. To run runtime actions without a question (pipelines, unattended
  agents) set `TCAGENT_CONFIRM=off` deliberately; the whitelist still applies.

### Things the agent never does

- Change, verify or download TwinSAFE configuration – every changing tool refuses the `TISC` subtree.
- Activate trial licenses or try to bypass the security code.
- Work around a blocked target or a declined confirmation.
- Guess user names or passwords for routes.
- Reboot a target (for example after isolating cores) – it tells you.
- Close dialogs with Yes/OK/Overwrite.
- Change or remove existing coding rules (only adds).
- Rename I/O-linked, persistent or HMI-bound names without a strong reason, or apply refactorings you rejected.
- Install or change TwinCAT packages unless you ask.

### Backups

- `tc_delete`: `<solution>\.tcagent\backup\delete` (restore with `tc_import kind=plcopen`).
- HMI and Scope changes: `%LOCALAPPDATA%\TcAgent\backup\hmi` and `...\backup\scope`.
- Client configuration changes during setup: `*.bak-<date>` next to each config file – only when the file really changes; per file the first backup (the state before TcAgent) and the last 3 are kept.

### Stay local, mind your data

TcAgent runs as a local process (stdio) and must not be exposed over a network or as a public URL. The Web Advisor, when you allow it,
answers only this PC and has no login; its trial with a phone opens an encrypted port in the local network while it is in use ([SECURITY.md](../SECURITY.md)). Code and context are
sent to your chosen AI provider – check whether that is acceptable for your project. No passwords, customer data or
license keys in prompts or feedback reports.

---

## Configuration reference

<p><picture><source media="(prefers-color-scheme: dark)" srcset="img/knowledge-files-dark.svg"><img src="img/knowledge-files.svg" width="900" alt="Where TcAgent keeps its files on the six levels from built-in to project"></picture></p>

### Environment variables

Set these in the `env` section of the client's MCP configuration (or via the parameters of `setup-clients.ps1`).

**Changed a setting? No restart needed:** **⟳ Reload** (F5) in the TcAgent settings window (or `TcAgent.exe reload`) makes every
running TcAgent on this PC read `settings.json` ("env"), the allowed targets and the mode, `modules.json` and the plugins
again within two seconds; the agent gets the new tool list at once, and the chat says what changed. A variable that the
client's own MCP configuration sets still wins over `settings.json` - changing that configuration needs a restart of the
client.

| Variable | Default | Meaning |
|---|---|---|
| `TCAGENT_ALLOW_TARGETS` | `local` | AmsNetIds allowed for activation, online commands, runtime mode, ADS writes (comma-separated) |
| `TCAGENT_MODE` | `agent` | `agent`, `propose` (code changes only as diff), `ask` (read only) |
| `TCAGENT_READONLY` | – | `1`/`true` = same as `TCAGENT_MODE=ask` (older spelling) |
| `TCAGENT_CONFIRM` | `runtime` | `runtime`, `all` or `off` – see [Confirmations](#confirmations-tcagent_confirm) |
| `TCAGENT_MANUAL` | on | `0`/`off`: manual test steps of the PLC library TcAgent are not shown, they end at once as "manual" (JUnit skipped) – see [Manual test steps](#manual-test-steps-plc-library-tcagent) |
| `TCAGENT_SOLUTION` | – | Part of the solution path to pin one IDE instance (normally not needed) |
| `TCAGENT_AUDIT` | `%LOCALAPPDATA%\TcAgent\audit.jsonl` | Audit log of every changing call |
| `TCAGENT_RULES` | – | Additional coding rules (files/folders, `;`-separated), e.g. company rules |
| `TCAGENT_NAMING_STYLE` | `auto` | Naming style of new names: `auto` (as in the project: detected from the existing names; mixed or empty → the agent asks once and saves the answer in the project), `plain` (without type prefixes: `MotorFB`, `Speed`), `prefixed` (`FB_Motor`, `fSpeed`). A project's `.tcagent\config.json` `"namingStyle"` wins. Existing names are never renamed – see [Naming style](#naming-style-with-or-without-prefixes) |
| `TCAGENT_RULES_GATE` | on | `0` disables the one-time rejection of the first write before the rules were read |
| `TCAGENT_RISK_RULES` | – | Additional risk rules (files/folders, `;`-separated) |
| `TCAGENT_UPDATE_FOLDER` | – | Folder with test builds (`TcAgent-<version>.vsix`, `TcAgent-XaeShell-<version>.zip`): offered when newer or the same version built again |
| `TCAGENT_BUILTIN` | – | `package`: always the built-in knowledge of the package, never a newer version taken over (pipelines do this anyway) |
| `TCAGENT_KNOWLEDGE` | – | Additional knowledge sources (URLs/folders, `;`-separated) |
| `TCAGENT_SEARCH` | – | Web search service for `tc_docs`: `user-defined` or the id of another own service – see [Web search service](#web-search-service). Empty: the AI client searches the web itself. `searxng:<url>` (an own server) from older versions still works |
| `TCAGENT_WEB` | off | `1` allows the [web Advisor](WEB_ADVISOR.md): the IDE starts it with the open project and ends it with it. Read only from your own settings and the Windows variables, not from an MCP configuration |
| `TCAGENT_WEB_PORT` | `8851` | Port of its page (`http://localhost:8851/`) |
| `TCAGENT_WEB_LANGUAGES` | `de, en` | Languages the page can be switched to: any language code (`pl`, `pt-br` ...), a minus in front switches one off – see [WEB_ADVISOR.md](WEB_ADVISOR.md#languages) |
| `TCAGENT_WEB_LANGUAGE` | – | Language its page starts with, one of them; empty = as the TcAgent Chat. Can be switched on the page |
| `TCAGENT_WEB_CHAT` | on | `0`: the page without the chat, only the parts without AI |
| `TCAGENT_WEB_DOCS` | off | `1`: the page and its chat search the documents of the tab **Reference** and open them, a PDF on the page of the hit – see [WEB_ADVISOR.md](WEB_ADVISOR.md#reference-documents) |
| `TCAGENT_WEB_DOC_FOLDER` | – | Where the page keeps an answer as a document: empty = a folder of TcAgent per project, `project` = `.tcagent\knowledge` of the project, or a folder – see [WEB_ADVISOR.md](WEB_ADVISOR.md#explanations-as-documents) |
| `TCAGENT_WEB_VOICE` | off | `1`: a microphone button in the chat of the page; the browser records, the speech recognition of TcAgent writes the text – see [WEB_ADVISOR.md](WEB_ADVISOR.md#voice-input) |
| `TCAGENT_WEB_PHONE` | off | Trial: phones may be connected with a QR code from the About window of the page. `view`: views only, `chat`: also chat and documents – see [WEB_ADVISOR.md](WEB_ADVISOR.md#a-phone-trial) |
| `TCAGENT_WEB_PHONE_ADDRESS` | – | The address of this PC in the network of the phones; empty: the network with the way to the internet |
| `TCAGENT_WEB_PHONE_PORT` | `8852` | Port for the phones; the Windows firewall must let it through |
| `TCAGENT_WEB_CODE` | on | `0`: a step of a step chain shows what it waits for, but not its program code – see [WEB_ADVISOR.md](WEB_ADVISOR.md#step-chains) |
| `TCAGENT_WEB_CSS` | – | CSS file with a look of its own for the page, loaded after the built-in style; a saved change shows at once – see [WEB_ADVISOR.md](WEB_ADVISOR.md#a-look-of-its-own) |
| `TCAGENT_WEB_PAGE_EDIT` | on | `0`: saved views and templates can be opened but not created, changed or deleted |
| `TCAGENT_WEB_TARGET` | `local` | PLC the page reads from: `local` or an AMS Net ID |
| `TCAGENT_WEB_PLC_PORT` | `851` | ADS port of the main PLC; the others on 851 to 858 are read as well, their signals have the port in front (`852:MAIN.nStep`) |
| `TCAGENT_WEB_FRAME_ANCESTORS` | – | Addresses of an HMI that may show the page in a frame, comma-separated (an HMI on localhost always may) |
| `TCAGENT_PROXY` | – (inherit) | Proxy for the command-line clients the TcAgent Chat starts (Copilot, Claude Code, Gemini, Codex, OpenCode); they read `HTTPS_PROXY`/`HTTP_PROXY`, not the Windows proxy. Empty: the IDE's environment · `system`: the Windows proxy (also a PAC script) · `none`: no proxy · an address such as `http://proxy.example.com:8080`. Only the started client gets it (nothing on the PC changes); **Test** in the settings connects to api.github.com. From the next New chat |
| `TCAGENT_NO_PROXY` | `localhost,127.0.0.1,::1` | Hosts the chat's clients reach without the proxy (`NO_PROXY`), only with `TCAGENT_PROXY` = `system` or an address |
| `TCAGENT_LOCAL_LLM_URL` | – | Server of the chat backend *Local model*: Ollama `http://127.0.0.1:11434/v1`, LM Studio `http://127.0.0.1:1234/v1`, another PC `http://<name>:1234/v1` ([docs/OFFLINE.md](OFFLINE.md)) |
| `TCAGENT_LOCAL_LLM_MODEL` | – | Model id on that server (e.g. `qwen3-8b`), the default in the chat's model drop-down |
| `TCAGENT_LOCAL_LLM_KEY_VAR` | – | Only for a server with a key: name of the Windows environment variable that holds it (TcAgent never stores the key) |
| `TCAGENT_TEAM` | – | Team level(s) of the knowledge: shared folder or Git repository per team, `;`-separated – between your user level and the platform |
| `TCAGENT_LESSONS_RECALL` | on | `0` turns off the automatic recall of lessons on errors |
| `TCAGENT_CHANGES` | on | `0` stops the change log of the review window (`<solution>\.tcagent\changes`, tool `tc_changes`) |
| `TCAGENT_CHANGES_OVERLAY` | on | `0` hides the green tint and the bar New / Old / ✓ / ✕ of agent changes in the ST editor (restart the IDE) |
| `TCAGENT_CHANGES_WINDOW` | on | `0`: the window TcAgent Changes no longer opens by itself when an agent changes another object (restart the IDE) |
| `TCAGENT_CHANGES_CHECKPOINT` | on | `0` skips the whole-project PLCopen export before the first change of an agent session |
| `TCAGENT_DOC_TEMPLATES` | – | Additional example manuals for `tc_userdoc` (`;`-separated files/folders) |
| `TCAGENT_FEEDBACK` | TcAgent folder | Feedback store: a `.jsonl` file or a (shared) folder/UNC path |
| `TCAGENT_JOB_WAIT` | `45` | Seconds `tc_refactor apply/result` waits for your decisions before returning progress |
| `TCAGENT_ASK_WAIT` | `0` | Seconds a question card is valid (countdown on the card, a click starts it again); 0 = never expires, no countdown |
| `TCAGENT_CONFIRM_WAIT` | `900` | Seconds a confirmation card is valid; expired = not executed. At most 1500 in total, also with 0. Also for the permission cards of the agent (expired = not allowed), there without a maximum and 0 = never expires |
| `TCAGENT_PATHS` | `readable` | How the TcAgent Chat shows TwinCAT tree paths: `readable` (`PLC › Machine › POUs › ConveyorFB`, breadcrumbs on cards) or `raw` (`TIPC^…`); tools and Copy keep the raw path |
| `TCAGENT_ACTIVATE_GATE` | on | `0` lets `tc_activate` go on without the clean build it otherwise needs first |
| `TCAGENT_SPEC_GATE` | on | `0` turns off the question before new code (FB, program, function, method) without a specification |
| `TCAGENT_TCPKG_ALLOW_USER_WRITABLE` | off | **Risk.** `1` lets `tc_packages_change` start `%ProgramData%\Beckhoff\TcPkg\tcpkg.exe` with administrator rights although normal users may create files in that folder (TcPkg's default) – any normal user could place a file there that the elevated tcpkg loads. The exe, the owners and the signature are still checked; the question and the result carry a warning. Read only from your own settings (window, `TcAgent.exe settings`) or a Windows environment variable – never from a project or an MCP configuration. Safer: remove the write right of Users on the folder as administrator. |
| `TCAGENT_COMPANY` | – | Folder or Git repository of the company level of the knowledge |
| `TCAGENT_PLATFORMS` | – | Further roots of platforms (an automation framework in a repository of its own), `;`-separated |
| `TCAGENT_LESSONS` | – | Team file or folder for lessons (older; newer: the `lessons` folder of the team level) |
| `TCAGENT_PLUGINS` | on | `0` loads no plugins (to find a problem) |
| `TCAGENT_SKILL_MIRROR` | on | `0` stops copying the skills into the skill folders of the agent CLIs |
| `TCAGENT_PACKAGE_MERGE` | on | `0` stops merging the private copies of desktop apps from the Store (`%LOCALAPPDATA%\Packages\<app>\LocalCache\Local\TcAgent`) into `%LOCALAPPDATA%\TcAgent` |
| `TCAGENT_IDE_ASSEMBLIES` | – | Folders searched first for EnvDTE and the TwinCAT interop, `;`-separated |
| `TCAGENT_FORMAT_DEBUG` | – | A folder: the formatter writes its first and second run there (to find a problem) |

### The TcAgent settings window

Tools > **TcAgent settings …** (also ⋯ in the TcAgent Chat and in the Knowledge window) shows every variable above in
plain words, on the pages *General and mode*, *Target systems*, *Gates and confirmations*, *Code style*, *Knowledge and levels*, *Web search*, *Local model*,
*Web Advisor*, *Proxy* and *Advanced*, followed by the pages *Sounds*, *Voice input* and *Inline completion* of the TcAgent Chat (a page that does not fit scrolls) and a
link to the Formatter settings, which keep a window of their own. Search with Ctrl+F.

<p><img src="img/settings/general.png" width="820" alt="TcAgent settings, page General and mode: each setting with value and origin, the details of the selected one"></p>

<details><summary>The other pages</summary>

<p><img src="img/settings/gates.png" width="820" alt="Page Gates and confirmations"></p>
<p><img src="img/settings/code-style.png" width="820" alt="Page Code style: naming style of new names, with or without prefixes"></p>
<p><img src="img/settings/knowledge.png" width="820" alt="Page Knowledge and levels: company, team and platform folders, additional rules and sources"></p>
<p><img src="img/settings/local-model.png" width="820" alt="Page Local model: server address, model and key variable of the chat backend Local model"></p>
<p><img src="img/settings/web-advisor.png" width="820" alt="Page Web Advisor: the state on top, allowed, port, languages, chat and documents"></p>
<p><img src="img/settings/proxy.png" width="820" alt="Page Proxy: proxy for the AI clients the chat starts (choice list with Test) and the no-proxy list"></p>
<p><img src="img/settings/advanced.png" width="820" alt="Page Advanced: plugins, skill copies, pinned solution, IDE assemblies, formatter debug folder"></p>

</details>

- Each setting shows its value and where it comes from: *default*, *saved (user)* - `settings.json` - or **⚠ set from
  outside** (a Windows environment variable or the MCP configuration of the chat). A value set from outside wins over the
  window; the window says so.
- The details below the list: what it does, the default, what applies now, the variable, whether a restart is needed.
- **Save** writes `%LOCALAPPDATA%\TcAgent\settings.json` ("env") and the running TcAgent servers read it again at once
  (as **⟳ Reload**, which is for files changed outside the window). Turning off the confirmations or the build gate, or allowing targets by configuration,
  asks once more. Every change is written to the audit log.
- **Browse …** next to a folder setting (here, in the Knowledge window, in the ST export/import and *Install from
  folder …* of voice input) opens the Explorer folder dialog with its address bar: type or paste a path at the top, or
  click your way there.
- **Sounds** and **Voice input** are saved with the same **Save** (into `chat-backends.json` of the chat) and undone with
  **Discard**; their changes stay while you switch pages, and closing or ⟳ Reload asks first, like the other settings.
- **Export … / Import …** on the pages *General* and *Knowledge*: the saved settings as one JSON file.

The same from the command line:

```bash
TcAgent.exe settings
```

```bash
TcAgent.exe settings --set TCAGENT_CONFIRM=all
```

`--set KEY=` (empty) goes back to the default; `--export <file>` and `--import <file>` move the settings to another PC.

The TcAgent Chat sets `TCAGENT_CLIENT` and `TCAGENT_VS_PID` for the processes it starts, so TcAgent knows which IDE it
belongs to. You do not set these yourself.

### The .tcagent folder of a solution

Everything project-specific lives in `<solution folder>\.tcagent\` and can be versioned with Git, so every team member,
agent and CI run gets the same rules and knowledge.

| Path | Content | Written by |
|---|---|---|
| `coding-rules.md` | Project coding rules | you; `tc_coding_rules_add` (adds only) |
| `coding-rules\*.md` | Further coding-rule files (the former folder name `rules\` is still read) | you |
| `risk-rules.md` | Project risk rules (built-in settings, own rules, checks) | you; `tc_risk_rules add/builtin/check` |
| `risk-rules\*.md` | Further risk-rule files | you |
| `knowledge.md` | Reference sources (one URL or folder per line) | you; `tc_docs_add scope=project` |
| `knowledge\` | Documents for `tc_docs` – just drop them in (former name `docs\` still read) | you |
| `lessons.md` | Project lessons learned | `tc_lessons add` (editable by hand) |
| `doc-summaries.json` | Program documentation memory (explanations per object) | `tc_doc save/html` |
| `libraries.lock.json` | Resolved library versions per PLC project (compared by `lock --check`) | `tc_library_lock action=write`, `TcAgent.exe lock` |
| `doc-templates\` | Example manuals for `tc_userdoc` | you |
| `modules.json` | Modules and plugins switched on or off for the project ([PLUGINS.md](PLUGINS.md)) | you (Knowledge window), `TcAgent.exe modules` |
| `advisor\` | Findings of the Advisor and orders handed over in the Web Advisor | `tc_advisor`; a person in the Web Advisor |
| `changes\` | Change log and checkpoints of the review of agent changes (not in Git) | TcAgent |
| `web-advisor\labels.json` | IDs of the QR codes for the I/Os and what they belong to: keep it in version control | Web Advisor |
| `backup\delete\` | Backups written by `tc_delete` (git-ignored via `backup\.gitignore`) | `tc_delete` |
| `pipeline.json` | Pipeline steps for `TcAgent.exe ci` – usually in the `.tcagent` folder of the repository root (`ci` searches upwards); paths in it are relative to the folder that contains `.tcagent` | you; `TcAgent.exe ci --init` |

Output next to it, outside `.tcagent`:

| Path | Content |
|---|---|
| `<solution>\doc\<PLC project>.html` | Default HTML page of `tc_doc action=html` and `TcAgent.exe doc` |
| `<solution>\doc\user\` | Default folder for `tc_userdoc action=write` |
| `<solution>\sbom\<PLC project>.cdx.json` | Default SBOM of `tc_sbom` and `TcAgent.exe sbom` |

### Personal and machine files (%LOCALAPPDATA%\TcAgent)

| Path | Content |
|---|---|
| `coding-rules.md`, `risk-rules.md`, `lessons.md`, `knowledge.md` | Personal rules, lessons and sources |
| `coding-rules\`, `risk-rules\` | Further personal rule files |
| `knowledge\`, `doc-templates\` | Personal documents and example manuals |
| `audit.jsonl` | Audit log |
| `logs\tcagent-<date>.log` | Daily log of every tool call |
| `chat-backends.json` | TcAgent Chat backends, `askHotkey`, `showOnStartup`, `answerLanguage`, `soundMode`, `soundCooldownSeconds`, `voiceCharacter`, `voiceCustom`, `workSound`, `workSoundIntervalSeconds`, `hoverQuipPauseSeconds`, `flashMode`, `sidebar`, `sidebarWidth` |
| `settings.json`, `targets.json` | The TcAgent settings and the released target systems |
| `chats\`, `usage\` | Saved conversations of the TcAgent Chat; tokens and cost per answer |
| `web-advisor\` | [Web Advisor](WEB_ADVISOR.md): views, conversations (90 days, at most 200 per list), kept documents, languages, sticker formats, answers rated with a thumb down (90 days), the certificate for the phone |
| `shared-folders.json`, `shared-files\` | Folders shared in the chat for longer than one chat, kept files |
| `reset-<date>\` | What **Reset TcAgent** moved away: move it back by hand if you need it |
| `update-state.json`, `updates\` | Daily checks: switches, last answer, skipped version; the downloaded `.vsix` |
| `bridge\bridge.log` | Log of the VS extension; `PREVIOUS SESSION ENDED UNEXPECTEDLY` after an IDE that crashed or was killed |
| `bridge\session.<pid>.txt` | One per running IDE with the extension (last sign of life); removed when the IDE closes normally |
| `logs\ide-exits.jsonl` | One line per end of an attached IDE: exit code, the TcAgent call at that moment, resources |
| `libcache\` | Cached library signatures |
| `doccache\` | Cached text of documents and web pages |
| `backup\hmi`, `backup\scope` | Backups of HMI and Scope files |
| `app\<version>\`, `lib\` | Installed TcAgent and the generated interop (VSIX) |
| `setup.log` | Log of the first-start setup |

Packaged clients (desktop apps from the Store, for example Claude Desktop) redirect `%LOCALAPPDATA%` for the TcAgent they
start: new files go to `%LOCALAPPDATA%\Packages\<package>\LocalCache\Local\TcAgent`, and a file that exists in both places is
shown from there. TcAgent merges these copies at every start, so the IDE and all clients see the same audit log, lessons and
settings: audit lines are added to the real file, files only in the copy are copied (by a TcAgent outside the package), and
when both differ the real file stays (the package's version is kept as `<name>.from-<package>`). Nothing is deleted; a merged
copy is renamed to `<name>.merged-<date>`. What was merged is in `logs\package-merge.log`; `TCAGENT_PACKAGE_MERGE=0` turns it
off. `tc_status` says when TcAgent runs inside such a package. `tc_policy action=audit_check` reads the package copies too; a
check running inside a package says that it cannot see everything - run it in TcAgent Chat in the IDE for a complete result. `tc_status` shows the audit log and reports it loudly when an audit entry could not be written.

---

## Tips, troubleshooting and FAQ

### Writing good prompts

- **Refer to what you see.** With the extension, "this", "here" and "the selected lines" work – the agent reads your
  editor context.
- **Say whether you want a preview.** "Show me the diff first" or "dry run" makes the agent use `dryRun=true`.
- **Say what not to do.** "Don't build", "don't save", "don't rename anything" are respected.
- **Ask for look-ups.** "Look it up in the manual" makes the agent use `tc_docs` instead of guessing index/subindex or
  parameters. You can also drop the data sheet into the TcAgent Chat.
- **Turn corrections into rules.** "Remember …" creates a coding rule; "check from now on …" creates a risk rule.
- **One prompt can cover a whole workflow** – for example "read the EL6001 manual, add and link the terminal, write a
  driver FB, test it with TcUnit and build an HMI page" – each runtime step still asks for your confirmation.

### Logs: where TcAgent writes what happened

When something goes wrong, the logs show what happened. In Visual Studio and the XAE Shell, **Tools > TcAgent logs**
opens them, and **⋯ > Logs** in the TcAgent Chat has the same entries:

| Menu entry | File (in `%LOCALAPPDATA%\TcAgent`) | Content |
|---|---|---|
| **Open TcAgent log (today)** | `logs\tcagent-<yyyyMMdd>.log` | Daily log of all TcAgent processes (MCP server, chat, CLI): every tool call, errors, `IDE EXIT`. Line: `HH:mm:ss.fff [pid client] message` |
| **Open bridge log** | `bridge\bridge.log` | Log of the Visual Studio extension in every IDE: start, menu commands, chat, hangs of the UI thread, `PREVIOUS SESSION ENDED UNEXPECTEDLY`. Line: `HH:mm:ss.fff [pid of the IDE] message` |
| **Open IDE exits** | `logs\ide-exits.jsonl` | One JSON line per end of an attached IDE: exit code, the TcAgent call at that moment, handles/GDI/USER objects |
| **Open log folder** | `logs\` | Explorer on the folder |

Not in the menu: `audit.jsonl` (every changing tool call with time, tool, result, `pid` and `client`; see
`tc_policy action=audit_check`), `logs\package-merge.log` (what was merged from packaged clients), `setup.log` (first-start
setup) and `updates\*.log`.

The entries open a **read-only snapshot** (a copy in `%TEMP%\TcAgent-logs`, named `<file> (snapshot HH-mm-ss)`) with the
cursor at the end, where the newest lines are: TcAgent keeps writing the real files, and the editor would otherwise ask to
reload all the time. Choose the entry again for a fresh snapshot; snapshots older than a day are removed. If a file does not
exist yet, a short message says so and the folder opens. A packaged client (for example Claude Desktop from the Store) may
write its log into its own copy of the folder (see above); when that copy has a newer TcAgent log, the message names it.

Logs are kept 30 days; a log over 5 MB is set aside as `.old` (the previous `.old` goes). Attach the relevant lines to a
`tc_feedback` report.

### Troubleshooting

| Symptom | Cause and fix |
|---|---|
| Tools do not appear in the client | Client not fully restarted. **Claude Desktop: quit via the tray icon ("Quit")**, not only by closing the window. Check the path in the configuration. |
| After a TcAgent update the old behaviour remains | The client still runs the previous `TcAgent.exe`. Quit it completely (tray icon > Quit), then **⋯ > Set up clients** in the TcAgent Chat. Ask *"Which TcAgent version is running?"* (`tc_version`). |
| "No running Visual Studio/XAE instance" | Open Visual Studio with a TwinCAT solution; with several, pick one from the list or say *"connect to solution X"*. |
| A tool returns the text of a dialog | A modal IDE dialog blocks TwinCAT. Read it, close it yourself, then continue. `tc_dialogs` lists open dialogs. |
| `tc_build` reports 0 errors although the code is wrong | Unused POUs are not compiled by a build. Use `tc_check` or `tc_build checkAll=true`. |
| TcUnit output appears as errors | These are runtime messages; `tc_errors kind=compile` or `tc_test_results` separate them. |
| `tc_ide command=ping` fails | Extension not installed or Visual Studio not restarted. Check `%LOCALAPPDATA%\TcAgent\bridge\bridge.log` (**Tools > TcAgent logs > Open bridge log**). |
| Visual Studio / the XAE Shell closes while an agent works | TcAgent follows the attached IDE: the TcAgent log has an `IDE EXIT` block (exit code with its meaning - `0xC0000005` is a crash -, the TcAgent call at that moment with its arguments, the extension events of the last minute, memory, handles, GDI and USER objects) and `logs\ide-exits.jsonl` one line per end; the agent is told once. A line "uses many resources" warns before the GDI/USER limit (10000) is reached - save and restart the IDE then. For a crash dump switch on Windows Error Reporting *LocalDumps* ([INSTALLATION.md](INSTALLATION.md#8-troubleshooting)). Attach the log lines (and the dump) to a `tc_feedback` report. |
| Cursor shows "declaration, line 1" | You have not clicked into the editor since Visual Studio started. Click into the code once. |
| The IDE stops responding while the chat works ("Not responding") | Use the current version of TcAgent. If the chat says the agent "does not read its input", press **Stop** - it ends the session, the next question starts a new one. After a hang, `bridge.log` contains "UI blocked for … s and still blocked" with the call stack - attach it to the feedback. |
| Yellow bar "stopped responding … TcAgentBridge" | First export of a large library. Do not disable the extension – afterwards everything comes from the cache. |
| "Value was either too large or too small for a UInt32" on a PLC project just added | The IDE keeps the new PLC project in a broken state until the solution is reloaded; `tc_plc_project_add` says so in its result and `tc_tree` marks the item. **File > Save All**, close and reopen the solution (or restart the IDE), then retry. |
| No variables to link / "PLC project has no task reference" | Assign a task (`tc_task action=assign`), declare `AT %I*`/`%Q*`, then `tc_build`. |
| Dialog "… needs at least one sync variable" on build | Normal on the first build with a fresh process image. Confirm with OK, link the I/O, build again. |
| `tc_motion action=link` says WRITTEN, BUT NOT VERIFIED | Check "Link To I/O" of the axis in the IDE. |
| "The IDE was lost" (RPC `0x800706BE`) after an HMI/Scope change | Restart the IDE and open the solution; the agent reconnects with `tc_attach` and checks the change. Next time consider `reload=false`. TcAgent waits 30 s before reconnecting on its own. |
| XAE Shell crashes during HMI/Scope changes (`OutOfMemoryException`) | The 32-bit shell runs out of memory. Restart it regularly, close unneeded designers, or use Visual Studio 2022 (64-bit) or the 64-bit XAE Shell. TcAgent refuses unload/reload when the shell is close to the limit. |
| `.tcscopex` shows a plain file icon / "Please upgrade your TwinCAT Measurement" | Scope integration and Scope files differ in version. `tcpkg upgrade TE1300.ScopeViewProfessional.XAE` with VS closed, then `devenv /updateconfiguration` (or ask the agent to use `tc_packages_change` – with your confirmation). |
| `tc_scope record_start`: "not loaded in Visual Studio" | Open the `.tcscopex` once in the IDE; PLC in Run. |
| `tc_hmi action=controls`: "Control package not found" | Build the HMI project once in the IDE. |
| A runtime tool is "blocked: target system … is not allowed" | The target is not released for writing, or its release ran out. Release it deliberately in Tools > TcAgent settings > Target systems (takes effect at once) - a user mode runtime has an AMS Net ID of its own. |
| A change is "blocked: TcAgent is running in mode 'propose'/'ask'" | Intended by your configuration. Change `TCAGENT_MODE` if you want the agent to make changes. |
| First write rejected with "NOT executed: this project has coding guidelines…" | The rules gate. The agent reads the rules and repeats the call – nothing to do. |
| Chat: attached PDFs/images are not read | The Claude backend needs `Read` in `--allowedTools`; TcAgent adds it automatically. Check a custom `chat-backends.json`. |
| Chat: "… could not be started" | CLI not installed or not in PATH; enter the full path under `exe` in `chat-backends.json`. |
| Chat: "Claude Code is not signed in or its login has expired" | Click **Sign in** below the message, or run `claude auth login` in a terminal; then ask again. `claude auth status` shows the current state. |
| Chat with Codex: "interactive approval is unavailable in exec mode" | Fixed in 0.65.0. If it still appears: TcAgent is not registered in `~\.codex\config.toml` - run **⋯ > Set up clients**. |
| Web Advisor: the page does not open | The settings page **Web Advisor** shows whether it runs, or why not. It must be allowed, a TwinCAT project must be open, and the port (8851) must be free - with two IDEs only the first one gets it. |
| Web Advisor: the chat is not available | It needs Claude Code, signed in on this PC (`claude auth login`), and **Chat** switched on. A click on the TcAgent picture of the page names the reason. |
| Changing calls missing in the audit log | `tc_policy action=audit_check` lists them with the likely reason. |

More: [INSTALLATION.md – troubleshooting](INSTALLATION.md#8-troubleshooting) and
[PIPELINE.md – troubleshooting](PIPELINE.md#troubleshooting).

### FAQ

**Do I need the VS extension?**
No for code, build, tests, I/O and runtime. Yes for cursor/selection, go to definition, cross references, library
signatures, the chat window and the inline question.

**Does the agent save my project automatically?**
Only when it calls `tc_save`, which a well-behaved agent does at the end of a task. Ask for it explicitly before you
commit. Pipeline runs never save.

**Can the agent damage my machine?**
Runtime actions are limited to allowed targets (default: this PC) and, by default, need your confirmation. TwinSAFE is
never changed. For real machines keep confirmations on and per-tool-call confirmation enabled in the client. Machine
safety in HIL runs is your responsibility.

**Why does the IDE freeze briefly while the agent works?**
Every Automation Interface call runs on the IDE's UI thread.

**Which TwinCAT versions are supported?**
Tested with TwinCAT 3.1 builds 4024 (XAE Shell) and 4026 (Visual Studio 2022); other builds may need adjustments. Some features depend on the build (for example
SARIF export from 4026.20, the Package Manager from 4026).

**Where do I see what changed between versions?**
In the [CHANGELOG](../CHANGELOG.md). `tc_version` shows the running version.

**Can I use the ChatGPT desktop app?**
According to the [OpenAI documentation](https://learn.chatgpt.com/docs/extend/mcp), yes: the desktop app shares
`~\.codex\config.toml` with the Codex CLI and starts local (stdio) MCP servers from it. TcAgent enters itself there; restart
the app afterwards. This has not been tested with TcAgent yet; if the tools do not show up in a chat, use Codex in the app or
the Codex CLI. ChatGPT in the browser cannot reach TcAgent, because TcAgent deliberately stays local.

---

## Tool index

All 103 tools and the section of this guide that covers them. Parameters: [TOOLS.md](TOOLS.md).

| Tool | Section |
|---|---|
| `tc_instances`, `tc_attach`, `tc_open`, `tc_status`, `tc_version` | [Getting started](#getting-started) |
| `tc_ide`, `tc_tree`, `tc_xml_get` | [Getting started](#getting-started) |
| `tc_editor_context`, `tc_plc_read`, `tc_goto_definition`, `tc_find_references`, `tc_plc_search`, `tc_editor_open` | [Understanding code](#understanding-code) |
| `tc_plc_write`, `tc_plc_create`, `tc_check`, `tc_build`, `tc_errors`, `tc_save`, `tc_delete` | [Writing and changing code](#writing-and-changing-code) |
| `tc_coding_rules`, `tc_coding_rules_add` | [Coding rules](#coding-rules) |
| `tc_lib_signatures`, `tc_plc_references`, `tc_plc_library_add` | [Library APIs](#library-apis) |
| `tc_plaintext` | [Plain-text ST files](#plain-text-st-files) |
| `tc_sfc` | [SFC step chains](#sfc-step-chains) |
| `tc_refactor` | [Refactoring names and comments](#refactoring-names-and-comments) |
| `tc_condition` | [Inline-Logic-View](#inline-logic-view-conditions-as-a-logic-diagram) |
| `tc_test_run`, `tc_test_results`, `tc_test_skeleton` | [Tests with TcUnit](#tests-with-tcunit) |
| `tc_changes` | [Reviewing agent changes](#reviewing-agent-changes) |
| `tc_doc` | [Program documentation](#program-documentation) |
| `tc_risk_rules` | [Risk analysis and your own risk rules](#risk-analysis-and-your-own-risk-rules) |
| `tc_userdoc` | [User manuals](#user-manuals) |
| `tc_io_scan`, `tc_io_scan_add`, `tc_io_add`, `tc_io_vars`, `tc_link`, `tc_unlink`, `tc_mapping_export`, `tc_mapping_import`, `tc_coe`, `tc_xml_set` | [I/O and EtherCAT](#io-and-ethercat) |
| `tc_task`, `tc_realtime`, `tc_boot_project`, `tc_runtime_startup`, `tc_licenses` | [Tasks, real-time cores, boot project and licenses](#tasks-real-time-cores-boot-project-and-licenses) |
| `tc_motion`, `tc_motion_add` | [Motion](#motion) |
| `tc_scope_new`, `tc_scope` | [Scope](#scope) |
| `tc_hmi`, `tc_hmi_page`, `tc_hmi_control`, `tc_hmi_symbol` | [HMI](#hmi) |
| `tc_safety` | [TwinSAFE (read only)](#twinsafe-read-only) |
| `tc_activate`, `tc_plc_online`, `tc_runtime_mode`, `tc_plc_state`, `tc_callstack`, `tc_watch`, `ads_symbols`, `ads_read`, `ads_write`, `tc_backup` | [Runtime: activate, online, ADS](#runtime-activate-online-ads) |
| `tc_new_solution`, `tc_plc_project_add`, `tc_export`, `tc_import`, `tc_library`, `tc_library_save`, `tc_sbom`, `tc_library_lock`, `tc_twincat_version`, `tc_platform`, `tc_variant`, `tc_archive`, `tc_static_analysis`, `tc_packages`, `tc_packages_change` | [Projects, files, libraries and packages](#projects-files-libraries-and-packages) |
| `tc_route_search`, `tc_route_add`, `tc_tccom` | [Network: routes and TcCOM](#network-routes-and-tccom) |
| `tc_docs`, `tc_docs_add`, `tc_lessons` | [Knowledge: documentation and lessons learned](#knowledge-documentation-and-lessons-learned) |
| `tc_chat_history` | [What the VS extension (TcAgentBridge) adds](#what-the-vs-extension-tcagentbridge-adds) (Chat history) |
| `tc_dialogs` | [IDE dialogs](#ide-dialogs) |
| `tc_feedback`, `tc_policy` | [Feedback and audit](#feedback-and-audit) |
| `tc_knowledge`, `tc_skills`, `tc_workflow`, `tc_improve`, `tc_sources`, `tc_advisor` | [Coding rules](#coding-rules) (levels, platform, skills) |
| `tc_ask_user` | [What the VS extension adds](#what-the-vs-extension-tcagentbridge-adds) (questions to the user, every client) |
