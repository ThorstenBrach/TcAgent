# Web Advisor (experimental)

A page for the person at a running machine: an operator or a service technician who does not know the program or its variables. They
ask in their own words - "why does station 3 not start?" - and get an answer in plain language, with the signals named by what they mean
and the evidence below it.

![The chat of the Web Advisor: saved conversations, a question and the answer](img/web-advisor/chat.png)

*All pictures show the real page with simulated values.*

**It only reads.** Nothing on the page and nothing the chat can call changes code, values or the PLC state
([how that is ensured](#what-keeps-it-read-only)).

| You want to | See |
|---|---|
| ask why the machine stands | [The operator page](#the-operator-page) |
| keep an eye on values, conditions, messages | [Own views](#own-views) |
| see where a step chain hangs | [Step chains](#step-chains) |
| find the page of the wiring diagram, keep an explanation | [Reference documents](#reference-documents) |
| show it in your HMI, in your colours | [In an HMI page](#in-an-hmi-page), [A look of its own](#a-look-of-its-own) |
| use other languages, or speak instead of typing | [Languages](#languages), [Voice input](#voice-input) |
| stand at the sensor with a phone | [A phone (trial)](#a-phone-trial), [QR codes for the I/Os (trial)](#qr-codes-for-the-ios-trial) |

The page is plain HTML: it works in any browser and inside an HMI page (an iFrame control), with a mouse and with a finger. Everything but
the chat works without internet and without AI.

> **Experimental.** The page listens on `localhost` only, so only the PC it runs on can open it; phones are a trial. A login with users and
> roles, running it on the controller of a machine, other AI clients than Claude Code and a local model are not built yet.

**Contents**

- [Start](#start): [command line](#from-the-command-line)
- [The operator page](#the-operator-page): [conversations](#conversations), [templates](#earlier-questions-and-templates), [copy](#copy-an-answer),
  [rate](#rate-an-answer), [orders for the engineer](#orders-for-the-engineer), [several PLCs](#several-plcs)
- [Own views](#own-views): [building blocks](#building-blocks), [view format](#view-format), [files](#where-views-are-stored)
- [In an HMI page](#in-an-hmi-page)
- [Languages](#languages)
- [A look of its own](#a-look-of-its-own)
- [Step chains](#step-chains)
- [Voice input](#voice-input)
- [A phone (trial)](#a-phone-trial)
- [QR codes for the I/Os (trial)](#qr-codes-for-the-ios-trial)
- [Reference documents](#reference-documents)
- [What keeps it read-only](#what-keeps-it-read-only)
- [What is kept where](#what-is-kept-where)
- [Limits of this version](#limits-of-this-version)

## Start

The web Advisor comes with TcAgent and is **switched off** until a person allows it:

1. **Tools > TcAgent settings ...**, page **Web Advisor**: set **Allow the web Advisor** to on and save.
2. Open the TwinCAT project. The IDE starts the web Advisor with it within a few seconds and ends it with the project or the IDE.
3. **Tools > Web Advisor (TcAgent)** (also in the menu ⋯ of the TcAgent Chat) opens the page, <http://localhost:8851/>.

Keep the project open while you ask: the chat reads the program through the IDE. Without it, it only has the names, comments
and values on the PLC.

The same page of the settings has the port, the languages, the chat, whether views can be changed, the PLC and the HMI addresses. On top it shows
with a coloured dot whether the web Advisor runs, or why it does not (for example a port that is in use), with **Open in the browser** and **Restart**. With two projects open in two IDEs only the first one
gets the port.

<p><img src="img/settings/web-advisor.png" width="820" alt="TcAgent settings, page Web Advisor: it runs on localhost:8851, with the links Open in the browser and Restart"></p>

### From the command line

```
TcAgent.exe serve --solution D:\Projects\LineA --target local
```

It must be allowed in the settings, too. The options win over the values of the settings page. Ctrl+C ends the server.

| Option | Meaning |
|---|---|
| `--solution <dir or .sln>` | The TwinCAT project of the machine: the chat reads its code, the page compares it with what runs on the PLC. |
| `--target local\|<AmsNetId>` | The PLC to read from (default `local`). A remote target needs an ADS route. |
| `--plc-port 851` | ADS port of the main PLC, see [Several PLCs](#several-plcs). |
| `--port 8851` | Port of the page. |
| `--no-chat` | Only the parts without AI. |
| `--frame-ancestors <origin>,...` | Other origins that may show the page in a frame (an HMI page on another port is allowed anyway when it is on localhost). |
| `--pages <dir>` | Folder of the saved views (default: per project below `%LOCALAPPDATA%\TcAgent\web-advisor\pages`). |
| `--css <file>` | A look of its own, see [A look of its own](#a-look-of-its-own). |
| `--no-docs` | Without the reference documents, although the settings allow them. |
| `--no-code` | A step of a step chain without its program code, although the settings allow it. |
| `--no-page-edit` | Saved views can be opened but not created, changed or deleted. |
| `--langs de,en,pl` | Languages the page can be switched to, see [Languages](#languages). |
| `--lang <code>` | Language the page starts with (default: the settings, else the answer language of the TcAgent Chat). |

The chat uses **Claude Code**, signed in on this PC (`claude auth login`). Questions go to the AI service of that login,
together with the values and code the agent reads to answer them.

## The operator page

The page has the tabs **Chat**, **Views** with the [views of your own](#own-views), and **Knowledge** with the [reference documents](#reference-documents), when they are allowed. The icons on the right of the header switch between light
and dark colours and between the [languages](#languages) (also for the answers of the chat); the browser keeps both choices. A click on the TcAgent
picture opens **About**: the version, the PLCs with port and state, the project, whether the chat is available.

**The chat.** The question in plain language. While it works, the page shows the current step and the time; thought bubbles rise from the figure of the agent (the mouse on it shows the details). A further message can be sent while the answer is still running: it is read after the current step, and the answer goes on below it. **Stop** ends the answer, the conversation goes on with the next question; a message that was not read yet comes back into the input. The answer names signals by their comment; "What I looked at" lists the tools and values the agent used.

When an answer is based on values it read, **Build a view of this** below it makes a view with these values and conditions, live. The
same goes for everything else you want to watch: ask for a view with the signals, a recording (trace), a condition as logic gates or
the findings of the Advisor. Nobody has to know the name of a signal for it.

The header shows the PLC state and whether the project matches the code on the PLC ([ADVISOR.md](ADVISOR.md#advisor-live)).

### Conversations

The bar on the left of the chat lists the saved conversations with their names, the last used one first; the name of the open one is
above the chat. A conversation is named after its first question.

- **Click or tap** an entry to read it again and to go on with it. While an answer is running, the list waits.
- **...** of an entry: **Rename**, **Compact** and **Delete**. The pencil above the chat renames the open one, too.
- **Compact** lets Claude Code sum up a long conversation, so that the next answers are quicker and need less. The questions and answers
  stay on the page.
- **Search** finds words in the names, the questions and the answers.
- The line between the bar and the chat changes the width, a double click or tap sets it back. The icon at the top folds the bar into a strip of icons. On a
  phone or another small screen the bar opens over the chat and closes after a choice.

**Who sees what:** nobody signs in at this PC, so all pages opened on it (browser and HMI) share one list; several operators at the same
HMI see and can delete each other's conversations. Each connected phone has a list of its own: it does not see those of the PC or of
another phone, nor the other way round. The phone is known again by a random key in its browser; without that key (browser data deleted, private window) its list starts empty.

The conversations are kept on this PC in `%LOCALAPPDATA%\TcAgent\web-advisor\conversations\<project>`, for 90 days after the last
use and at most 200 per list. **Delete** also removes what Claude Code has kept of the conversation; the texts of an answer that was
rated with a thumb down stay for the engineer. When Claude Code no longer has its part (it cleans up by itself), the conversation goes on with the last
questions and answers as text.

### When a conversation ends

The process of a conversation belongs to its page. It ends 20 seconds after the page was closed (loading it again keeps it),
5 minutes after the last sign of the page when the HMI was ended the hard way, after 30 minutes without a question, and with
**New conversation**. The conversation itself stays in the list, the next question in it starts the process again.
The web Advisor itself (`TcAgent.exe serve`) keeps running as long as the project is open in the IDE.

### Earlier questions and templates

- **Arrow up** in the input box brings back the questions asked before, arrow down goes forward again. The browser keeps the last 50.
- **The star** on a question you have asked saves it as a template with a name.
- **"/"** at the start of the input box offers the templates; the words behind it narrow them down. Arrow keys and Enter or Tab (or a click) take one, the
  × deletes it. It is put into the input box, so you can change it before you send it.
- A place in curly brackets, as in `Why does station {station} not start?`, is selected when the template is taken: just type the value.

Templates are kept per project in `prompts\prompts.json` below the [folder of the views](#where-views-are-stored) and are the same for everybody who opens this
web Advisor. `--no-page-edit` allows to use them, but not to save or delete them.

### Copy an answer

The icon next to the thumbs copies the text of the answer, with its formatting where the other program takes it (Word, e-mail), without drawings and
without the list of what the agent looked at.

### Rate an answer

Thumb up or down below an answer says whether it helped; a second press takes it back. After a thumb down the page asks for the reasons and what
would have been better, both optional. The ratings are listed in the IDE in the **Knowledge window, tab Ratings**, as the backend **Web Advisor**; they are stored
with those of the TcAgent Chat. With a thumb down the question and the answer are kept, too, for 90 days and only on the PC of the web Advisor
(`%LOCALAPPDATA%\TcAgent\web-advisor\rated`), because the engineer was not there. The agent learns nothing from it by itself: the engineer decides what becomes a lesson, and the chat looks through the lessons before it explains a fault.

### Orders for the engineer

The chat cannot change anything. When something has to be changed - or when you ask for it: "write an order for the engineer" - the answer has a
card with the finding and the order: what happens at the machine, where in the code, what to do, how to prove it. **Show the order** opens
the text, **Copy** takes it for an e-mail.

**Hand over to engineering** puts it into the project: in the IDE it is listed in the **Knowledge window, tab Advisor**, as the kind **operator** with a
tile of its own. The engineer reads it there and starts it with **Act on it …** ([ADVISOR.md](ADVISOR.md)). Only this button writes it, never the
agent.

### Several PLCs

A solution can have several PLC projects, each with its own ADS port (851, 852 ...). The web Advisor reads all that run on the ports 851 to 858:
the header shows the state of each, the signal search finds signals of all, and the view **Controller** has a part for each. The chat knows their names,
so "a status page for the packing cell" needs no port.

The settings name the main PLC. A signal of another one has its port in front, in the search, in traces and in views: `852:MAIN.nStep`. One view
can show signals of several PLCs. The blocks `plc`, `condition` and `sequence` have the property `port` for it.

## Own views

![A view of building blocks](img/web-advisor/page.png)

A view is made of a **fixed kit of building blocks**. There is no block that writes a value, starts something or loads a web
address, and a view cannot contain HTML or a script. So neither a person nor the AI can build a view that touches the machine.

The view **Controller** is always there: state, cycle and execution time of task 1, program. It needs no setup and no AI.

**With the chat:** say what you want to see - "a view for station 3 with air pressure, step and faults". The agent looks for the real signals in
the code and on the PLC and describes the view; the page checks it, keeps it, and puts **a link below the answer** that opens it in the tab
Views. To change it, say so in the same chat ("the pressure larger, and the oil temperature next to it"), or press **Change in the chat** on
any view. **Undo the change** below the answer brings the version before back.

![The answer of the chat has the link to the new view](img/web-advisor/new-page.png)

**Arrange** in the tab **Views** turns the blocks of a view into tiles on a grid: drag a tile by its bar, change its size at the corner or
choose a standard size (small, tall, medium, wide, large); the other tiles make room. With the keyboard the arrow keys move the tile and
Shift with them changes its size. **Save** keeps it, **Automatic** gives the usual order back. What does not fit into a tile scrolls in it.

In the tab **Views** the pencil **renames** a view. Its address stays the same, so links and HMI pages that show it keep working. **Delete** asks once
more; deleted and replaced versions stay in the [history](#where-views-are-stored).

**Without AI:** open **Description (JSON)** below a view, change the text and press **Apply**. Without the chat the tab has a button for a new view.
To take a view to another PC, copy its file.

When a signal does not exist on the PLC, the chat names it below the link. When a value cannot be read later on, its place says so; when the
connection to the PLC is lost, the page says that its values are old and fades them. An unknown value is never shown as FALSE or 0.

### Size and full window

- The button in the corner of a tile gives it the whole window, at the size that just fits. Buttons there change the size; Back on a phone,
  Esc or the cross close it.
- Two fingers on a tile, or Ctrl and the mouse wheel, change the size of what it shows. The browser keeps the size for this tile; a click on
  the percentage in the corner gives the usual one back. A step chain has a zoom of its own.

### Building blocks

| Block | Shows |
|---|---|
| `value` | One large number or text with unit, limits (in range, outside, critical) and an optional small curve |
| `kpi` | Several small values side by side |
| `lamp` | States of BOOLs and enums as lamps with your own text |
| `bits` | The bits of an error or status word with their meaning |
| `gauge` | A round or straight instrument with limits |
| `progress` | A bar from min to max |
| `trend` | A curve of up to 8 signals over 10 to 600 s |
| `timeline` | Which state was active when, e.g. the steps of a sequence |
| `chart` | Bars or a pie of several values |
| `table` | Chosen signals, or all members of a structure or an array (up to 40) |
| `events` | Fault signals (BOOL) with the time they came and went, filter by class |
| `log` | Every change of the chosen signals with its time |
| `device` | A card for an axis, a cylinder or a drive: state and a few values |
| `condition` | A condition as in the code, drawn as logic gates like the condition view of the IDE (Ctrl+Alt+B): what is TRUE is green, the part that keeps it FALSE is marked. `labels` names the parts in plain words, else the comments of the declarations are shown; `style: list` shows it as text |
| `sequence` | A step chain written in SFC: the chart with the active step, the way it took and what each step waits for, see [Step chains](#step-chains) |
| `io` | How a signal is wired: EtherCAT master, couplers, terminal and channel, with their state on the bus, see [QR codes](#qr-codes-for-the-ios-trial) |
| `trace` | A short recording at the press of a button |
| `plc` | Runtime and PLC state, cycle and execution time of a task |
| `advisor` | What the Advisor sees now and its open findings |
| `insight` | Your own questions as buttons; the chat answers in the block |
| `text` | A note in Markdown (bold, lists, headings, code - no HTML) |
| `section`, `tabs`, `link` | A heading, blocks in tabs, a button to another view |

`trend`, `timeline`, `log` and `events` collect **while the page is open**, with two readings a second. They start empty and
miss a pulse that is shorter than half a second; for that use `trace` or the TwinCAT Scope. `events` watches the BOOL signals
you name; it does not read the messages of the TwinCAT EventLogger yet.

### View format

```json
{
  "format": "tcagent.page/1",
  "title": "Station {station}",
  "params": [
    { "name": "station", "label": "Station",
      "options": [ { "value": "1", "label": "Station 1" }, { "value": "2", "label": "Station 2" } ] }
  ],
  "blocks": [
    { "type": "value", "title": "Air pressure", "w": 4, "symbol": "GVL.fPressure", "unit": "bar", "decimals": 2,
      "limits": { "lo": 5.5, "hi": 6.3, "lolo": 5.0, "hihi": 6.6 } },
    { "type": "lamp", "title": "Interlocks", "w": 4, "items": [
      { "symbol": "MAIN.aStations[{station}].bDoorClosed", "label": "Safety door",
        "states": [ { "value": true, "text": "closed", "state": "ok" }, { "value": false, "text": "open", "state": "alarm" } ] } ] },
    { "type": "condition", "title": "May start", "w": 4, "condition": "bDoorClosed AND bAirOk", "pou": "FB_Station",
      "instance": "MAIN.aStations[{station}]" }
  ]
}
```

- **Grid:** 12 columns; `w` is the width of a block. On a narrow screen the blocks go below each other.
- **Place:** `x` (0-11), `y` and `h` (rows of 58 px, 1-40) make a block a tile with a fixed place and height; all three or none, only on the top
  level. **Arrange** on the page writes them. A block without them comes below the others; without any the blocks flow as before.
- **`lang`** is the language the texts are written in, **`texts`** holds the others: `"lang": "en", "texts": { "de": { "Air pressure": "Luftdruck" } }`.
- **`params`** (up to 3) give the view a selector. `{station}` in a symbol, title, text or question is replaced by the chosen
  value. The address keeps the choice: `/p/station?station=2`.
- **Numbers:** shown value = value * `factor`, with `decimals` and `unit`. **Limits** are in the shown unit: outside `lo`/`hi`
  is a warning, outside `lolo`/`hihi` is critical.
- **`states`** give a value (`true`, `false`, a number, or the name of an enum member) a text and one of `ok`, `warn`, `alarm`,
  `off`, `info`.
- **Properties per block** (* = required; *shape* = `unit`, `decimals`, `factor`):

| Block | Properties |
|---|---|
| `value` | `symbol`*, shape, `limits`, `spark`, `note` |
| `kpi` | `items`* (`symbol`*, `label`*, shape, `limits`, `note`) |
| `lamp` | `items`* (`symbol`*, `label`*, `states`) |
| `bits` | `symbol`*, `count` (1-32, default 16), `bits` (`bit`*, `text`*, `state`) |
| `gauge` | `symbol`*, `min`*, `max`*, shape, `limits`, `style` (`radial`, `linear`) |
| `progress` | `symbol`*, `min` (0), `max` (100), shape, `note` |
| `trend` | `items`* (`symbol`*, `label`*, shape), `seconds` (60), `min`, `max` |
| `timeline` | `symbol`*, `states`*, `seconds` (60) |
| `chart` | `items`* (`symbol`*, `label`*), shape, `style` (`bar`, `pie`) |
| `table` | `symbol` (a structure or an array) or `items` (`symbol`*, `label`*, shape) |
| `events` | `items`* (`symbol`*, `text`*, `class`: `error`, `warning`, `info`) |
| `log` | `items`* (`symbol`*, `label`*, shape, `states`) |
| `device` | `sub`, `state` (a symbol), `states`, `items` (`symbol`*, `label`*, shape) |
| `condition` | `condition`*, `pou`, `method`, `instance`, `port`, `style` (`gates`/`list`), `labels` (`part`*, `label`*) |
| `sequence` | `instance`* (path of the function block instance, or the PROGRAM), `pou`, `port`, `style` (`chart`/`compact`) |
| `io` | `symbol` (a variable linked to an I/O) or `terminal` (its name in the project) |
| `trace` | `items`* (`symbol`*, `label`*), `seconds` (10), `intervalMs` (20) |
| `plc` | `task` (1), `port` |
| `insight` | `questions`* (up to 6 texts) |
| `text` | `text`* |
| `link` | `page`*, `label`*, `params` |
| `tabs` | `tabs`* (`title`*, `blocks`*) |

A property that is not in the table is an error, not a hint: the page is then neither shown nor saved. At most 40 blocks and 60
symbols at once per page.

### Where views are stored

One JSON file per view in `%LOCALAPPDATA%\TcAgent\web-advisor\pages\<project>\`, outside the PLC project; `--pages <dir>` takes
another folder. A replaced or deleted view stays in `history` below it (the last 20 versions per view). Files that were copied there are checked
like any other view. `--no-page-edit` takes the buttons to change, rename and delete away and refuses saving.

## In an HMI page

Put an iFrame control on the HMI page with the address of the chat or of one view:

| Address | Shows |
|---|---|
| `http://localhost:8851/` | The whole web Advisor |
| `http://localhost:8851/p/station?station=2&embed=1` | One view without header, tabs, list and edit buttons |
| `...&look=dark` | The same in the dark look (`look=light` for the light one) |
| `...&lang=en` | The same in English, or in any other of the [languages](#languages) of the settings |

The page allows frames from localhost origins; an HMI served from another host needs
`--frame-ancestors https://<hmi-host>:<port>` (and, for now, a browser on the same PC as the server). For a panel where nobody
should change views, start the server with `--no-page-edit`; `embed=1` only hides the buttons.

## Languages

The globe in the header switches the language of the page, of the answers in the chat and of the views. With two languages it changes to the other
one, with more it opens a list. The browser keeps the choice, so each operator can have another one.

<p><img src="img/web-advisor/languages.png" width="640" alt="The globe in the header opens the list of the languages: English, Deutsch, Čeština, Français, Polski, Español"></p>

German and English come with TcAgent. **To add a language:**

1. **Tools > TcAgent settings ... > Web Advisor**, row **Languages to choose from**: pick one of about 45 in **+ Add a language ...** and save.
2. Open the page and choose it with the globe. The first time, the chat's AI translates the texts of the page, once; until then they are English.
   This needs the chat (Claude Code, signed in) and uses tokens. Do it yourself before the operator does.
3. Have a native speaker look over it and correct the file, see below.
4. **Language of the page** says which one the page starts with, for everybody who has not chosen one.

| You want to | Do |
|---|---|
| switch a language off for a while | take its tick away in **Languages to choose from**; one always stays on |
| remove it | **✕** behind it; the translated texts are kept for the next time |
| take the choice away from the operator | leave only one tick: the globe is gone |
| have a fixed language in an HMI page | `&lang=pl` in the address, see [In an HMI page](#in-an-hmi-page) |
| use one that is not in the list | set the variable `TCAGENT_WEB_LANGUAGES` [on the command line](USER_GUIDE.md#the-tcagent-settings-window), e.g. to `de,en,ga`; the list then shows the code as its name |

- **The file:** `%LOCALAPPDATA%\TcAgent\web-advisor\languages\<code>.json`, for all projects of this PC, English on the left and the translation on the right.
  Correct the right side and load the page again; copy the file to take a language to another PC. A new version of TcAgent only adds what is new, your
  corrections stay. A file that cannot be read any more is never written over: the page says so and stays English.

  ```json
  { "lang": "en", "texts": { "pl": { "Views": "Widoki", "Knowledge": "Wiedza" } } }
  ```

- **Your views:** a new view gets its texts in all languages that are switched on. A view from before, or after a language was
  added, has the button **Translate**: one question to the AI for all missing languages. Your corrections stay
  (`texts` in the [view format](#view-format)).
- **Not translated:** what comes from the PLC project (names of steps, comments, code) and a few messages of the server. Languages
  written from right to left keep the layout from left to right.

## A look of its own

With **Look of its own (CSS)** (`TCAGENT_WEB_CSS`, page Web Advisor of the settings) the page takes the colours, the font and the
corners of your HMI from a CSS file. It is loaded after the built-in style, so it only needs what is different:

```css
:root { --head: #003A5D; --brand: #FF8200; --r: 2px; --font: "Arial", sans-serif; }
:root[data-theme=dark] { --head: #001E30; }
```

- **Browse** picks a file you have. **Edit** opens it in the IDE; when there is none, it creates one with all variables of the
  built-in look (also: `TcAgent.exe serve --new-css <file.css>`).
- **See it live:** put the browser next to the editor. Each time you save the file, an open page shows it within a second, without
  loading the page again - the chat and running recordings stay.
- The dark look has a block of its own for the colours. Font, corners and what else it does not name are taken from `:root` for both.
- The whole built-in style is at <http://localhost:8851/style.css>. Names of classes there can change with an update, the variables stay.
- Nothing is loaded from other addresses. A picture goes into the file:
  `.logo img { content: url("data:image/png;base64,..."); }`
- When the file is missing, the page keeps its last look; a click on the picture in the header names the reason. Up to 512 KB.

Keep the states readable (`--ok`, `--warn`, `--bad`) and the badge **Read only** visible: CSS can hide anything, TcAgent does not check it.

## Step chains

![A step chain: the active step waits for the vacuum, in words and as logic gates](img/web-advisor/steps.png)

Say in the chat "show me the step chain of the automatic mode", or put the block `sequence` into a view. It draws a chain written in
SFC as the IDE does - branches next to each other, a jump leaves to the right - and shows how it runs:

- **The active step** in blue with its time, the steps of this round with a tick and their times, the way they took in green. When a
  step takes much longer than usual (known after three runs), its time turns orange. A long chain follows the active step.
- **A click on a step** shows **Waits for** (each way out as logic gates, and in words what is missing), **Code** (its actions and
  transitions with the live values at the end of the lines, the lines that hold it marked) and **History** (its last runs).
- **Explain this step** and **Explain the chain** ask the chat, which gets the chain, the code and the values with the question.
- **Zoom** with the buttons above the chart (smaller, original size, larger, whole chain) two fingers, or Ctrl and the mouse wheel. The line between
  the chart and the step changes their widths, as the line above the input box of the chat changes its height; the arrow keys work
  too, a double click or tap gives the usual size back, and the browser remembers it.
- **Compact** shows only the step before, the one now and the next one, for a small panel; on a narrow page it starts that way.

What a step waits for is more than its transition: when the action sets a variable (`nState := DONE;`) and the transition only compares
it, the condition is put together from the IF and CASE around the assignment. With RETURN or loops in the action the text of the
transition is shown instead. Function blocks and methods are never called to get a value; such a part is shown as not readable.

What it needs:

- **The project** (`--solution`), the chart is read from its files. When the PLC is in a step the project does not have, the page says so.
- **The flag `SFCCurrentStep`** of the function block or program: switch it on in its SFC settings in the IDE (declare and use) and load
  the program. Without it the page shows the chain, but not where it is.
- With parallel branches the flag names only one of the active steps.
- The times are those since the page began to watch, read 20 times a second. A step shorter than 50 ms can be missed; when there is
  only one way it is added without a time.
- The setting **Code of a step chain** (`TCAGENT_WEB_CODE`, default on) hides the tab Code. The parts of a condition stay visible, and
  the chat can still read the program.

A chain written as CASE in ST has no chart; show its step variable with `timeline`.

## Voice input

With the setting **Voice input** (`TCAGENT_WEB_VOICE`, page Web Advisor, default off) the chat has a microphone button. Press it once to
start and once to end, or hold it while you speak; **Cancel** or Esc drops the recording. The text comes into the input box, where it can
be corrected before it is sent - or it is sent at once when **send automatically** is on. A recording has at most 2 minutes.

The browser records, TcAgent turns the sound into text with what is chosen on the settings page **Voice input** of the TcAgent Chat:

- **Built-in Whisper:** the sound stays on the PC of TcAgent.
- **An external service:** the sound goes to its address; the page says so while it records.
- **Windows voice typing (Win+H)** does not work here, the page then has no button.

Without a language in these settings the recognition finds out which one is spoken. TcAgent writes no recording to a file, and the audit log has only its length.
The window behind the TcAgent picture says why there is no button.

**The HMI must give the page the microphone.** The page says which of these is missing:

- In a frame, the HMI page has to allow it: `<iframe src="http://localhost:8851/" allow="microphone"></iframe>`.
- The HMI page itself must come over https or from `localhost`; browsers give no microphone to a page from `http://<address>`.
- An HMI program with a browser of its own (WebView2, CEF) has to answer the question for the permission, or it is refused.
- Windows: Settings > Privacy > Microphone, for desktop apps, too.

## A phone (trial)

> For trying it in your own network. For a plant in production some things are still missing, among them a certificate of your company
> and a confirmation at the PC.

<p><img src="img/web-advisor/phone.png" width="640" alt="The Web Advisor on a phone: the answer to a question, and a step chain with the step that waits"></p>

With the setting **Connect a phone** (`TCAGENT_WEB_PHONE`, page Web Advisor, default off) the About window of the page - a click on the
TcAgent picture - has the button **Connect a phone**. It opens an encrypted access from the network and shows a QR code:

1. The phone must be in the same network as the PC. Many guest networks keep devices apart.
2. The Windows firewall must let the port through. The About window shows the command; an administrator runs it once.
3. Scan the code with the camera of the phone and open the address.
4. The first time the phone warns about the certificate, because TcAgent made it itself. Compare the fingerprint if you want to be sure,
   and go on. TcAgent keeps the certificate for a year, so the phone usually remembers it; some browsers ask again after a while.

**No warning at all:** install the certificate from **Never see the warning** in the About window on the phone, once. Bring the file to
the phone yourself (mail, cable); it is not offered over the connection it is meant to secure. It is good for the addresses this PC has
now and for nothing else: the key that could sign other certificates is thrown away at once. When the PC gets another address or after
a year, a new one is needed, so give the PC a fixed address. To start again, delete
`%LOCALAPPDATA%\TcAgent\web-advisor\phone-certificate.pfx`; remove the old certificate on the phone, too.

- A code is good for one phone and for two minutes. **New code** connects another one, up to five.
- The access closes by itself after an hour, with **End access**, and when the web Advisor ends.
- The About window lists the connected phones; **Disconnect** removes one at once.
- A phone never changes anything: no saving or deleting of views, documents and templates, no orders for the engineer. The setting says whether
  it sees views only or may also use the chat and the documents.
- The access listens on one address of the PC only: the network with the way to the internet, or `TCAGENT_WEB_PHONE_ADDRESS`.
  The port is `TCAGENT_WEB_PHONE_PORT` (8852).
- Who can open the page on this PC or in its HMI can also connect a phone while the setting is on.

## QR codes for the I/Os (trial)

A sticker on a sensor, a valve or a terminal opens on a phone what the PLC sees there. It needs the setting **Connect a phone**, an open
project and a phone that is connected as described above.

<p><img src="img/web-advisor/scan.png" width="640" alt="On the phone: the sticker of a sensor in the camera, and the page it opens with the state now, the YT graph, the recording and the terminal on the bus"></p>

**The names** are the reference designations of the electrical drawing, when the I/O tree has them: `+BP1-110S2:4` as the name of a channel,
`+S1-611K4 (EL1018)` as the name of a terminal. Else it is the comment of the variable, else its name. You can write another text.

**Without a sticker:** the name and the graph button of each linked signal in the list open the same diagnosis on the PC.

**A whole bus:** right click on the EtherCAT master - or on a terminal or coupler - in the project tree of the IDE > **QR codes for the I/Os
(TcAgent) ...**. The page opens with all linked signals and all terminals with linked signals below that node selected; then only **Stickers as PDF** is
missing. After an extension of the machine **Only without a code yet** leaves the new ones.

<p><img src="img/web-advisor/io-context-menu.png" width="337" alt="The context menu of the EtherCAT master in the project tree with the entry QR codes for the I/Os (TcAgent)"></p>

**Single ones:** tab **Views** > **QR codes for I/Os**. The list shows the terminals of the saved project with the linked PLC variables. Tick
signals or whole terminals, correct the text, choose the format and the first free label, press **Stickers as PDF** and print
it at 100 %.

![The list of the I/Os: three signals selected for stickers](img/web-advisor/io-list.png)

**The format:** there are A4 sheets, labels of DYMO, NIIMBOT and Brother printers and a flag that is folded around a cable. **Own format ...**
starts with the chosen one: size of the sheet (for a label printer: of one label) and of the labels, margins, place and size of the code, how
often each label is printed, up to five lines of text with designation, comment, variable, terminal and channel, with a picture of the result.
The formats are kept for all projects of this PC in `%LOCALAPPDATA%\TcAgent\web-advisor\sticker-formats.json`; copy the file to pass them on.

<p><img src="img/web-advisor/stickers.png" width="640" alt="Stickers with QR code, reference designation, comment and variable"></p>

**Other programs:** **Files for other programs** makes a ZIP file with

- `labels.xlsx` and `labels.csv`: a row for each label with text, designation, terminal and the content of the QR code. Software of label
  printers reads such a table and makes the code from the column **QR code**.
- `svg`: each label as a drawing in its real size, for a laser or an engraver. The code is made of closed outlines that do not overlap. **Inverted** in the
  format is for material that gets bright, e.g. anodised aluminium. Text is text: some laser programs want it converted to curves first.
- `png`: each label as a picture with 300 dpi, for apps that take pictures only.

**Scan:** open the web Advisor on the connected phone and press **Scan**. The code on the sticker holds no address, only the mark of the plant and an ID, e.g.
`TCA:7K3FQ:S12`: the PC may get another address and the stickers stay, a phone that is not connected can do nothing with it, and a sticker of another
plant is recognised as such. The pictures of the camera stay on the phone, **Light** helps in a dark cabinet.

The page shows the state now, a YT graph of the last 30 seconds, 2 or 10 minutes - also from before the scan, because TcAgent keeps the changes of
signals that have an ID while the web Advisor runs -, a recording every 20 ms for short pulses, and the way from the EtherCAT master over the couplers to the terminal with their state on the bus. The code of a
terminal shows all its signals. **Add more signals** collects: every code you scan next goes onto the same page, up to eight, for example the
two valves and the two switches of a cylinder.

**The I/Os may change, the stickers stay.** The ID in the code is fixed, there is no variable and no terminal in it. What it belongs to is
in `.tcagent/web-advisor/labels.json` beside the solution; keep this file with the project, also in version control. After a change of the project
TcAgent finds the signal again:

| Change | What happens |
|---|---|
| Signal linked to another channel or terminal | found by its variable |
| Variable or terminal renamed | found by the channel; TwinCAT keeps the Id of a terminal when it gets a new name |
| Both at once, or the terminal replaced by another product | TcAgent does not guess: the list shows it in red, **Assign again** gives it a new signal |

**Keep the new places** stores what was found again; printing and assigning do it, too. An ID is never given twice.

Good to know:

- **Allow the camera** when the browser of the phone asks. Without it, or in a browser that refuses it, **Take a photo instead** works as well.
- The camera app of the phone shows only the text of a code: the web Advisor reads it.
- The mark of the plant is made with the first codes and is in `labels.json`. A copy of the project for another machine has the same mark; delete the
  file there before you print, else a sticker of one machine opens the signal of the other.
- The list is the *saved* project. If another configuration runs on the machine, wiring and state do not match; the bus state is shown only when
  the terminals on the bus are the ones of the project.
- The bus state is there for EtherCAT. A signal of a terminal without communication may still show its last value: look at **Terminal and bus** first.
- The graph has a value about every half second (from 41 signals on every second). Shorter pulses are only in the recording.
- TcAgent reads signals with an ID, and those opened from the list in the last half hour, about twice a second as long as the web Advisor runs (from 41 signals on once a second, at most 1000 signals), many of them with one request.

## Reference documents

With the setting **Reference documents** (`TCAGENT_WEB_DOCS`, page Web Advisor, default off) the page uses the documents that are
registered in the tab **Reference** of the Knowledge window - the wiring diagram, manuals, lists:

- **In the chat:** "Which fuse belongs to the belt drive?" - the answer names the document and the page as a link.
- **In the tab Knowledge**: the list of the documents, and a search without AI with the best pages of all of them. Its address is `/docs`.
- **A click** opens the document over the page, a PDF on the page of the hit (the viewer is the one of the browser); **Close** ends it.
  A Word document is downloaded.

![The tab Knowledge: explanations, manuals and wiring diagrams by category](img/web-advisor/knowledge.png)

What to know:

- Everyone who can open the page can read **all** of these documents, and the text the chat reads goes to its AI.
- Markdown files (`.md`) are written for the agent: the chat uses them, but the tab Knowledge does not show them and an answer has no
  link to them. Give the operator a PDF, Word, HTML or text file.
- Only files: web addresses and the folders you share with the TcAgent Chat are left out.
- The text of a drawing is searched - device tags, terminals, part lists - not its lines. A scan without text cannot be searched,
  a file over 50 MB neither; the search says so. The first search reads all documents and takes longer.

### Categories are folders

The tab Knowledge sorts the documents by the folder they are in, and calls a category exactly like the folder: `Wiring diagrams\Station 10`
below a registered folder is the category *Wiring diagrams / Station 10*. A document that lies directly in the registered folder has the
name of that folder. The buttons above the list show one category. There is nothing else to maintain: rename or move a folder in the
Explorer, and the page follows within a minute.

### Explanations as documents

Ask the chat to explain something, "with a schema" if you like: it draws the parts and links as a diagram in its answer. The agent only
names the boxes and links; the page checks and draws them.

**Keep as document** below an answer keeps it, with its diagrams, under a name and in a category (a folder that is there, or a new one).
Only this button writes, never the agent. The document is then in the tab Knowledge and in the tab Reference of the IDE, and the chat finds it.

- It is marked **written by the AI, not checked** with its date and question, until somebody presses **Mark as checked**. The chat is
  told so, too, when it uses the document for a later answer.
- The buttons above an open document stay while it is scrolled. **-** and **+**, two fingers or Ctrl and the mouse wheel change its size,
  **100 %** sets it back; the page remembers it. A PDF has the buttons of its viewer.
- **As PDF** makes a PDF of it inside the page, to download or print. The PC of TcAgent needs Microsoft Edge or Google Chrome for it.
- The pencil in the list changes name and category or deletes it. Documents that were not kept here are never changed, moved or deleted.
- With `--no-page-edit` nothing can be kept or changed.

Where they are kept says the setting **Where documents are kept** (`TCAGENT_WEB_DOC_FOLDER`):

| Setting | Folder |
|---|---|
| empty | `%LOCALAPPDATA%\TcAgent\web-advisor\documents\<project>`, outside the PLC project |
| `project` | `.tcagent\knowledge` of the project, in the version control with it |
| a path | a folder of your own, also a network drive |

They are Markdown files with a small head (question, date, checked), so any editor opens them. At most 500 documents of 40 000 characters.

## What keeps it read-only

- **The page's own endpoints** only read over ADS and read files; the only files they write are their own
  (see [What is kept where](#what-is-kept-where)), never code. A test checks that their code has no ADS write call.
- **Views** are data: only the blocks and properties of the kit are accepted, and none of them can express a write. Texts of a view
  and of the PLC are shown as text. The browser runs only the scripts TcAgent brings along (content security policy).
- **The chat** runs Claude Code without a window with **no built-in tools** (`--tools ""`: no shell, no file access, no web, no skills;
  what is not allowed is refused, whatever mode your own Claude settings name; needs a current Claude Code) and with one MCP
  server only: TcAgent started in the **diagnosis role** (`TCAGENT_ROLE=diagnosis`, `TCAGENT_MODE=ask`). That server lists
  and runs only an allow list of reading tools - `ads_read`, `ads_symbols`, `tc_plc_state`, `tc_condition`, `tc_plc_read`,
  `tc_plc_search`, `tc_plc_references`, `tc_tree`, `tc_status`, `tc_io_vars`, `tc_lib_signatures`, `tc_version` and
  `tc_advisor` with `list`, `stats`, `watch_list`, `watch_check`, `tc_lessons` with `search` - and refuses every other tool by name, plugin tools too.
  Tools that read but compile, open a project, move the editor or write files (`tc_build`, `tc_check`, `tc_open`,
  `tc_editor_open`, `tc_export` ...) are not in the list. The chat reads the target of the settings only, no other controller.
- **An order** the chat writes is shown in full before a person hands it over. Invisible characters are removed, and the order says in
  its first line that it comes from the operator chat and has to be checked.
- **Only this PC:** the server answers only requests from this PC for `localhost`, `127.0.0.1` or `[::1]` (a foreign web page that points its
  own name at this PC is refused). A request that starts something (`POST`) needs JSON and the header `X-TcAgent-Request: 1`,
  which a foreign page cannot send. The browser marks requests from another web page; those get no data either (`/api/...`).
  There is **no login**: whoever can start a program or a browser on this PC, also as another Windows user, can read and ask here.
- **Reference documents** are off until you allow them. The server hands out only files of the registered folders; an address holds an
  id, never a path. HTML and XML are shown as plain text, so nothing of a document runs in the page.
- **Limits** protect the runtime: at most 50 symbols per read, 60 live values
  per page (more than 20: at most twice a second), 8 trace channels, 10 ms interval, 120 s per trace,
  2 traces, 2 chats and 12 open live views at a time, and only the PLCs on the ADS ports 851 to 858 and the one of the settings.
- **Audit:** the server's start and stop, every trace, every question and every saved or
  deleted page go to `audit.jsonl`.

## What is kept where

All on this PC. Below `%LOCALAPPDATA%\TcAgent\web-advisor`, outside the PLC project:

| Folder or file | Content | Kept |
|---|---|---|
| `pages\<project>` | views, templates of questions (`prompts`), replaced versions (`history`) | until deleted, 20 versions per view |
| `conversations\<project>` | the saved [conversations](#conversations) | 90 days after the last use, at most 200 per list |
| `rated` | question and answer of a [thumb down](#rate-an-answer) | 90 days |
| `documents\<project>` | [explanations kept as documents](#explanations-as-documents), or in the folder of the settings | until deleted |
| `languages` | texts of the page in added [languages](#languages) | until deleted |
| `sticker-formats.json` | formats of the [stickers](#qr-codes-for-the-ios-trial) | until deleted |
| `phone-certificate.pfx` | certificate for the [phone](#a-phone-trial) | one year |

In the project, below `.tcagent`: `advisor` (orders a person handed over) and `web-advisor\labels.json` (IDs of the QR codes). Trace, questions,
saved and deleted views are in the audit log.

## Limits of this version

- Only this PC can open the page, and phones connected as a [trial](#a-phone-trial). Access for a plant, with users and roles, is not built yet, so all people at one PC share its [conversations](#conversations).
- The chat needs Claude Code. Two conversations at a time; a third one takes the place of the one that was quiet longest.
- No messages of the TwinCAT EventLogger, no recording with the TwinCAT Scope, no history from before the page was opened.
