# Modules and plugins

TcAgent's tools come in **modules** that can be switched on and off, and **plugins** add tools of your own as separate
programs. Both are set up on the same levels as the knowledge ([KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md)): company
(`TCAGENT_COMPANY`), team (`TCAGENT_TEAM`), user (`%LOCALAPPDATA%\TcAgent`) and project (`<solution>\.tcagent`).

## Modules

| Module | Tools for |
|---|---|
| `core` | connection, project tree, reading and writing PLC code, build, coding rules, policy, feedback – always on |
| `plc-code` | plain-text ST, refactoring, editor navigation, SFC, PLCopen export/import, library signatures |
| `test` | TcUnit runs and results, test skeletons, static analysis (needs `runtime`) |
| `runtime` | activate, PLC login/start/stop, call stack and core dumps, watch lists, ADS read/write, runtime backup, run mode, boot project |
| `io` | I/O devices, scan, variable links, mapping |
| `motion` | NC axes and their links |
| `hmi` | TwinCAT HMI pages, controls, symbols |
| `scope` | Scope View configurations and recordings |
| `safety` | reading the TwinSAFE configuration (never changed) |
| `docs` | project documentation, user manual, static risk analysis and its rules |
| `knowledge` | documents, knowledge levels, skills, workflows, lessons learned, improvement proposals, sources |
| `packages` | TwinCAT packages, libraries, library lock file, SBOM |
| `system` | new solutions and PLC projects, tasks, licenses, real time, CoE, routes, TcCOM, variants, archive |
| `plugin:<id>` | every plugin is a module of its own |

A switched-off module is not in the tool list of the AI client – a shorter list costs fewer tokens and makes the
choice of the right tool easier. If the agent still calls one of its tools, the answer names the module and how to
switch it on. A module that needs a switched-off one is off as well (`test` without `runtime`). The command line
(`TcAgent.exe check`, `tcunit`, `ci` …) is not affected: pipelines keep every function.

`modules.json` on a level:

```json
{ "off": ["hmi", "scope"], "on": ["motion"], "locked": ["hmi"] }
```

The later level wins (company → team → user → project), except for modules that the company or team level lists under
`locked` – a user or project cannot change those. `core` cannot be switched off.

Knowledge follows the modules: skills, workflows, prompts, rules and lessons with `tcagent-requires-module` wait while their
module is off, and those that only name its tools get a note ([KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md)).

```
TcAgent.exe modules                                  the state of every module and where it was set
TcAgent.exe modules --solution <sln> --json          the same with the project level, as JSON
TcAgent.exe modules disable hmi                      switches it off for you (user level)
TcAgent.exe modules enable scope --level project --solution <sln>
```

The same in the IDE: tab **Modules** of the TcAgent Knowledge window – a search box on top (Ctrl+F) that narrows
both lists, a check box per module for you or for this project, the plugins with their state and **Approve plugin …** (only a mouse click approves). A running AI client sees
a change without a restart: after **Reload** in the TcAgent settings window (or `TcAgent.exe reload`) every running
TcAgent server reads `modules.json` and the plugins again within two seconds and tells its client that the tool list
changed (`notifications/tools/list_changed`). When an agent connects to another solution, TcAgent
reads its project level and tells the client that the tool list changed (`notifications/tools/list_changed`).

Every module and plugin has an app icon in the tab **Modules**: a tile with rounded corners, 32×32 in the lists (next to
the name and the description) and 64×64 in the details of the selected one. A built-in module shows a white symbol on
its own colour; a plugin shows its own icon (see `icon` below) or a puzzle piece on a neutral tile. A module or plugin
that is switched off, locked or not ready has a grey, half transparent tile. In High Contrast the tiles have no colour,
only an outline and the symbol in the text colour. The tiles are vector graphics or drawn for the display scale, so they
stay sharp at 150 and 200 %, and follow a change of the theme at once. `TcAgent.exe modules --json` gives every module
its `icon` (the key of a built-in module – `core`, `io`, `motion` … – or the full path of a plugin's icon file, `plugin`
for the default) and its tile `color`.

## Plugins

A plugin is a folder `<level>\plugins\<id>\` with a `plugin.json` and a program in any language that speaks
[MCP](https://modelcontextprotocol.io) over stdin/stdout – an existing MCP server can be used as it is.

```json
{
  "id": "todo-finder",
  "name": "TODO finder",
  "description": "Lists the TODO and FIXME comments of the PLC code.",
  "version": "1.0.0",
  "command": "powershell.exe",
  "args": ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", "server.ps1"],
  "tools": { "find_todos": "read" },
  "timeoutSec": 300
}
```

- `id`: lower-case letters, digits and `-`; the tools appear as `x_<id>_<tool>` (`-` becomes `_`), e.g.
  `x_todo_finder_find_todos`.
- `command` / `args`: a relative path is looked up in the plugin folder, which is also the working directory. The
  program gets `TCAGENT_PLUGIN` (its id) and `TCAGENT_SOLUTION_DIR`.
- `tools`: what every tool does – `read`, `write` (changes the project or files) or `runtime` (acts on a PLC). The
  class decides like for a built-in tool: the mode `ask` blocks everything but `read`, the confirmation asks before
  `runtime`, the audit log records every changing call. A tool that is **not declared** counts as changing and is
  confirmed before every call.
  A tool may also be an object with its class and a short description, shown in the install dialog of a package:
  `"tools": { "find_todos": { "class": "read", "description": "Lists the TODO comments of the PLC code" } }` -
  one line, at most 300 characters; a tool without description shows an empty cell. The install dialog also shows what
  each knowledge file of a packaged platform is about: `description` of its front matter, else `title`, else its first
  heading.
- `timeoutSec`: the longest a call may take (default 600, at most 3600).
- `icon`, `iconDark`, `iconBackground` (optional): the plugin's app icon in the Knowledge window, see below.

### Plugin icon

```json
{
  "id": "platform-a-tools",
  "name": "Platform A tools",
  "command": "platform-a-tools.exe",
  "icon": "icons/icon.svg",
  "iconDark": "icons/icon-dark.svg",
  "iconBackground": "#1E6E8C"
}
```

- A path relative to the plugin folder. Absolute paths, `..`, links and URLs are refused – the icon is a file of the
  plugin like any other, so it is part of the plugin's sha256 (approvals and `allowedPlugins` cover it) and travels in
  its `.tcap` package.
- SVG (preferred) or PNG, at most 64 KB. A PNG must have at least 64×64 pixels; 128×128 is recommended (the 64×64
  tile of the details at 200 %). The window draws it for the current display scale. SVG: the shapes `path`, `rect`, `circle`, `ellipse`, `line`, `polyline`, `polygon` and groups `g` with
  `transform`, fill and stroke colours, opacity, `viewBox` and `currentColor`; gradients, text, filters and `<use>` are
  not drawn – use a PNG for such an icon.
- Two kinds of icon:
  - **A full app icon** – an image that fills its square (at least 80 % of it opaque): it becomes the tile, with the
    corners rounded off.
  - **A symbol** – a transparent or monochrome image: it is drawn at about 60 % of the tile on the colour
    `iconBackground` (`#RRGGBB`; without it, or with an invalid value, a neutral grey-blue). It is themed against that
    colour like Visual Studio themes its own images (the brightness is inverted on dark backgrounds, the colours keep
    their hue), so a dark symbol – for example drawn in `currentColor` – turns light on a dark tile. Pick a colour on
    which white text is readable.
- `iconDark`: shown instead of `icon` while Visual Studio has a dark theme.
- An invalid icon (outside the folder, not found, too large, wrong format, broken file) or `iconBackground` never stops
  the plugin: the window shows the default icon or tile colour, the log says why, and so do `TcAgent.exe plugins` (and `--json`: `iconWarning`),
  `plugins inspect` and the plugin's details in the window.
- A **platform** names its icon the same way, in the front matter of its `platform.md` (`icon`, `iconDark`,
  `iconBackground`, relative to the platform folder, the same checks) – see
  [KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md#which-platform-a-project-belongs-to).

TcAgent starts the plugins with the MCP server, lists their tools and passes the calls on. A plugin that ends or does
not start leaves its tools out; the reason is in the log (`%LOCALAPPDATA%\TcAgent\logs`).

### Using TcAgent from a plugin

A plugin reaches TwinCAT through TcAgent: it sends the JSON-RPC request `tcagent/call` with `{ "name": "<built-in
tool>", "arguments": { … } }` on its stdout and gets the result of the tool (`content`, `isError`) back. The call runs
with every check of a call by the agent – target whitelist, mode, TwinSAFE read-only, confirmation, backups before
changes, audit. A plugin cannot call the tools of a plugin, and not those of a switched-off module.

Nothing stops a separate program from opening its own ADS connection or Automation Interface session. Plugins are
programs that run as you – that is why the rules below decide which ones run at all.

### Which plugins run

| Level | Runs |
|---|---|
| company | always (unless the company forbids plugins) |
| user | always (unless the company forbids it) |
| team, project | only after you approved **exactly this content** once: `TcAgent.exe plugins approve <id> [--solution <sln>]` |

The approval is the SHA-256 of all files of the plugin folder (without `.git`): a changed file needs a new approval. A
plugin of a higher level wins over one with the same id further down. The company level's `modules.json` decides about
plugins in general:

```json
{ "plugins": "listed", "allowedPlugins": ["<sha256 of an allowed plugin>"] }
```

`"all"` (default), `"none"` or `"listed"` (only the listed contents – `TcAgent.exe plugins` shows the hash).
`TCAGENT_PLUGINS=0` starts no plugins at all.

```
TcAgent.exe plugins [--solution <sln>] [--json]      every plugin with level, status (ready, needs approval, not allowed …) and folder
TcAgent.exe plugins approve <id> --solution <sln>    approves a project plugin (what it runs and its hash are shown)
TcAgent.exe plugins revoke <id> --solution <sln>
```

### Plugin packages (.tcap)

A plugin goes from one PC to another as **one file**: a ZIP with the extension `.tcap` (TcAgent Plugin) with
`plugin.json` and the plugin's files at its root, a `README.md` and preferably a `LICENSE`. There is no signature; the
package can still be opened with any ZIP tool. A package with paths outside its folder (`..`, absolute paths), `.git` or
`__pycache__`, or without `plugin.json` at the root, is refused.

In the Knowledge window, tab **Modules**:

- **Install plugin …** (or drop the `.tcap` file on the tab) shows name, version, origin, the command it runs, the tools
  with their class, the files and the SHA-256 – and what is installed with that id already. You choose **for me** (user
  level) or **for this project** (`<solution>\.tcagent\plugins`, in Git for the team). Only a mouse click on **Install**
  installs (like **Approve**: no Enter, no keyboard, no UI automation – an agent cannot install a plugin there). That click
  is the approval of exactly this content, so a project package runs without a separate approval.
- A **higher version** replaces the installed one; the old folder is kept in `%LOCALAPPDATA%\TcAgent\removed\plugins\`.
  The same or an older version only with the box **Replace anyway**.
- **Uninstall** moves a plugin of the user or project level to `%LOCALAPPDATA%\TcAgent\removed\plugins\` (the Storage tab
  removes it there after 90 days). Plugins of the company or team level, or from a source, can only be switched off.
- **Pack plugin …** writes the selected plugin (or a folder you pick) as `<id>-<version>.tcap`.
- The company rules (`"plugins": "none"` or `"listed"`) apply to packages too; a plugin of the same id on the company or
  team level wins, so the package is refused.
- A double click on a `.tcap` file in Windows installs nothing – TcAgent registers no file type.

<p><img src="img/knowledge/plugin-install.png" width="750" alt="Install plugin: name, version, origin, the command it starts, tools and SHA-256"></p>

```
TcAgent.exe plugins pack <folder> [--out <file.tcap>]
TcAgent.exe plugins inspect <file.tcap> [--solution <sln>] [--json]       what the package contains, installs nothing
TcAgent.exe plugins install <file.tcap> [--level user|project] [--solution <sln>] [--force]
                            [--knowledge|--no-knowledge] [--replace-knowledge] [--knowledge-git] --yes
TcAgent.exe plugins connect <platform-id> [--repository <url>] [--ref <branch|tag>]
TcAgent.exe plugins uninstall <id> [--level user|project] [--solution <sln>]
```

`install` without `--yes` only shows the content; `--yes` installs and approves exactly this content. Running TcAgent
servers read the plugins again within seconds (like `TcAgent.exe reload`). If the plugin is running, an uninstall or an
update first has the running servers stop it and retries for a few seconds; if the folder is still in use after that,
the plugin no longer runs and its folder moves to `removed\plugins` at the next start (an update then reports the folder
"in use" and keeps the old version). If an install with `--force` (or an update) fails after the old version went to
`removed\plugins`, the old version is put back; if that fails too, the error names the backup folder to move back. Every install and
uninstall is written to the audit log. The example plugin is in [plugins/todo-finder](plugins/todo-finder) and as a
package in [plugins/todo-finder-1.0.0.tcap](plugins/todo-finder-1.0.0.tcap).

#### Platform knowledge in a package

A package may bring the knowledge of the platform its tools are made for: one folder per platform under `platforms/` at
the root of the package, in the standard platform layout ([KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md)):

```
platform-a-0.2.0.tcap
├── plugin.json, README.md, LICENSE, bin\...
└── platforms/
    └── platform-a/                   the platform id: lower-case letters, digits and '-'
        ├── platform.md               required (name, if given, = the folder name; detect-libraries / detect-terms)
        ├── knowledge/  coding-rules/  risk-rules/  lessons/  prompts/
        └── skills/<name>/SKILL.md    workflows/<name>/WORKFLOW.md
```

The install copies each platform into the **standard platform folder of the same level** – for me:
`%LOCALAPPDATA%\TcAgent\platforms\<id>`, for this project: `<solution>\.tcagent\platforms\<id>` (a project level of
its own between the user's platform folder and the project) – so the normal platform mechanism loads it: detection by
`platform.md`, `.tcagent\config.json`, the platform question of the agent. A marker `.tcagent-plugin.json` (plugin,
version, hash, time, the files of the package) in the platform folder says which plugin put it there.

| what is there | what install does |
|---|---|
| nothing | installs the platform |
| the folder of the **same plugin** (marker) | replaces it (update): the old folder goes to `%LOCALAPPDATA%\TcAgent\removed\platforms\`; files you added there (not in the marker's list) are carried over |
| a folder without marker or of **another plugin**, or a platform of the same name on the company level, in `TCAGENT_PLATFORMS` or on the other level | **keeps it**; replaced only with `--replace-knowledge` (the box **Replace existing platform**) – the old folder goes to `removed\platforms` |

- `--knowledge` is the default; `--no-knowledge` installs the plugin only. In the window: the box **Install knowledge
  (platform &lt;id&gt;)**, on by default; **Replace existing platform** shows only when there is a conflict on the chosen
  level. Install still needs the mouse click.
- `inspect` (and the dialog) lists the platforms with their skills, rule files, workflows, knowledge files and prompts,
  and per level where they would go and what is in the way (folder, which plugin installed it, the platform elsewhere).
- **Uninstall** moves the platforms whose marker names the plugin to `removed\platforms` (files you added move with
  them – they are kept there 90 days like the plugin). An **update** replaces them together with the plugin and moves
  away the platforms the new version no longer brings.
- Every platform install, replacement and removal is written to the audit log; running servers pick the platform up with
  the same reload as the plugin.
- **The plugin folder keeps its copy of `platforms/`.** The installed plugin folder is exactly the package content, so
  its SHA-256 is the package hash: the approval of a project package (the click) and the company allow list
  (`"listed"`) stay valid for the installed plugin, and the next update has the old content to compare with. The copy in
  the plugin folder is not read as knowledge – only the platform folder is.
- **As a Git repository** (pull, merge and pull requests in the Files tab): the `platform.md` names the repository of
  the platform –
  ```
  ---
  name: platform-a
  metadata:
    tcagent-repository: https://git.example.com/automation/platform-a.git
    tcagent-ref: main
  ---
  ```
  On the user level the install can then **clone** the repository at that ref into the platform folder instead of
  copying the packaged files: the box **Set up as Git repository** in the dialog (shown only when Git is installed and
  the repository answers – `git ls-remote`), `--knowledge-git` on the command line. The default stays the copy. When
  the clone is not possible (no Git, not reachable, the clone fails) the copy is installed and the result says why. The
  marker gets `git: true`, the repository and the ref, and is excluded from Git (`.git\info\exclude`). The project level
  always gets the copy – it is versioned in the project's own repository.
  - The **Files tab** shows a Git line for the clone (level `platform:<id>`; a platform repository in `TCAGENT_PLATFORMS`
    as `repo-platform:<id>`): **Fetch**, **Pull** (fast-forward), **Pull & Merge** (`git pull --no-rebase`; conflicts
    open in the merge window of Visual Studio like *Update and merge* of a source, and stay marked in the file – resolve
    them, then **Commit …** finishes the merge), **Commit …** and **Push**. With a remote on GitHub, Azure DevOps or
    GitLab the push goes to a new branch `tcagent/<user>-<time>` and names the link for the pull request (GitHub), never
    directly to the main branch.
  - **A file share is enough** – no Git server needed. `tcagent-repository` also takes a UNC path
    (`\\server\share\platform-a.git`), a drive path (`D:\Repos\x.git`, also with `/`), a path with spaces and
    `file:///…`. Put a bare repository there (`git init --bare \\server\share\platform-a.git`, then push the
    platform into it). A file share has no pull requests: **Push** goes directly to the tracked branch (fast-forward);
    when it is rejected because someone else pushed first, **Pull & Merge**, then Push again. The Files tab says so in
    the Push tooltip. When Git refuses the share because it belongs to another user ("dubious ownership"), the message
    names the command to run once: `git config --global --add safe.directory "<path>"` – TcAgent does not change the
    Git configuration itself. Addresses starting with `-` or containing quotes or control characters are refused.
  - **Connect to repository …** (Files tab) or `TcAgent.exe plugins connect <platform-id> [--repository <url>] [--ref
    <branch>]` turns a copy into a clone later: clone first, then the copy moves to `removed\platforms`; files you added
    to it are carried over (not committed).
  - An **update** of the plugin never replaces a clone: without local changes and unpushed commits it fetches and moves
    to the ref (fast-forward); otherwise it keeps the folder and says so (Commit, Push, Pull & Merge first).
  - **Uninstall** moves the clone to `removed\platforms` as it is (`.git` included) and warns about uncommitted changes and
    commits that are on no remote.
  - The plugin folder and its hash do not change: the approval and the allow list are the same as with the copy.
- `pack` and `inspect` refuse a platform without `platform.md`, an id that is not lower-case letters, digits and `-`, a
  `platform.md` that names another platform, loose files directly in `platforms/` and a marker file in the package; the
  path rules of the package (no `..`, no absolute paths, no `.git`) apply to `platforms/` too.

### Knowledge that needs a plugin

A skill, workflow, prompt, rule or lesson names the plugin it cannot work without in its metadata, with the versions that fit
(`tcagent-requires-plugin: line-check >=1.2 <2.0`, see [KNOWLEDGE_LAYERS.md](KNOWLEDGE_LAYERS.md)). The version is the
`version` of `plugin.json`, so raise it when tools or their behaviour change. Without a fitting plugin that is ready and
switched on, it is not installed from a source and does not take effect.

### Fault signals for the Advisor

A plugin can tell the Advisor ([ADVISOR.md](ADVISOR.md)) how its platform reports faults: an `advisor.json` next to
`plugin.json`. `platform` limits it to projects of that platform; `skill` names the skill a diagnosis loads; `signals` are fixed fault signals in the format of
`.tcagent\advisor-watch.json`. Both apply while the plugin is ready and switched on. Where the variable names differ from
project to project, the skill says how to find them, and the agent adds them to the project with `tc_advisor action=watch_add`.

```json
{ "platform": "platform-a", "skill": "platform-a-diagnose", "signals": [ { "symbol": "GVL_PlatformA.nState", "when": "& 128", "text": "Error bit of the state" } ] }
```

### Example

[`docs/plugins/todo-finder`](plugins/todo-finder) is a complete plugin in Windows PowerShell: one tool that runs
`tc_plc_search` through `tcagent/call`. Copy the folder to `%LOCALAPPDATA%\TcAgent\plugins\todo-finder` and run `TcAgent.exe reload`
(or restart the AI client).
