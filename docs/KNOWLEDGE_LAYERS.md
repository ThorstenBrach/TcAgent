# Knowledge layers, platforms, skills and self-improving workflows

> **Status:** built step by step. Since 0.29: `tc_ask_user`, `settings.json`, `AGENTS.md` as the single guide.
> Since 0.30: levels × platform, one file per topic, front matter, locked/force, `disabled.json`, `tc_knowledge` – for
> coding rules, risk rules, lessons, knowledge sources and templates. Since 0.31: skills (`tc_skills`, built-in skills,
> mirror into the agent CLIs). Since 0.32: workflows with checkpoints (`tc_workflow`, built-in `new-feature`) and the
> activate gate "`tc_activate` only after a build with 0 errors" (on by default, switchable). Since 0.33: run logs and `tc_improve` (proposals by fixed rules,
> apply after asking, evaluation over 10 runs, revert, promote with name check). Since 0.34: sources (`tc_sources`, `skills.lock.json`, license check, overlay
> `tcagent-extends`, `TcAgent.exe sources sync`). Since 0.35: the knowledge manager window (Overview, Effective, Sources, History; now Overview, Files, Sources, Platforms, Modules, Reference, Feedback, Ratings, Backups, Workflow runs) and
> `TcAgent.exe knowledge json|disable|enable`. Since 0.37: the team level between user and platform (`TCAGENT_TEAM`). Since 0.38: the chat window speaks ACP (GitHub Copilot). Since 0.40–0.42: the
> knowledge window manages the files (tab Files instead of Effective: new, move between levels, delete, switch off, Git),
> sources (add, edit, browse and install, updates), platforms (new for you or the company, set, detect, delete), the levels
> and the `tc_feedback` reports (anonymized, shared as a GitHub issue). Since 0.43: `TcAgent.exe diag`. Since 0.44: the tab Reference (until 0.51 Documentation; the sources of `tc_docs` of every level). Since 0.47: backups of every level before
> every change and restore (`knowledgebase`), the state of installed items (locally changed / upstream newer / both) with
> compare, revert, keep as own version, propose upstream and update-and-merge, install into every level. Since 0.36: first "deterministic first" conversions
> ([DETERMINISTIC_FIRST.md](DETERMINISTIC_FIRST.md)). The rest of this document is still a concept. It describes how TcAgent shall organise the knowledge it
> gives to an agent – coding rules, risk rules, skills, lessons learned, knowledge sources, documentation templates and
> engineering workflows – and how this knowledge improves over time. Today's behaviour is described in
> [USER_GUIDE.md](USER_GUIDE.md).

## Why

Agents work best when they know how *this* team works: naming and structure rules, how a driver block is built, which
mistakes were made before, which manuals apply. That knowledge lives at different places:

- **company** – rules and know-how that apply to every TwinCAT project of the company
- **user** – personal preferences and tricks of one engineer
- **project** – what is special about one machine, versioned with its code
- **platform** – many projects are built on an automation framework of a customer or of the company (base classes,
  naming rules, libraries). Its rules apply to every project on that framework, but not to others.

TcAgent already reads coding rules, risk rules, lessons, knowledge sources and documentation templates from the levels
company / user / project. This concept adds the platform axis, skills and workflows, uses the same scheme for all of
them and adds a loop that improves them.

## Levels × platforms

```
                 general                    platform framework-a                platform framework-b
built-in         TcAgent guide, basic rules
company          \\server\twincat\          \\server\twincat\platforms\         \\server\twincat\platforms\
                                            framework-a\                        framework-b\
user             %LOCALAPPDATA%\TcAgent\    %LOCALAPPDATA%\TcAgent\platforms\   …
                                            framework-a\
team             \\server\teams\controls\   (platforms come from company or TCAGENT_PLATFORMS)
project          <solution>\.tcagent\   – belongs to 0…n platforms; <solution>\.tcagent\platforms\<name>\ only when a
                 plugin package installed for the project brought the platform (docs\PLUGINS.md)
```

- A platform folder that is a **repository of its own** – a clone installed from a plugin package, or a repository in
  `TCAGENT_PLATFORMS` – has a Git line of its own in the Files tab (level `platform:<name>` on the user level,
  `repo-platform:<name>` for `TCAGENT_PLATFORMS`): Fetch, Pull, **Pull & Merge** (conflicts in the merge window), Commit,
  and Push – to a new branch for a pull request when the remote is on GitHub, Azure DevOps or GitLab. A `platform.md`
  names its repository with `metadata: tcagent-repository: <url>` and `tcagent-ref: <branch or tag>`. The address may
  also be a **file share** or a local path – a bare repository at `\\server\share\x.git`, `D:\Repos\x.git` or
  `file:///…`; there are no pull requests there, so Push goes directly to the branch (fast-forward; when it is rejected,
  Pull & Merge first). Git refuses a repository on a share that belongs to another user ("dubious ownership"); the
  message names the command that trusts it: `git config --global --add safe.directory "<path>"`.

- The company root is `TCAGENT_COMPANY` (a network share or a Git repository).
- The **team** level (since 0.37) sits between the user and the platform: `TCAGENT_TEAM`, a shared folder or a Git
  repository per team (several separated by `;`, shown as `team · <folder>`). It holds the conventions a team agreed on
  without making them company standard. A team kept in Git changes by pull request (promote) like the company level; a
  plain shared folder can be written directly after asking. A locked team file can be switched off by the team itself or
  by the company, not by a user or a project. The former `TCAGENT_LESSONS` keeps working; `TCAGENT_TEAM\lessons\`
  replaces it. The existing variables
  (`TCAGENT_RULES`, `TCAGENT_RISK_RULES`, `TCAGENT_LESSONS`, `TCAGENT_KNOWLEDGE`, `TCAGENT_DOC_TEMPLATES`) keep working.
- A platform can also be a repository of its own, kept by the team that owns the framework: `TCAGENT_PLATFORMS` lists
  such roots.
- Every level and platform has the same folders:

```
coding-rules\   risk-rules\   skills\<name>\SKILL.md   workflows\<name>\WORKFLOW.md
lessons\        knowledge\    doc-templates\           prompts\<name>.md
platform.md (platform folders only)
```

The company, team, user and project levels can also hold a `modules.json` (which groups of tools the agent gets) and a
`plugins\` folder (own tools as MCP programs) – see [PLUGINS.md](PLUGINS.md).

### Which platform a project belongs to

1. Explicitly in `<solution>\.tcagent\config.json`: `{ "platforms": ["framework-a"] }`.
2. Otherwise TcAgent detects it: each `platform.md` lists terms and libraries that identify the framework.

```markdown
---
name: framework-a
description: Automation framework A
detect:
  libraries: [FwA_Base*, FwA_Motion]
  terms: [FB_FwA_DeviceBase]
---
Overview of the framework, terms, base classes, do's and don'ts …
```

   Optional: the icon of the platform in the Knowledge window (otherwise the default platform tile). The fields are
   checked like the icon of a plugin ([PLUGINS.md](PLUGINS.md#plugin-icon)): a path relative to the platform folder,
   SVG or PNG (PNG at least 64×64, 128×128 recommended), at most 64 KB; `iconDark` is used on dark themes,
   `iconBackground` is the tile colour behind a transparent symbol (quote it – `#` starts a YAML comment). An invalid
   icon is only a warning in the log and in the platform's details – the platform is used as before.

   ```markdown
   ---
   name: platform-a
   description: Automation framework A
   icon: icons/platform-a.svg
   iconDark: icons/platform-a-dark.svg
   iconBackground: "#0B5CAD"
   ---
   ```

3. If the detection is ambiguous (or finds nothing although platforms exist), the agent **asks the user** which platform
   the project is built on and writes the answer into `config.json`, so it is known next time.

TcAgent always shows which platform is active and why (configured / detected from which library / chosen by the user).

Only the **enabled** PLC projects count. The libraries and terms of a PLC project that is disabled in TwinCAT
(`Disabled="true"` in the .tsproj or its .xti) do not detect a platform; TcAgent lists them as "not counted" with the
project, and says when a platform would only match through a disabled project.

## Many small files

One topic, one skill, one workflow, one lesson = one file (or one folder for skills and workflows). Benefits:

- two people (or two agents) change different files – no merge conflicts in Git
- `git log` of a single rule shows who changed it, when and why
- each folder has one owner: the company TwinCAT team, the framework team, the engineer, the project team
- a platform can be handed on or versioned as a whole

Existing single files (`coding-rules.md`, `risk-rules.md`, `lessons.md`, `knowledge.md`) are still read. A command
splits them into single files – after the user agrees.

### Common file header

All kinds use the front matter of the Agent Skills standard (see [Skills](#skills)): `name` and `description` at the
top, TcAgent's own fields under `metadata` with the prefix `tcagent-`. One parser, one format for rules, skills,
workflows and lessons.

```markdown
---
name: naming
description: Naming rules of framework A – function blocks, instances, variables
metadata:
  tcagent-locked: "true"           # company/platform only: later levels may not replace this file
  tcagent-force: "false"           # user only: keep this file even against a platform file
  tcagent-applies-to: FB METHOD VAR
  tcagent-tags: naming
  tcagent-scope: platform:framework-a
  tcagent-owner: framework-a team
  tcagent-version: "3"
---
```

## Precedence

The later source wins on conflicts:

1. built-in
2. company · general
3. user · general
4. team (one or more)
5. company · platform
6. user · platform
7. project

Framework rules therefore beat general preferences, team conventions beat personal habits, and the project beats
everything.

- **locked** (company, team and platform files): a later level cannot replace the file. TcAgent reports the conflict.
- **force** (user files): an engineer can keep a personal rule although a platform file says otherwise. When the user
  defines a rule in the chat that contradicts the platform, the agent points this out and asks whether the user wants it
  anyway; only then the rule is saved with `tcagent-force: "true"`. `force` does not override `locked`.

### How each kind is combined

| Kind | Unit | Same name on several levels |
|---|---|---|
| Coding rules, risk rules | one file per topic | the later level replaces the file with the same name; files with different names are all read |
| Skills | one folder per skill | the later level replaces the whole skill |
| Workflows | one folder per workflow | the later level replaces the whole workflow |
| Lessons | one file per lesson | nothing is replaced – all matching lessons are collected |
| Knowledge sources, documentation templates | one file per source / template | collected; platform sources only if the project belongs to that platform |

`locked` stops a replacement in every row.

## Prompts

Prepared prompts for people (skills and workflows are for the agent), chosen in the TcAgent Chat with `/` or **Prompts**.
One file `prompts\<name>.md` per prompt on any level; the file name is the name in the chat, and a later level replaces a
prompt of the same name. They can be switched off, locked, backed up and installed from a source like every other kind.

```markdown
---
description: TcUnit tests for the open function block
metadata:
  tcagent-category: Tests
  tcagent-tags: tcunit, test
---
Write TcUnit tests for {object}. Cover the normal sequence, the error path and {input:extra cases to cover}.
```

`{object}` (open object), `{selection}` and `{solution}` come from the editor; a value that is not there stays visible in the
text. Other values are asked in a card before inserting. Two ways to write them, one model:

| Short, in the text | Asks |
|---|---|
| `{input:Question}` | a text |
| `{input:Question\|a\|b}` | a choice |
| `{input:Question=value}` | a text with a default |

The long form is a list in the header, in the text `{name}` - for more types and a help text:

```yaml
params:
  - name: target
    ask: Which object?
    type: pou            # text, number, choice, bool, pou (search list of POUs, GVLs and tasks)
    default: {object}    # also {selection}
    options: a, b        # choice
    required: true
    help: Shown below the field
```

With `tcagent-send: true` under `metadata` the prompt is sent right after the card, without the step through the input,
unless a placeholder is still open. The default is inserting. `TcAgent.exe prompts` also reports mistakes in `params:`. `TcAgent.exe prompts [--solution <sln>] [--json]` lists what applies.

**In other clients:** the same prompts are MCP prompts of the tcagent server (`prompts/list`, `prompts/get`) - slash
commands in CLIs such as Claude Code (`/mcp__tcagent__<name>`), the prompt picker in IDEs. There is no second store: the
levels above decide what is listed, for the solution TcAgent works in (before the first connection: a solution in the
client's working folder). Each value of the card is an argument (a question of the short form becomes a name such as
`what_should_go_onto_which_target`; choices and defaults are in its description); `{object}`, `{selection}` and
`{solution}` are optional arguments - left empty, the text asks the agent to take them from the editor. An argument
left empty without a default is put in as a request to ask the user; a required one without a default must be given.

## Daily checks

`updates.json` on the company or team level decides about the checks of the VS extension for everybody, e.g.
`{ "check": false, "sources": false, "knowledgeSource": false }`: `check` for new TcAgent versions, `sources` for newer versions in the
repo sources, `knowledgeSource` for the predefined source `tcagent-knowledge`, `builtinUpdates` for newer built-in knowledge (below). A value there locks the switch in **⋯ > About**; without one each user decides, and both are on by default.

## Updating the built-in level

The built-in level comes with the package: `knowledge\` next to `TcAgent.exe`, the repository
[TcAgent_Knowledge](https://github.com/ThorstenBrach/TcAgent_Knowledge) at the commit of the release. Between two releases TcAgent
offers a newer version of that repository without a new program (`src/BuiltInKnowledge.cs`):

- **Versions are tags** `vX.Y.Z` of the knowledge repository. Its `CHANGELOG.md` names per version the TcAgent it needs
  (`Needs TcAgent 0.53.0 or later`) - skills and prompts use tools by name. A version that needs a newer TcAgent is not offered
  (the notice names it); the newest one that fits is.
- **Once a day** the TcAgent Chat asks (`TcAgent.exe update builtin`, a fetch of the tags into
  `%LOCALAPPDATA%\TcAgent\builtin\repo`). Nothing changes by itself: skills are instructions to the agent. The notice shows
  what changed; **Use x.y.z** takes it over (`update builtin apply x.y.z`: the files of the tag into
  `%LOCALAPPDATA%\TcAgent\builtin\<version>\`), **Skip this version** ends the notice. **⋯ > About** goes back to the
  version before (`update builtin back`) and switches the daily look off.
- **The package stays the fallback:** without a choice, when the chosen version is gone or needs a newer TcAgent, and when the
  package is as new or newer (a newer TcAgent brought it along). Only the version in use and the one before it stay in the cache.
- **Pipelines keep the package** - `--fail-on` must not change by itself: the usual CI variables (`CI`, `TF_BUILD`,
  `GITHUB_ACTIONS`, `GITLAB_CI`, `JENKINS_URL` …) or `TCAGENT_BUILTIN=package`.
- **Company and team** decide in `updates.json`: `"builtinUpdates": false` (only the package) or `"builtinVersion": "1.1.0"`
  (this version; `"package"` = the one in the package).
- **Your copies stay:** a file you copied from the built-in, company or team level (**Edit my copy**, **Add existing …**)
  remembers its original (`tcagent-copy-of`, `tcagent-copy-sha`). When the original changes - for example by a newer built-in
  knowledge - the Files tab shows **↑ original changed** with **Compare**, and the Overview names how many.

## Skills

A skill describes **how a kind of task is done** (as opposed to coding rules, which describe what the code must look
like): "create a device driver block", "commission an axis", "write TcUnit tests", "review a change".

```markdown
---
name: driver-fb
description: Create a new device driver FB in framework A. Use when the user asks for a driver block for a new device.
metadata:
  tcagent-scope: platform:framework-a
  tcagent-locked: "false"
  tcagent-owner: framework-a team
---
1. Derive from FB_FwA_DeviceBase …
```

- **Format: the open [Agent Skills](https://agentskills.io/specification) standard** – a folder with `SKILL.md`
  (YAML front matter + Markdown), optional `scripts\`, `references\`, `assets\`. Claude Code, OpenAI Codex, GitHub
  Copilot, Gemini CLI, Cursor and others read this format, so the same skill works with every CLI the chat offers.
- Only the standard fields are used at the top level: `name` (lowercase letters, digits, hyphens, max. 64, equal to the
  folder name), `description` (what the skill does and when to use it, max. 1024), optional `license`, `compatibility`,
  `allowed-tools`. TcAgent's own fields (`locked`, `force`, `scope`, `owner`, `version`) go into **`metadata`** with the
  prefix `tcagent-` – other tools ignore them, and `skills-ref validate` accepts the files.
- **Everything can need a plugin** – skills, workflows, prompts, rules and lessons. `tcagent-requires-plugin` under
  `metadata` names the plugin and its versions: `line-check >=1.2 <2.0, label-printer` (several with a comma; `>=`, `>`,
  `<=`, `<`, `=`, a bare number means `>=`; no version means any). Such an item cannot be installed from a source while
  the plugin is missing, not ready, switched off or has another version, and `pull` does not update it to a version that
  needs more. An item already there has the status `needs plugin` and does not take effect until the plugin fits; the
  lists of skills and workflows say what is missing. What also works without the plugin leaves the field out.
- **And a version of TcAgent:** `tcagent-requires-tcagent: >=0.53` under `metadata`, for an item that uses a tool or
  function older versions do not have. It works the same way: refused at install and `pull`, the status `needs TcAgent`
  for an item already there. Set it only when the item really needs that version.
- **And modules:** `tcagent-requires-module: scope, hmi` under `metadata`, for an item that cannot work without them. While one
  of them is switched off (`modules.json`), the item has the status `needs module` and does not take effect; it can still be
  installed, because switching a module on again is enough. An item that only names tools of a switched-off module stays
  active and gets a note in the lists and in the knowledge window: a review works without the static analysis.
- **`tc_skills`** (actions `list`, `show`, `add`) delivers the skills through MCP in every AI client, independent of
  where a client looks for skills. TcAgent resolves levels, platform, `locked` and `force`. The agent gets the list
  (name and description) together with the coding rules and loads a skill only when the task fits – the context stays
  small (the "progressive disclosure" of the standard).
- Each tool has its own discovery folders (e.g. `.claude\skills` for Claude Code, `.agents\skills` for Codex). TcAgent
  **mirrors** the resolved skills into the folders of the CLIs that are set up, so a client also finds them without a
  tool call. The list of mirror folders is configurable.
- The TcAgent guide stays the built-in base skill and is itself an Agent Skill.

### Built-in TwinCAT skills: method adopted, content written for TwinCAT

Good general skills (e.g. the open-source collections obra/superpowers and mattpocock/skills, both MIT) consist of a
method and a text with examples from web development. TcAgent adopts the **method** and writes its own TwinCAT skills
that work with the TcAgent tools; `metadata.tcagent-inspired-by` names the original. First skills:

- `requirements-interview` – clarify a machine function before code: look things up in the project first, then one
  question at a time with a recommended answer (`tc_ask_user`): states/sequence, interlocks, I/Os, error cases and
  acknowledgement, operating modes, safety (noted, never designed), HMI, timing, tests; ends with a short specification
- `plc-debugging` – pin down the symptom, reproduce and measure (`ads_read`, scope, runtime messages), cause before
  fix, record a lesson
- `plc-code-review` – risk analysis, coding and risk rules, TwinCAT checklist (task assignment and cycle time, access from
  several tasks, persistence, I/O links, online change, safety interfaces read-only)

- `plc-spec-review` – logic against the requirement before the first test: coverage, limits, priorities, behaviour over cycles
- `plc-retro` – what would make the next session better: a check, a rule, a lesson, a skill
- `plc-fix-compile` – compiler errors: first error first, stop after 3 rounds without progress
- `plc-alarm-diagnosis` – likely fault from an alarm export: timeline, first cause, known patterns, evidence for each claim
- `plc-traceability` – requirement, code and test as a table with stable ids
- `plc-multi-review` – separate views on machine safety, runtime and standards, only on request
- `plc-st-patterns` – 8 small patterns that compile, as a start for recurring logic
- `plc-st-semantics` – how ST and the runtime really behave where compiled code still fails: references and pointers, online
  change, RETAIN/PERSISTENT, data between tasks, structure layout, exceptions, pragmas; one topic file per area
- `plc-sfc-step-chain` – build or restructure an SFC step chain: step names, transitions, embedded step actions, a timeout
  on every wait, layout
- `plc-skill-authoring` – write skills and workflows so that agents follow them, and test them

Later: `plc-verify` (partly hard gates), `tcunit-tdd`, `plc-change-plan`. Built-in skills are not locked – company,
platform or project can extend or replace them.

### Skill sources (Git repositories)

Every level can be a Git repository, and external collections can be added as sources:

- external: e.g. `github.com/obra/superpowers`, `github.com/mattpocock/skills`
- user: an own repository (local, optionally with a private remote)
- team, platform, company: shared repositories
- project: `.tcagent\skills` in the project repository

`tc_skills` / `TcAgent.exe skills`: `source add|remove`, `search`, `list`, `pull` (shows diff and license, asks),
`install <source>/<skill> --to user|team|platform:<name>|company|project`, `promote <skill> --to …` (a pull request
for shared repositories, after the check for customer/project names), `status` (outdated, changed locally, source,
license), `diff`.

- **Lock file** `.tcagent\skills.lock.json`: source, commit and checksum per skill – the team and the pipeline get
  exactly the same skills; updates only by `pull`.
- **Newer in the source:** decided by the content in Git, not by a version number in the header – an installed item is
  newer upstream when `git diff <installed commit> <source commit> -- <item path>` is not empty: every commit that touches
  one of its files counts, a commit that only touches other items does not, a change undone again is no change. A source
  that is a folder on this computer (`D:\...` or `file://`) is fetched whenever the state is shown (Knowledge window,
  `sources status`, `tc_sources action=status`) – a commit there shows at once; Git URLs and shares keep the state of
  their last fetch (daily check, **Check for updates**, browse, pull).
- **Adapt without changing the original:** an overlay skill with `tcagent-extends: <source>/<skill>` adds only the
  TwinCAT parts; or a fork with origin and license in its header – `pull` reports changes of the original and offers a
  comparison.
- **Licenses:** detected on `pull` and recorded (`tcagent-source`, `tcagent-license`). MIT and Apache 2.0 are accepted,
  their notices travel with the skill. "Source-available" or unknown licenses are reported and not taken over by
  default.
- **Security:** skills may contain scripts – TcAgent shows the content before taking a skill over, never runs anything
  automatically, and pins sources to a commit.
- The repository layout is the common one of the Agent Skills ecosystem, so skills stay interchangeable with other skill
  installers.
- The same mechanism distributes **coding rules, risk rules, workflows and lessons** – every kind can come from a source
  repository.

The same applies to project instructions: `AGENTS.md` is the cross-tool standard for instruction files (Linux
Foundation, read by Codex, Copilot, Gemini CLI and others); TcAgent keeps writing it next to `CLAUDE.md`.

## Engineering workflows

A workflow describes how a kind of task is **always** done, with checkpoints:

```markdown
---
name: new-driver-fb
description: Add a driver FB for a new device
---
1. Read the coding rules; load skill driver-fb
2. Write the FB and its methods
3. tc_check – until 0 compiler errors
4. TcUnit tests, if the project has tests for drivers
5. Comments for every input/output and method
6. Save; record a lesson if something was hard
```

- **Soft steps** are guidance for the agent.
- **Hard gates** are enforced by TcAgent itself (like today's gate that refuses the first write before the coding rules
  were read):
  - `tc_activate` only if the **build** has 0 errors. "Check all objects" is not the measure – it also checks code that
    is never called and does not break the build. This gate is on by default; a person may switch it off
    (`TCAGENT_ACTIVATE_GATE=0`, settings window page "Gates"). TwinCAT itself refuses to activate a project that does not
    build, so the gate is the early, clear report, not the last line of defence.
  - Saving (`tc_save`) stays allowed with compiler errors, so intermediate states can be kept.
  - TcUnit tests are **not** a hard gate – not every task has tests. A workflow can recommend them.
  - Checkpoints belong to the **step of a workflow**, not to TcAgent as a whole: a coding workflow (e.g. `new-feature`)
    ends with a **build with 0 errors** (`build-ok`), always preceded by `tc_check` (a pre-compile without code generation,
    much faster - errors are fixed with checks, the build runs once); a workflow for other work TcAgent does (documentation, I/O
    configuration, analysis, commissioning) defines its own checkpoints or none. Only the gate before `tc_activate` is
    global, because an activation always needs code that builds.
  - `new-feature` starts with **`spec-ok`**: the user confirms the specification, or chooses to go on without one - TcAgent
    asks them itself, and no PLC code is written before. Outside a workflow, the first new function of a chat makes TcAgent ask the
    same once. The Advisor ([ADVISOR.md](ADVISOR.md)) reads only: its findings carry an order a person sends to an agent.

## Self-improvement

### Run logs

After every workflow run TcAgent writes a short run log **locally** (not in Git):
`%LOCALAPPDATA%\TcAgent\runs\<project>\`. The last **100 runs** per project are kept; a compact summary per workflow
(e.g. "average failed checks per run") survives the deletion, so before/after comparisons stay possible.

A run log contains only counts and names – no code, no customer data:

- workflow, start, duration
- failed attempts per step (e.g. tc_check runs until 0 errors)
- gates and checkpoints met or missed
- coding rules violated, skills and lessons used
- where the user corrected, denied a permission or answered a question differently than proposed

### The improvement loop

1. TcAgent looks for improvements in the run logs, the feedback and the lessons, for example:
   - a step costs several failed attempts every time → a new rule or a hint in the skill
   - a lesson occurs in several projects → move it up (project → platform → company)
   - a rule is never needed or contradicts another one; a skill refers to a renamed tool
   - lessons that duplicate each other → merge; lessons never confirmed → retire
   - knowledge sources that no longer exist → report
2. It **asks the user** whether it may make the change and shows the diff. Nothing changes silently.
3. Where the change goes:
   - user and project files: after the user agreed in the chat
   - a level kept in a **shared repository** (company, platform, team): as a **pull request** in that repository, so
     its owners decide
   - `locked` files: only through their owner (pull request)
4. Moving knowledge up (project → platform → company) always asks the user first, and TcAgent checks the text for
   customer, project and machine names and removes them – nothing specific travels upwards.
5. The next run logs show whether the change helped (fewer failed attempts, fewer corrections). If not, TcAgent
   proposes to revert it.

## Knowledge manager (window)

A window in Visual Studio / XAE Shell ("TcAgent Knowledge", next to the TcUnit Tests window) shows everything the agent
gets and where it comes from:

- **Tree:** kind (coding rules, risk rules, skills, workflows, lessons, knowledge, templates) → level / platform →
  file. A second view shows the **effective** set for the open project: what applies, from which file, and why
  (replaced by a later level, locked, forced, disabled, platform not active).
- **Status per file:** active · replaced · locked · forced · disabled · changed locally · newer version in the source ·
  source and license.
- **Actions:** new (from a template, at the chosen level), edit (opens the file in the IDE editor), disable / enable,
  remove, move to another level, promote (pull request for shared repositories), pull updates, diff, validate (front
  matter, name rules).
- **Disabling** does not change the file: a small per-level list (`disabled.json`) records what is switched off, so
  files from a source or a shared repository stay untouched and can still be updated.
- Removing or changing files of a shared repository goes the same way as every change there: as a pull request.
  `locked` files can only be changed by their owner.
- **Overview (start page):** KPI tiles with a sparkline and the change against the previous period – runs,
  first-time-right (a run without a failed check and without a user correction), failed checks per run, corrections per
  run, minutes per run, gate stops; a table of all workflows (runs, trend, current value, change, proposals); open
  improvement proposals; the most frequent causes of failed checks; counts of rules, skills, workflows and lessons.
  A click on a workflow opens its history.
- **Workflow runs** (called History before 0.50): the metrics of the run logs over the runs (failed checks, user corrections, minutes per run,
  moving average) per workflow, every adopted change as a marker, a reverted change as a shaded range, and a list of the
  changes with before / after values over the following 10 runs. Open proposals can be reviewed from there; export as CSV.
- The same actions exist for agents and the command line (`tc_knowledge`, `TcAgent.exe knowledge`), so the agent can
  answer "which rules apply here and why?".

## Client neutrality (high priority)

TcAgent must work the same with every agent CLI the chat offers (Claude Code, GitHub Copilot CLI, Gemini CLI, Codex
CLI, …). The MCP server is already neutral; the chat window, the question tool, the guide files and the setup still
favour one client. These points come **first**, before the other implementation steps:

1. **Server texts:** hints that name one product ("quit Claude Desktop …") become neutral ("quit the AI client …").
   Confirmations stay MCP elicitation or the dialog in the IDE – both client-neutral.
2. **Chat window on the Agent Client Protocol (ACP):** *(since 0.38: ACP client in the chat window, GitHub Copilot as the
   first ACP backend; the stream-json path stays for Claude Code)* - before, only one backend got a persistent session, live tool
   calls, permission and question cards and attachments; the others run one process per question with plain text.
   [ACP](https://agentclientprotocol.com) is the open protocol for "editor talks to agent": persistent sessions,
   streaming, tool calls, permission requests (`allow_once`, `allow_always`, `reject_once`, `reject_always`). Gemini CLI
   and GitHub Copilot (preview) are listed as ACP agents; Claude Code and Codex CLI through adapters
   (`claude-agent-acp`, `codex-acp`). The chat window becomes an ACP client; the current stream-json path stays as a
   fallback until ACP works with every set-up CLI.
3. **Questions through TcAgent:** a new tool `tc_ask_user` (options, multiple choice, free text) shows the question card
   in the chat window and uses MCP elicitation outside it. Every client can call TcAgent tools, so questions work with
   every CLI – no dependency on a client's own question tool.
4. **One guide file:** `AGENTS.md` (cross-tool standard) is the single source of the TcAgent guide and the project
   instructions. `CLAUDE.md` only imports it (`@AGENTS.md`), Gemini CLI is configured to read `AGENTS.md`, Copilot and
   Codex read it anyway. Skills: Agent Skills format, mirrored into the folders of all set-up CLIs (see [Skills](#skills)).
5. **Neutral settings:** `%LOCALAPPDATA%\TcAgent\settings.json` becomes the single source of TcAgent's settings
   (allowed targets, confirmation, company root …). The setup writes every client's MCP configuration from it – no
   client's own configuration is the source any more, and the registered TcAgent version is read from there.
6. Smaller things: neutral defaults and texts in the chat (default backend, skill name in the prompt), documentation
   examples for several CLIs.

## Deterministic first, agent second

Wherever a result can be produced deterministically (templates, generators, checks, formatting, report and
documentation skeletons), TcAgent shall do that first and let the agent only review and refine it. The output becomes
reproducible and fewer tokens are spent. The list of candidates (what the agent does today that a program could do), the
first conversions and the next steps: [DETERMINISTIC_FIRST.md](DETERMINISTIC_FIRST.md).

## Implementation steps (proposal)

0. **Client neutrality, points 1–5 (high priority, as soon as possible)**: `tc_ask_user` → one guide file and neutral
   settings → ACP in the chat window (tried with Gemini CLI and Copilot first) → neutral texts.
1. Levels × platforms for the existing kinds (coding rules, risk rules, lessons, knowledge, doc templates):
   `TCAGENT_COMPANY`, `platforms\`, `config.json`, detection and the question on ambiguity, file header, `locked`/`force`,
   one file per topic/lesson, split command.
2. `tc_skills` (Agent Skills format) with the mirror into the skill folders of the set-up CLIs.
3. Workflows and gates (`tc_activate` only after a build without errors, on by default and switchable).
4. Run logs and the improvement loop (`tc_improve`), moving knowledge up with the name check, pull requests for shared
   levels.
5. Deterministic-first candidates.
