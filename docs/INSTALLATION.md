# Installation and setup

This guide goes step by step from a fresh machine to the first agent working in TwinCAT.
All commands are in **PowerShell**. Steps that need administrator rights say so – everything else runs as a normal user.

## Quick install (recommended): VSIX

1. Close Visual Studio. Double-click `TcAgent-<version>.vsix` (from the releases, or built with `build-vsix.ps1`).
   It installs per user – no administrator rights. Without a double-click: put `install-vsix.cmd` from the release
   next to the `.vsix` and double-click it (`uninstall-vsix.cmd` removes TcAgent, `update-vsix.cmd` removes it and
   installs the package; both use the `VSIXInstaller.exe` of Visual Studio 2022).
   Or, once it is listed there, install **TcAgent** from the Visual Studio Marketplace: *Extensions > Manage Extensions*,
   search "TcAgent" (same package and same extension, so either way updates the other). The XAE Shell cannot install
   from the Marketplace – it keeps the ZIP package ([Only the XAE Shell](#only-the-xae-shell-no-visual-studio-2022)).
2. Start Visual Studio 2022 with a TwinCAT solution. On first start TcAgent
   * copies itself to `%LOCALAPPDATA%\TcAgent\app\<version>\` (a stable path for the AI clients),
   * generates the Automation Interface interop from your local TwinCAT installation (`%LOCALAPPDATA%\TcAgent\lib\`),
   * asks whether it should register itself in the AI clients it finds (same as `setup-clients.ps1`, with backups).
   The result appears in the **TcAgent Chat** window; the log is `%LOCALAPPDATA%\TcAgent\setup.log`.
3. Sign in to at least one AI client ([step 5](#5-install-and-sign-in-to-ai-clients)). If you install a client later,
   click **⋯ > Set up clients** in the chat window.

Updates: install the newer VSIX – clients are re-registered automatically. Uninstall: *Extensions > Manage Extensions*;
`%LOCALAPPDATA%\TcAgent\` and the client entries stay (backups `*.bak-*` next to each config file).

Later versions: the TcAgent Chat says when one is out (**⋯ > Check for updates** asks right away). **What's new** downloads and checks
the `.vsix`; **Install …** closes Visual Studio (it asks to save), installs the package and starts Visual Studio again with the
same solution. Nothing installs by itself. Test builds of the same version: `TCAGENT_UPDATE_FOLDER`
([USER_GUIDE.md](USER_GUIDE.md#what-the-vs-extension-tcagentbridge-adds)).

If you previously installed the extension with `vsbridge\install.ps1`, run `vsbridge\uninstall.ps1` as administrator
first – otherwise Visual Studio sees the extension twice.

The remaining sections describe the **manual / developer setup** from source.

## 1. Prerequisites

| What | Why | Check |
|---|---|---|
| Windows 10 (1809+) or 11 | | |
| TwinCAT 3.1 XAE in **Visual Studio 2022** | the IDE being controlled (tested with build 4026) | start VS, open a TwinCAT solution |
| TE1030 license (TwinCAT 3 Documentation Generation) | required | TwinCAT license manager |
| .NET 8 SDK | to build TcAgent | `dotnet --list-sdks` |
| Windows SDK or .NET Framework 4.8 Developer Pack | `TlbImp.exe` for the interop assembly | VS Installer under "Individual components" |
| At least one AI client | see [step 5](#5-install-and-sign-in-to-ai-clients) | |

The TwinCAT XAE Shell works as well (TcAgent attaches to `TcXaeShell.DTE`; tested with build 4024). The VS extension (step 3, chat window and inline
question) is built for the shell with `vsbridge\install-xaeshell.ps1` (close the shell first; it builds as a normal user and
then asks for administrator rights for the copy into the shell's folder - `-BuildOnly` only builds, without installing) -
the VSIX itself only installs into Visual Studio 2022. The server (`TcAgent.exe`) for the shell comes from that VSIX: after an
update install the VSIX of the same version (double-click) and run `install-xaeshell.ps1`; on its next start the shell copies
the new server from the VSIX and registers it (the chat window shows "TcAgent server x ≠ extension y" in orange until then -
"⋯ > Set up clients" does it at once, then "New chat").

**Only the XAE Shell, no Visual Studio 2022?** See [Only the XAE Shell](#only-the-xae-shell-no-visual-studio-2022).

### Only the XAE Shell (no Visual Studio 2022)

Since 0.49 TcAgent is meant to work on a PC that has the TwinCAT XAE Shell alone – no Visual Studio, no build tools, no
.NET SDK (**preview**: see "Tested" below). Each release has a package for it: `TcAgent-XaeShell-<version>.zip`.

1. Close the XAE Shell. Download the ZIP; in the Explorer right-click it > Properties > **Unblock**, then extract it into a
   folder of its own. The same in PowerShell, in the download folder (`<version>` as in the file name):

   ```powershell
   Unblock-File .\TcAgent-XaeShell-<version>.zip
   Expand-Archive .\TcAgent-XaeShell-<version>.zip .\TcAgent-XaeShell
   ```

   Without Unblock every file keeps the mark "downloaded from the internet" and the shell does not load the extension -
   the script then stops and says so (up to 0.50.0 it installed anyway: see Troubleshooting). Unblock only a ZIP you
   downloaded from the TcAgent releases yourself.
2. In that folder double-click **install.cmd** - or in PowerShell:

   ```powershell
   powershell -ExecutionPolicy Bypass -File .\install-xaeshell.ps1
   ```

   Confirm the administrator prompt – the extension goes into the shell's folder under Program Files. The script takes the
   prebuilt extension for your shell (`bridge-vs15` for the 32-bit shell, `bridge-vs17` for the 64-bit shell) and the
   server (`tcagent`) – nothing is compiled. `-BuildOnly` only checks the package, without installing.
3. Start the XAE Shell. On the first start TcAgent sets itself up as it does in Visual Studio: the server goes to
   `%LOCALAPPDATA%\TcAgent\app\<version>`, the interop is generated from your TwinCAT installation, and it asks whether the
   AI clients should be set up. Then **View > Other Windows > TcAgent Chat**.

Update: the TcAgent Chat in the XAE Shell offers new versions too - **What's new … > Download** fetches the ZIP and checks it,
**Install …** closes the shell, runs `install-xaeshell.ps1` (administrator prompt) and starts the shell again. By hand: the same
steps as above with the ZIP of the new version, or **update.cmd** from it (removes the installed version, then installs
the package). Remove: **uninstall.cmd** (`install-xaeshell.ps1 -Uninstall`).

How it works without Visual Studio: `TcAgent.exe` is built against the automation interface EnvDTE 8.0, which the 32-bit
shell brings along (Visual Studio 2022 offers a newer, compatible one), and it finds it in the shell's folder.
`TcAgent.exe diag` shows where it was loaded from ("IDE automation (EnvDTE)"). From the source, without the package:
`vsbridge\install-xaeshell.ps1 -Vsix bin\TcAgent-<version>.vsix` compiles the extension (needs Visual Studio 2022 or its
Build Tools) and takes the server from the VSIX.

Tested: the package in the 32-bit shell (VS 2017 base) on a PC that also has Visual Studio 2022 – install without a
compiler, the setup on the first start, the extension 0.49.0 in the shell, and TcAgent controlling the shell with the
shell's own EnvDTE 8.0 (forced with `TCAGENT_IDE_ASSEMBLIES`). **Not tested yet:** a PC without Visual Studio 2022 at all
(something Visual Studio brings along could still be missing) and the 64-bit shell (TcXaeShell64, VS 2022 base, which
gets the extension of the Visual Studio 2022 build). Please report how it works there – tab Feedback or an issue.

Optional, for the Scope and HMI tools: **TE1300 Scope View** (`tc_scope`) and **TE2000 HMI Engineering** (`tc_hmi*`).

## 2. Build TcAgent

Clone with `git clone --recurse-submodules`: the built-in knowledge is the submodule `knowledge\`. In an existing clone: `git submodule update --init`.

```powershell
cd <path>\TcAgent
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

On the first run the script generates `lib\Interop.TCatSysManagerLib.dll` from the type library of your TwinCAT installation
and then builds `bin\publish\TcAgent.exe`.

**Important:** If an AI client that already uses TcAgent is running, `TcAgent.exe` is locked. Quit the client completely
first – for Claude Desktop also via the tray icon ("Quit"), not just by closing the window.

Smoke test without AI (Visual Studio with a TwinCAT solution open):

```powershell
powershell -ExecutionPolicy Bypass -File .\test.ps1
```

## 3. VS extension TcAgentBridge (recommended)

Code, build, tests, I/O and runtime work without the extension. **With** it you also get: cursor and selection,
go to definition, cross-references, library interfaces (including compiled libraries) and the chat window.

```powershell
# build (normal user)
powershell -ExecutionPolicy Bypass -File .\vsbridge\build.ps1

# close Visual Studio, then in a PowerShell started with "Run as administrator":
powershell -ExecutionPolicy Bypass -File .\vsbridge\install.ps1
```

`install.ps1` copies into the Visual Studio installation (Program Files) and therefore needs administrator rights;
without them it stops before changing anything and says so. `-ExecutionPolicy Bypass` only allows the script to run - it
gives no rights. The VSIX (step 3, double-click) needs none.

The extension is copied to `Common7\IDE\Extensions\TcAgentBridge` of the VS installation. To verify after starting VS:
log at `%LOCALAPPDATA%\TcAgent\bridge\bridge.log` (line `==== TcAgentBridge … started, pid=…`; every line carries the pid
of its IDE). **Tools > TcAgent logs** opens it and the other logs (docs/USER_GUIDE.md, "Logs").

Uninstall: `vsbridge\uninstall.ps1` as administrator.

## 4. Configure AI clients

```powershell
powershell -ExecutionPolicy Bypass -File .\setup-clients.ps1 -SolutionDir <folder of your TwinCAT solution>
```

The script

* keeps the settings of TcAgent (`TCAGENT_*`) in **`%LOCALAPPDATA%\TcAgent\settings.json`** – the single source for
  all clients (on the first run they are taken over once from an existing client configuration). Change a setting there
  and run the script again; every client gets the same values. `TcAgent.exe` itself also reads the `env` section of
  `settings.json` at every start (pipelines and the windows of the extension included); a variable that is already set
  in the environment wins,
* registers TcAgent as an MCP server in all clients it finds (Claude Desktop, Claude Code, Copilot in VS,
  Copilot CLI, Gemini CLI, Codex CLI),
* installs the agent guide as the skill **`twincat-tcagent`**: `%USERPROFILE%\.claude\skills\twincat-tcagent\` for Claude
  Code, `%USERPROFILE%\.agents\skills\twincat-tcagent\` for Copilot CLI, Gemini CLI and Codex. Only the skill's name and
  description are in every session; the client loads the guide when a TwinCAT task needs it, and sessions without
  TwinCAT stay free of it. A guide block from earlier versions in the global instruction files
  (`~\.copilot\copilot-instructions.md`, `~\.gemini\GEMINI.md`, `~\.codex\AGENTS.md`) is removed, with a backup.
  `-GuideMode global` writes the whole guide into those global files as before (for a client version without skill
  support), `-GuideMode none` installs no guide on the user level; the choice is kept in `settings.json` (`guideMode`),
  so later runs, e.g. after an update of the extension, keep it;
  with `-SolutionDir` also in the project so it reaches the team via Git: **`AGENTS.md`** is the single source there,
  `CLAUDE.md` and `GEMINI.md` only import it, `.github\copilot-instructions.md` points to it,
* creates the chat window configuration (`%LOCALAPPDATA%\TcAgent\chat-backends.json`).

A file is only written when its content changes; then a backup `*.bak-<date>` is created first (per file the very first backup – the state before TcAgent – and the last 3 are kept). Only the `tcagent` entry is modified.
Clients that are not installed are skipped – after installing one later, simply run the script again.

Never a downgrade: when the clients already use a newer TcAgent (`settings.json`, `server`, and its `TcAgent.exe` still
exists), the script changes nothing and says so - for example when the extension of a second IDE (the XAE Shell) is older
than the one in Visual Studio 2022. `-AllowDowngrade` registers the older version anyway. `settings.json` keeps who did
the last registration and when (`server.registeredBy`, `server.registeredAt`); the chat window shows it in
**About TcAgent**.

Optional parameters: `-Solution <part of the solution path>` (which VS instance), `-AllowTargets <AmsNetIds>`
(see [guardrails](#7-configure-guardrails)).

## 5. Install and sign in to AI clients

One is enough. The **TcAgent Chat** window in Visual Studio / the XAE Shell runs a **command-line client** (CLI):
Claude Code, GitHub Copilot CLI, Gemini CLI or Codex CLI – or OpenCode with a **local model** (no cloud account,
[OFFLINE.md](OFFLINE.md)). Claude Desktop and Copilot Chat in Visual Studio work as MCP
clients outside the chat window, but they cannot drive the chat window.

| Client | Install (PowerShell, normal user) | Sign in | Account |
|---|---|---|---|
| Claude Code | `irm https://claude.ai/install.ps1 \| iex` | `claude`, then sign in in the browser | Claude Pro/Max/Team/Enterprise or API key |
| GitHub Copilot CLI | `winget install GitHub.Copilot` (or `npm install -g @github/copilot`, Node.js 22+) | `copilot`, then `/login` | any Copilot plan; in an organisation the "Copilot CLI" policy must be on |
| Gemini CLI | `npm install -g @google/gemini-cli` (Node.js 20+) | `gemini`, sign in on first start | see Google's notes on which accounts the CLI accepts |
| Codex CLI (ChatGPT) | `winget install OpenAI.Codex` (or `npm install -g @openai/codex`) | `codex login` | ChatGPT plan or OpenAI API key |
| Local model (OpenCode, preview) | `npm install -g @opencode/cli`, plus a model server such as Ollama or LM Studio | none | none – the model runs on your PC or in your network, see [OFFLINE.md](OFFLINE.md) |

For the npm variants install Node.js LTS first (`winget install OpenJS.NodeJS.LTS`, then open a new PowerShell window,
check `node --version`). After installing a client: open a **new** PowerShell window, check `<client> --version`, sign in
once, then click **⋯ > Set up clients** in the TcAgent Chat (or run `setup-clients.ps1`) so the client gets the
tcagent server. In the chat pick the client in the backend selection at the top.

Vendor guides (current versions, company policies, proxies): [Claude Code](https://code.claude.com/docs/en/setup) ·
[Copilot CLI](https://docs.github.com/en/copilot/how-tos/copilot-cli/set-up-copilot-cli/install-copilot-cli) ·
[Gemini CLI](https://www.geminicli.com/docs/get-started/installation) ·
[Codex CLI](https://developers.openai.com/codex/cli).

### Claude Code (Claude, with Pro/Max subscription)

Claude Desktop alone is not enough for the chat window – it needs Claude Code.

```powershell
irm https://claude.ai/install.ps1 | iex
```

If the installer reports that `%USERPROFILE%\.local\bin` is not in PATH:

```powershell
[Environment]::SetEnvironmentVariable("Path", [Environment]::GetEnvironmentVariable("Path","User") + ";$env:USERPROFILE\.local\bin", "User")
```

Then open a **new** PowerShell window, check `claude --version`, run `claude` once and sign in in the browser
(`/exit` quits). Then run `setup-clients.ps1` again.

### GitHub Copilot in Visual Studio

Visual Studio 2022 **17.14** or later. `setup-clients.ps1` writes `%USERPROFILE%\.mcp.json`. In VS open Copilot Chat,
select **Agent** mode, enable the `tcagent` tools via the tools icon and allow tool calls the first
time. This is not the TcAgent Chat window – for that, install the Copilot CLI below.

### GitHub Copilot CLI

```powershell
winget install GitHub.Copilot
```

Or with Node.js 22+: `npm install -g @github/copilot`. Start `copilot` in a new PowerShell window and sign in with `/login`.
For Copilot Business/Enterprise the CLI must be enabled by policy. Configuration: `~\.copilot\mcp-config.json`.

### Gemini CLI

```powershell
npm install -g @google/gemini-cli
```

Needs Node.js 20+. Sign in on first start of `gemini`. Configuration: `~\.gemini\settings.json`
(the tcagent server is marked as trusted there – the guardrails live in TcAgent itself). Google changes which account
types the Gemini CLI accepts – check its [authentication page](https://www.geminicli.com/docs/get-started/installation) if sign-in is refused.

### ChatGPT (OpenAI Codex CLI)

```powershell
winget install OpenAI.Codex
```

Or with Node.js: `npm install -g @openai/codex`. Sign in with `codex login` (ChatGPT subscription or API key).
Configuration: `~\.codex\config.toml`.

## 6. First test

1. Open Visual Studio with the TwinCAT solution (wait until the PLC project is loaded).
2. Start the AI client (restart Claude Desktop completely).
3. Ask: *"Connect to TwinCAT, show me the PLC project tree and build the project."*

With the extension, additionally: open a method, click into a variable name and ask
*"Where is this declared and where is it written?"*

## 7. Configure guardrails

In the client's MCP configuration under `env` (or via parameters of `setup-clients.ps1`):

| Variable | Default | Meaning |
|---|---|---|
| `TCAGENT_ALLOW_TARGETS` | `local` | Target systems for activation, online commands, ADS writes. Comma-separated AmsNetIds; `local` = this PC |
| `TCAGENT_MODE` | `agent` | `propose`: code changes only as a diff (reading, check and build still work, no other changes) · `ask`: read-only |
| `TCAGENT_CONFIRM` | `runtime` | Ask before runtime actions (activate, PLC start/stop, ADS write, start mode, runtime mode, routes, package changes): Yes/No dialog in Visual Studio from the TcAgent Chat, question dialog of the client elsewhere (if it supports MCP elicitation), otherwise a card in the TcAgent Chat of the attached IDE; if nobody can be asked, the action is refused. `all` = also before project changes, `off` = never ask (pipelines, unattended agents - a deliberate setting) |
| `TCAGENT_SOLUTION` | – | Optional: part of the solution path to pin one VS instance. Normally not needed – the TcAgent Chat uses its own IDE; with several open solutions the user picks one from a list |
| `TCAGENT_AUDIT` | `%LOCALAPPDATA%\TcAgent\audit.jsonl` | Log of all write calls |

In addition, every client can require confirmation of individual tool calls – strongly recommended for runtime tools
(`tc_activate`, `tc_plc_online`, `ads_write`) on systems with real hardware.

**Optional: the Web Advisor.** The read-only page for the operator comes with TcAgent and needs no installation of its own. Switch it on in
**Tools > TcAgent settings … > Web Advisor**; it then starts with your project at <http://localhost:8851/>. Its chat needs
Claude Code, signed in on this PC. No firewall rule is needed, except for the trial with a phone: [WEB_ADVISOR.md](WEB_ADVISOR.md).

## 8. Troubleshooting

| Symptom | Cause and fix |
|---|---|
| Tools do not appear in the client | Client not fully restarted (Claude Desktop: quit via tray icon). Check the path in the configuration. |
| A client still runs the old version after `build.ps1` / `build-vsix.ps1` | Files a running client holds are set aside (`*.old-<time>`) and the new ones copied next to them, so the build works while clients run - but a running client keeps its version. Quit the clients (Claude Desktop: tray icon > Quit) and start them again. |
| "No running Visual Studio/XAE instance" | Open VS with a TwinCAT solution; with several instances pick one from the list the client shows, or use `tc_attach pid=…` / `solution=…`. |
| `tc_build` reports 0 errors although the code is wrong | Unused POUs are not compiled during build. Check for compiler errors with `tc_check` ("Check all objects") or `tc_build checkAll=true`. |
| The IDE crashes or says "Cannot insert project" while TcAgent changes the project | The solution is still bound to TFS/VSS source control. `tc_attach` and `TcAgent.exe doctor --solution <sln>` warn about it. Remove the bindings first (File > Source Control > Change Source Control > Unbind, or delete the `Scc*` entries and `.vspscc` files in your own commit). |
| TcAgent Chat: "1 MCP server was blocked by policy: 'tcagent' (Could not fetch the MCP registry policy)", the same CLI works in a terminal | **The CLI cannot reach GitHub's MCP policy through the proxy it got.** Copilot CLI then blocks every own MCP server. The CLIs read `HTTPS_PROXY`/`HTTP_PROXY`, not the Windows proxy, and the chat starts them with the IDE's environment - often an old value (a local proxy helper that no longer runs). Fix: TcAgent settings, page **Proxy** > **Proxy for the chat's AI clients**: `system` (the Windows proxy) or the proxy address, **Test**, Save, then **New chat**. A proxy that needs a Windows sign-in (407) still needs a local proxy helper. The chat shows this hint with the proxy the client got. |
| 32-bit XAE Shell: `tc_status` warns "TcAgent cannot reach its automation interface (ITcSysManager)", `tc_tree` / `tc_editor_context` say "No TwinCAT project bound" (earlier: "no TwinCAT project in the solution") although the solution has a `.tsproj` | **TwinCAT automation interface not registered for 64-bit.** `TcAgent.exe` is a 64-bit process; with the 32-bit XAE Shell (VS 2017 base) every call to the TwinCAT automation interface crosses from 64-bit to 32-bit. That only works when the interfaces of `TCatSysManager.tlb` are registered in the 64-bit registry view as well. Visual Studio 2022 with TwinCAT XAE does this, a PC with only the 32-bit shell may not (seen with build 4024). `TcAgent.exe doctor` shows it in the line "Automation 64-bit". Fix: register the type library for 64-bit once, as administrator, with the script in [Register the TwinCAT automation interface for 64-bit](#register-the-twincat-automation-interface-for-64-bit), then restart the shell and the AI client. Alternatives: the 64-bit XAE Shell (TwinCAT 4026, `TcXaeShell64`) or Visual Studio 2022. |
| "only a PLC project is open" | A `.plcproj` was opened on its own. TcAgent works through the TwinCAT project (`.tsproj`) that contains the PLC project: open the `.sln` or the `.tsproj`. |
| TcUnit output appears as errors | These are runtime messages in the error list; `tc_errors kind=compile` or `tc_test_results` separate them. |
| `tc_ide command=ping` fails | Extension not installed or VS not restarted. Check `bridge.log`. |
| The IDE closes while an agent works (crash) | Look in `logs\tcagent-<date>.log` for `IDE EXIT` (exit code, the TcAgent call at that moment, handles/GDI/USER objects) and in `bridge\bridge.log` for `PREVIOUS SESSION ENDED UNEXPECTEDLY`. For a dump: as administrator create the registry key `HKLM\SOFTWARE\Microsoft\Windows\Windows Error Reporting\LocalDumps\devenv.exe` (or `TcXaeShell.exe`) with `DumpType` (DWORD) = 2; the dumps land in `%LOCALAPPDATA%\CrashDumps`. Send the log lines and the dump with a `tc_feedback` report. |
| A target in `TCAGENT_ALLOW_TARGETS` is refused as "not allowed" | Up to 0.57 the list was only split at commas; separate the AmsNetIds with commas there, or update (semicolons and blanks work too now). |
| Yellow bar in VS "stopped responding … TcAgentBridge" | First export of a large library (runs on the UI thread). Do not disable – afterwards everything comes from the cache. |
| Cursor shows "declaration, line 1" | No click into the editor since VS was opened. Click into the code once. |
| Chat window: attached PDF/images are not read | The Claude backend needs `Read` in `--allowedTools` - TcAgent adds it automatically together with `--add-dir` for the attachments folder; check a custom `chat-backends.json`. |
| Chat window: "… could not be started" | CLI not installed or not in PATH; enter the full path under `exe` in `chat-backends.json`. |
| Chat window: "Claude Code is not signed in or its login has expired" | Click **Sign in** below the message, or run `claude auth login` in a terminal; then ask again. `claude auth status` shows the current state. |
| Chat window with Codex: "interactive approval is unavailable in exec mode" | Fixed in 0.65.0. If it still appears: TcAgent is not registered in `~\.codex\config.toml` - run **⋯ > Set up clients**. |
| Setup message "TcAgent.exe … being used by another process" | An AI client (e.g. Claude Desktop) still runs the previous TcAgent.exe. Quit it (tray icon > Quit), then "⋯ > Set up clients" in the TcAgent Chat. |
| `.tcscopex` shows a plain file icon, "Could not load file with the extension .tcscopex. Please upgrade your TwinCAT Measurement" | The Scope integration in VS and the installed Scope files have different versions. Update them together: `tcpkg upgrade TE1300.ScopeViewProfessional.XAE` (VS closed), then `devenv /updateconfiguration`. |
| `tc_scope record_start`: "not loaded in Visual Studio" | Open the .tcscopex once in the IDE (double-click), PLC in Run. |
| VS asks "Save dataset?" during a Scope change | Only with older TcAgent versions - current versions back the recording up and answer the question themselves. |
| `tc_hmi action=controls`: "Control package not found" | Build the HMI project once in the IDE (restores the NuGet packages into `<solution>\Packages`). |
| XAE Shell crashes during HMI/Scope changes (event log: `OutOfMemoryException`, TcXaeShell.exe) | The XAE Shell is a 32-bit process; a large project with HMI and Scope open exhausts its memory, reloading a project then crashes it. Restart the shell regularly, close designers you do not need, or use Visual Studio 2022 (64-bit) for HMI/Scope work. TwinCAT 4026 also offers a 64-bit XAE Shell (TcPkg setting `useTcXaeShell64`, see the TwinCAT installation documentation); TcAgent and `install-xaeshell.ps1` support it. TcAgent refuses unload/reload when the 32-bit shell is close to the limit. |
| `vsbridge\install.ps1` / `uninstall.ps1`: "Administrator rights are needed" (before 0.48.2: `UnauthorizedAccessException` at `New-Item … Extensions\TcAgentBridge`) | The script writes into the Visual Studio installation. Start PowerShell with "Run as administrator" and run the script again - or install the VSIX instead (per user, no rights needed). |
| XAE Shell: the installation ran without errors, but there is no TcAgent window and `%LOCALAPPDATA%\TcAgent\app` stays empty | The ZIP was extracted without **Unblock** first: every file kept the mark "downloaded from the internet" and the shell (.NET Framework) does not load a marked `TcAgentBridge.dll`. After 0.50.0 the script stops in this case instead of installing. Fix: close the shell, Unblock the ZIP (right-click > Properties, or `Unblock-File .\TcAgent-XaeShell-<version>.zip`), extract it again into an empty folder and run `install-xaeshell.ps1` again. Already installed with 0.50.0: in PowerShell as administrator `Get-ChildItem "${env:ProgramFiles(x86)}\Beckhoff\TcXaeShell\Common7\IDE\Extensions\TcAgent" -Recurse -File \| Unblock-File` also works (then start the shell). Still no window: start `TcXaeShell.exe /log` and look into `ActivityLog.xml` (in `%APPDATA%\Microsoft\`, folder of the shell). |
| XAE Shell alone: `TcAgent.exe … EnvDTE.dll not found` | The automation assemblies are searched in Visual Studio 2022 and in the XAE Shell (`…\Beckhoff\TcXaeShell\Common7\IDE\PublicAssemblies`, also `C:\TwinCAT\TcXaeShell`). A shell in another folder: set `TCAGENT_IDE_ASSEMBLIES` to its `Common7\IDE\PublicAssemblies`. `TcAgent.exe diag` shows what was found. |
| `vsbridge\install-xaeshell.ps1`: CS0234 for `SVsDifferenceService` / `IVsDifferenceService` / `__VSDIFFSERVICEOPTIONS` in `Microsoft.VisualStudio.Shell.Interop` | Fixed in 0.48.2 (the build references `Microsoft.VisualStudio.Shell.Interop.11.0` of the shell). With a newer script and the error still there: is `-ShellIde` the `Common7\IDE` folder of the XAE Shell, and is `PublicAssemblies\Microsoft.VisualStudio.Shell.Interop.11.0.dll` there? `-BuildOnly` tries the build without installing. |
| `vsbridge\build.ps1`: CS1705 (version conflict) | Several versions of a VS assembly installed; the script uses the highest. Please report as an issue, with output. |

Logs: `%LOCALAPPDATA%\TcAgent\` (`audit.jsonl`, `logs\tcagent-<date>.log`, `bridge\bridge.log`, `logs\ide-exits.jsonl`) – in the IDE
**Tools > TcAgent logs** opens them. Agent feedback:
`feedback\feedback.jsonl` in the TcAgent folder - or a shared team folder/UNC path via `TCAGENT_FEEDBACK` (one file per day
and machine); report with `TcAgent.exe feedback --open --markdown feedback.md`. Missing audit entries: `tc_policy action=audit_check`.

### Register the TwinCAT automation interface for 64-bit

Needed only when `TcAgent.exe doctor` warns in the line "Automation 64-bit" (typically a PC with only the 32-bit XAE
Shell). The registration tool `regtlibv12.exe` is missing on many PCs, so the script calls the Windows function
`LoadTypeLibEx` (oleaut32) directly, which registers the type library in the registry view of the calling process.
Run it in a **64-bit Windows PowerShell started with "Run as administrator"**; adjust `$tlb` if `doctor` names another path.

```powershell
$tlb = "C:\TwinCAT\3.1\Components\Base\TypeLib\3.1\TCatSysManager.tlb"
if (-not [Environment]::Is64BitProcess) { throw "Start the 64-bit PowerShell (not 'Windows PowerShell (x86)')." }
if (-not (Test-Path $tlb)) { throw "Not found: $tlb - use the path TcAgent.exe doctor names." }
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
public class TlbReg {
    [DllImport("oleaut32.dll", CharSet = CharSet.Unicode)]
    public static extern int LoadTypeLibEx(string file, int regkind, out ITypeLib typeLib);
}
"@
$lib = $null
$hr = [TlbReg]::LoadTypeLibEx($tlb, 1, [ref]$lib)   # 1 = REGKIND_REGISTER
"HRESULT: 0x{0:X8}" -f ($hr -band 0xffffffff)       # 0x00000000 = registered
```

`HRESULT: 0x00000000` means success. Then run `TcAgent.exe doctor` again ("Automation 64-bit" is OK now) and restart
the XAE Shell and the AI client. Any other value: check that the window runs as administrator and that `$tlb` exists.
