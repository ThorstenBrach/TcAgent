# Security

TcAgent gives AI agents access to a development environment that can **control real machines**:
activate configurations, start and stop the PLC, write variables. Use it accordingly.

## Ground rules

* **Safe by default:** Without configuration, runtime actions are only allowed on this PC
  (`TCAGENT_ALLOW_TARGETS=local`). Enable other target systems deliberately and one at a time - in Tools > TcAgent settings >
  Target systems preferably for a limited time; only a person can release a target, the agent cannot.
* **Do not enable machines that can endanger people or equipment** unless a human confirms every
  runtime action (keep per-tool-call confirmation enabled in the client).
* **Confirm runtime actions:** by default (`TCAGENT_CONFIRM=runtime`) you are asked before every activation, PLC
  start/stop, change of the boot project and ADS write; `all` asks before project changes as well. If nobody can be asked (no question dialog in the
  client, no TcAgentBridge dialog in the IDE) the action is refused; without a question only with `TCAGENT_CONFIRM=off`.
* **Package changes:** `tc_packages_change` checks package ids, versions, feed names and sources against fixed character
  sets and starts `tcpkg.exe` of the program folders elevated, without a shell. A `tcpkg.exe` in
  `%ProgramData%\Beckhoff\TcPkg` is started elevated only with a valid Authenticode signature and when only
  administrators own and may change it and its folders; that TcPkg lets normal users create files in these folders is
  tolerated only with the opt-in `TCAGENT_TCPKG_ALLOW_USER_WRITABLE` (your own settings or the Windows environment, never a
  project), with a warning each time.
* **TcUnit report command:** the `report` command of `.tcagent\tcunit.json` runs only after you approved it once for the
  solution and the command text; TcAgent's own HTML report encodes all texts, links only http(s) URLs and has a
  Content-Security-Policy.
* **Manual test steps are answered by a person only:** the dialog of a manual TcUnit step (PLC library TcAgent,
  `ManualCheckFB` / `UserInputFB`) takes only a click in Visual Studio; there is no tool to answer it, and `ads_write`
  and the runtime restore refuse the handshake (`TcAgentManualQueue`) and the state of these blocks for AI agents. Its
  **Abort test run** is a software stop of the test run - it never replaces the emergency stop of the machine.
* **Choose a mode:** `TCAGENT_MODE=propose` returns code changes only as a diff; `ask` allows read-only access.
* **Audit log** (`%LOCALAPPDATA%\TcAgent\audit.jsonl`) records every write call with its arguments.
* **Stay local:** TcAgent runs as a local process (stdio). Do not expose it over a network or as a public URL.
* **Web Advisor** ([docs/WEB_ADVISOR.md](docs/WEB_ADVISOR.md)): off until a person allows it in the settings. It only reads: its chat runs in a role
  of its own with an allow list of reading tools and without the built-in tools of the AI client. The page answers only this PC, on
  `localhost`, and has **no login**: whoever can open a browser on this PC, also at an HMI that shows the page, can read values and program
  code, ask questions and read the reference documents you allow there. Questions, values and code go to the AI service of the chat; **Chat**
  can be switched off. **Connect a phone** (a trial, off by default) opens one encrypted port in the local network while it is in use, for an
  hour at most, and lets in only phones that scanned the code. Do not forward that port and do not put a proxy in front of the page.
* **Connections it makes by itself:** the VS extension asks `api.github.com` for the releases of TcAgent once a day, after the IDE
  has loaded: an anonymous GET, with the TcAgent version in the User-Agent and nothing about the solution or the user. It also
  fetches the Git repositories of the sources in use once a day (`git fetch`, no pull, no sign-in window), and the tags of the
  knowledge repository TcAgent_Knowledge for a newer built-in knowledge (`git fetch` of the tags; taken over only on a click,
  never in a pipeline). Pipelines, the command line and the agent do not check. The switches are in **⋯ > About**;
  `updates.json` on the company or team level locks them, e.g. `{ "check": false, "sources": false, "knowledgeSource": false,
  "builtinUpdates": false }`.
* **Sources of a project:** a solution can bring its own `.tcagent\sources.json`. Names, addresses, branches and commits in it are checked
  before Git gets them, an entry that is not plain is ignored (see the log), and a network share named by a project is only fetched when you
  browse or update it. Still, open solutions from others only when you trust them, as with any solution in Visual Studio.
* **Predefined source:** the tab Sources offers the repository TcAgent_Knowledge. Nothing is read from it until somebody browses it, and an
  item is only taken over on a click, pinned to a commit. Skills and rules are instructions to the agent: check what you install.
* **Updates are never installed silently.** A download starts on a click; the `.vsix` (or the XAE Shell `.zip`) must match
  `SHA256SUMS.txt` of the release, and **Install** asks before it closes the IDE, installs (VSIX installer / `install-xaeshell.ps1`
  with an administrator prompt) and starts the IDE again. The checksum shows a damaged download. It lies in the same release, so
  it does not protect against a taken-over repository: the packages are not signed. Test builds from `TCAGENT_UPDATE_FOLDER` are
  not checked at all - set it only to a folder you trust (your own build output, a share of your team).
* **Shared folders:** in the TcAgent Chat the user can let the agent read folders outside the solution without asking; what it reads goes
  to the AI provider. Changing a file there still asks. Drives, the user profile, `AppData`, key folders such as `.ssh` and
  system folders are refused. The list is `%LOCALAPPDATA%\TcAgent\shared-folders.json`.
* **Secrets:** No passwords, customer data or license keys in prompts or `tc_feedback` reports.
  Keep in mind that code and context are sent to your chosen AI provider – check whether that is acceptable for your
  project.

## Reporting vulnerabilities

Please do not open a public issue; use GitHub's private reporting feature
("Security → Report a vulnerability") in the repository.

Please include what an attacker can do (and under which conditions), the steps to reproduce and the output of
`TcAgent.exe diag` (versions, no names or paths). Fixes are made in the latest version only - please update first if
you can.
