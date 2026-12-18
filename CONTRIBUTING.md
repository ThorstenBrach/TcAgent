# Contributing

Contributions are welcome – bug reports, experience with other TwinCAT versions, new tools.
Docs and issues are in English; issues and pull requests in German are welcome too.

## Reporting bugs, requests and questions

* **Bugs and feature requests:** the issue forms of the repository. They ask for a **Diagnostics** block – in the IDE
  the chat window menu **⋯ > Copy diagnostics**, without the IDE `TcAgent.exe diag` (versions only, no names or paths).
* **Questions:** the GitHub Discussions, category Q&A.
* **Only through the forms:** blank issues are switched off, and an issue opened without a form is closed
  automatically with a hint.
* **Security problems:** privately, see [SECURITY.md](SECURITY.md) – not as a public issue.
* Helpful: an excerpt from `%LOCALAPPDATA%\TcAgent\audit.jsonl` or `bridge\bridge.log` (without confidential content).

## Agent feedback

Agents report problems themselves via `tc_feedback` to `feedback/feedback.jsonl`. The knowledge window (tab Feedback)
shows them, anonymizes the text and opens a prepared issue – you check and send it yourself. They show where tools or
descriptions need improvement.

## Development

* **Pull requests** use the template (`.github/pull_request_template.md`); a check keeps the PR red until every section
  is filled in and every checklist line is ticked or marked `n/a`. Larger changes start with an issue.
* **One language:** C#. `src/` is .NET 8, `vsbridge/` is .NET Framework 4.8 (Visual Studio extension; the same sources
  are compiled for the XAE Shell by `vsbridge/install-xaeshell.ps1` - stay compatible with the VS 2017 shell API).
* **New tool:** register it in `src/ToolRegistry.cs` or one of its partial files (`Add(...)`); give every tool a class in
  `src/PolicyClasses.cs` - `ProjectWrite` or `RuntimeWrite` so guardrails and audit apply, `Read` explicitly for a tool
  that changes nothing (a test fails for a tool without a class), and add it to its module in
  `src/Modules.cs` (a test checks that every tool has one). Tools that need no change of TcAgent itself can be a plugin
  instead ([docs/PLUGINS.md](docs/PLUGINS.md)).
* **Descriptions are part of the interface:** agents read them. Short, precise, with an example path.
* **Built-in knowledge:** `knowledge/` is the Git submodule [TcAgent_Knowledge](https://github.com/ThorstenBrach/TcAgent_Knowledge): clone with
  `--recurse-submodules`, or run `git submodule update --init` afterwards. Skills, prompts, workflows and risk rules are changed there,
  with a line in its `CHANGELOG.md`; the new state then needs a commit here, because this repository pins the version that ships.
  If Windows reports `could not open ... knowledge/.git for writing`, add `-c core.hideDotFiles=false` to the git command.
* **Keep docs in sync:** `agents/TCAGENT_GUIDE.md` and `SKILL.md` (same content), `docs/TOOLS.md`, and add a line to
  `CHANGELOG.md` under "Unreleased".
* **Versions:** server (`src/Program.cs`), extension (`vsbridge/TcAgentBridge.cs`, `extension.vsixmanifest`,
  `TcAgentBridge.pkgdef`) carry the same version number.
* No Beckhoff binaries and no generated interop assemblies in the repository.
* Test against a project without connected hardware.
* Unit tests for the file logic (no TwinCAT needed): `dotnet test tests\TcAgent.Tests`. The test project links the
  sources it tests from `src/` (the server project itself needs the TwinCAT interop).

## Ticket references

Every change can be traced from the issue to the commit and to the version that ships it.

* **Every commit names the issue(s) it resolves**, in the subject or the body: `Refs #123` (work on it),
  `Fixes #123` / `Closes #123` (closes it when merged into `main`), `Refs owner/repo#123` for an issue of another
  repository. Always write an issue of another repository with its `owner/repo` - a bare `#123` means an issue
  here.
* **Exceptions** need no reference: subjects starting with `Merge `, `Revert `, `fixup!`, `squash!`, `amend!`,
  Dependabot updates (`Bump ...`, `build(deps...`), and commits by `dependabot[bot]` or `github-actions[bot]`. For the
  rare commit that really has no issue (a typo in a branch nobody has seen yet), put `[no-ticket]` in the message.
* **Commit hook:** enable it once per clone - it rejects a commit message without a reference and says what to add:

  ```powershell
  git config core.hooksPath .githooks
  ```

  The rule is in `tools/check-ticket-refs.sh`; the hook `.githooks/commit-msg` and the CI check
  `.github/workflows/ticket-refs.yml` (every commit of a pull request and of a push to `main`) both run it. Test a
  message by hand: `sh tools/check-ticket-refs.sh --file msg.txt`, or a range: `--range origin/main..HEAD`.
* **Release package:** build it with `build-vsix.ps1 -Release`. Release guards that only print a yellow warning in a
  development build (`build-vsix.ps1`, `build.ps1`) stop it: every shipped audio file needs a row with source and licence
  in `vsbridge/sounds/SOUNDS-LICENSE.md` and no `TO FILL IN` may be left there (`tools/check-audio-licences.ps1`;
  `tools/publish-marketplace.ps1` runs the same check). The patterns there are globs: `*` stays inside one folder, so
  the voice character folders (`sounds/<language>/<character>/`) need their own row, e.g. `de/*/*.wav`.
* **Release assets:** `build-vsix.ps1 -Release` writes `bin\SHA256SUMS` (sha256 of the VSIX, the XAE Shell ZIP and the
  three `*-vsix.cmd`) and the same list as `bin\SHA256SUMS.txt`; upload **both** with every release: the update from the chat
  reads `SHA256SUMS.txt`.
* **Releases:** the public issues resolved in a release are listed in its release text, and every done issue gets a
  comment with the commit hash(es) and the TcAgent version that contains them. `tools/release-tickets.ps1` does both
  (needs the GitHub CLI `gh`); it changes nothing without `-Apply`:

  ```powershell
  .\tools\release-tickets.ps1 -Version 0.57.0                                  # dry run: section + planned comments
  .\tools\release-tickets.ps1 -Version 0.57.0 -NotesFile bin\resolved.md -Apply  # append to the release, comment issues
  ```

  It reads the commits between the previous tag and `v<Version>` (or `HEAD` before tagging; `-Tag`, `-FromTag` to
  choose), writes a "Resolved issues" section (issues closed by the release, then those only worked on), appends it to
  an existing GitHub release once, and comments each issue once per version, so it can run again. Issues of a second
  tracker are commented too when it is passed with `-PrivateRepo owner/repo` or the environment variable
  `TCAGENT_PRIVATE_TRACKER`; their titles never appear in the output. References to any other repository are
  ignored with a warning.

## Windows and dialogs

Every window and dialog of the extension follows **[docs/UI_GUIDELINES.md](docs/UI_GUIDELINES.md)**: real tabs and a ⋯
menu; 4-6 main actions with icon and text, the rest in the context menu / More ▾; master-detail with a detail header;
states as symbol and word, red only for errors; long actions never on the UI thread; success in the info bar, errors as
a dialog; buttons only enabled when they fit; the keys Enter/double-click, F2, Del, Ctrl+C, F5, Ctrl+F; empty states that
explain; check boxes for choices that take effort; safety-relevant things visible (scripts, gate cards); one vocabulary;
no user, computer or project names; VS theme colors, light and dark; narrow windows without cut-off texts. **A new window
starts with a mockup and its approval.** Reference code: `vsbridge/KnowledgeWindow.cs`, `TcUnitWindow.cs`, `ChatView.cs`.
