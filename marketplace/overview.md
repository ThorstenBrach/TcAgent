# TcAgent – your AI agent for TwinCAT 3

**From the idea to the running machine.** Claude, GitHub Copilot, Gemini or ChatGPT/Codex work **inside your running TwinCAT 3 IDE**
and in your CI pipeline: specify, write and check PLC code, build, test with TcUnit, configure and link I/O, commission and control the runtime – by your rules.

![One prompt: the agent writes a function block, builds with 0 errors and runs TcUnit tests](https://raw.githubusercontent.com/ThorstenBrach/TcAgent/main/docs/img/tcagent-demo.gif)

*Real screen recording in Visual Studio 2022 with TcAgent 0.58, waiting time sped up. [Full video (60 s)](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/img/tcagent-demo.mp4)*

## What you get

* **An MCP server for your AI client.** Claude Desktop/Code, GitHub Copilot (in Visual Studio and the CLI), Gemini CLI and
  Codex CLI get tools for the TwinCAT Automation Interface. On first start TcAgent asks whether it should register itself
  in the clients it finds; every changed config file is backed up.
* **TcAgent Chat** in Visual Studio (*View > Other Windows > TcAgent Chat*) and the **inline question** in the editor
  (**Ctrl+Shift+Q**): ask about the object, line or selection you are working on. Your conversations are listed beside the chat with
  tokens and cost, and with Claude Code you can add a message while the agent still works. A chime with a spoken notice (optional,
  English and German) and a flashing taskbar button tell you when the agent waits for you. Rate each answer with 👍 / 👎 and
  see in the Knowledge window which model and which skill does well – the ratings stay on your PC or in your team folder.
* **PLC code:** read, change (optionally as a diff to approve), create POUs, methods, properties, DUTs and GVLs; SFC step
  chains as text; the whole project as plain-text `.st` files for reviews and Git diffs.
* **Check and build:** "check all objects" without generating code, a real build before activation, compiler and runtime
  messages kept apart.
* **Library APIs:** full interfaces of referenced libraries, also compiled ones, so the agent never invents an API.
* **Tests:** TcUnit tests run from the **TcUnit Tests** window, by the agent or on the command line; skeletons of test
  suites for an FB.
* **I/O and system:** EtherCAT scan, devices and terminals offline, bulk links, tasks, real-time cores, routes.
* **Editor helpers:** formatter (**Ctrl+Alt+F**), logic view of a condition (**Ctrl+Alt+B**), inline scope of a variable
  (**Alt+click**).
* **Diagnosis:** the agent reads the call stack after a PLC exception or from a core dump, and the watch lists of the IDE.
* **Web Advisor** (experimental): a read-only page for the operator, in the browser or inside your HMI – questions in plain language,
  views with live values, step chains, documents. Off until you switch it on:
  [Web Advisor](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/WEB_ADVISOR.md).
* **Guardrails:** nothing reaches a PLC without a clean build, an allowed target and your confirmation. Policies,
  coding rules and risk rules per user, project, team or company; every write is logged.
* **Pipelines:** the same steps without an AI on a build agent – unit tests, software- and hardware-in-the-loop.

![The Web Advisor: why does station 3 not start?](https://raw.githubusercontent.com/ThorstenBrach/TcAgent/main/docs/img/web-advisor/chat.png)

## Requirements

* Windows 10 or 11
* Visual Studio 2022 (Community, Professional or Enterprise, 64-bit) with TwinCAT 3.1 XAE (tested with builds 4024 and 4026)
* TE1030 license (TwinCAT 3 Documentation Generation)
* **At least one AI command-line client, installed and signed in** – Claude Code, GitHub Copilot CLI, Gemini CLI or
  Codex CLI – or OpenCode with a local model (Ollama, LM Studio; no cloud account, preview:
  [Offline operation](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/OFFLINE.md)). The TcAgent Chat window runs
  one of them; TcAgent does not bring a client, a model or an AI subscription.
  Install commands and sign-in: [Installation – AI clients](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/INSTALLATION.md#5-install-and-sign-in-to-ai-clients).
  Claude Desktop and Copilot Chat in Visual Studio can use the TcAgent tools too, but not the chat window.

No scripts, no administrator rights and no .NET installation are needed: the package brings `TcAgent.exe`
(self-contained) and copies it to `%LOCALAPPDATA%\TcAgent\app\<version>\` on first start.

**TwinCAT XAE Shell only (no Visual Studio 2022)?** The shell cannot install from the Marketplace. Use the package
`TcAgent-XaeShell-<version>.zip` from the [releases](https://github.com/ThorstenBrach/TcAgent/releases), see
[Installation – Only the XAE Shell](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/INSTALLATION.md#only-the-xae-shell-no-visual-studio-2022).

## Getting started

1. Install an AI command-line client and sign in ([how](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/INSTALLATION.md#5-install-and-sign-in-to-ai-clients)).
2. Install the extension and restart Visual Studio 2022.
3. Open your TwinCAT solution. TcAgent sets itself up and asks whether it should register itself in your AI clients.
4. Ask your agent: *"Connect to TwinCAT and show me the PLC project tree."* – or press **Ctrl+Shift+Q** in the code.

Guides: [Installation](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/INSTALLATION.md) ·
[User guide](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/USER_GUIDE.md) ·
[Tools](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/TOOLS.md) ·
[Web Advisor](https://github.com/ThorstenBrach/TcAgent/blob/main/docs/WEB_ADVISOR.md) ·
[Security](https://github.com/ThorstenBrach/TcAgent/blob/main/SECURITY.md) ·
[Changelog](https://github.com/ThorstenBrach/TcAgent/blob/main/CHANGELOG.md)

## Feedback and license

Questions and bugs: [GitHub issues](https://github.com/ThorstenBrach/TcAgent/issues).
TcAgent is open source under the [MIT license](https://github.com/ThorstenBrach/TcAgent/blob/main/LICENSE).
TwinCAT and Beckhoff are trademarks of Beckhoff Automation GmbH; TcAgent is an independent project and not affiliated
with Beckhoff.
