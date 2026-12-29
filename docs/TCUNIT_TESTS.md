# TcUnit test window

The window **TcUnit Tests** shows the TcUnit tests of the open solution like the Test Explorer of Visual Studio:
the tests read from the code, run buttons, live progress, red/green results with the failure message, an HTML test
report – in Visual Studio 2022 and in the TwinCAT XAE Shell (which has no Test Explorer). The same run is available to
the AI agent (tool `tc_test_run`) and on the command line (`TcAgent.exe tcunit`).

![TcUnit Tests window in Visual Studio 2022](img/tcunit-window.png)

*1670 tests of a real project; 17 of them ticked and run, the others switched off for this run.*

Contents: [Quick start](#1-quick-start) · [How it works](#2-how-it-works) · [Using the window](#3-using-the-window) ·
[Selectable tests: the enable bools](#4-selectable-tests-the-enable-bools) · [Describing tests](#5-describing-tests) ·
[What happens during a run](#6-what-happens-during-a-run) · [Configuration](#7-configuration) ·
[Test report](#8-test-report) · [Without the window](#9-without-the-window) · [Limits and troubleshooting](#10-limits-and-troubleshooting)

---

## 1. Quick start

1. Install the VS extension TcAgentBridge (double-click `TcAgent-<version>.vsix`, [INSTALLATION.md](INSTALLATION.md)).
2. Open the TwinCAT solution with your TcUnit tests and **View > Other Windows > TcUnit Tests** (or the **Tests**
   button of the TcAgent Chat). The window lists every suite instance and every test of the code.
3. Click **▶▶ Run All Tests**. The first run builds, activates the configuration on the local runtime and starts the
   PLC; later runs start within seconds as long as the code did not change.
4. Tick single tests or suites and click **▶ Run** – only those run. For this the suites need the enable bools of
   [section 4](#4-selectable-tests-the-enable-bools); without them a suite runs as a whole.
5. Click **📄** for the HTML test report of the last run.

## 2. How it works

```
 TcUnit Tests window (VS extension)            TcAgent.exe                         TwinCAT
 ──────────────────────────────────            ───────────                         ───────
 tree, buttons, progress, details   ── tcunit list ──>  reads .plcproj / .TcPOU files
                                    <── JSON (suites, tests, /// texts, bools)
 Run (ticked tests)                 ── tcunit run --tests ... ──>
                                                        save all, compare code ──> build + activate (only if changed)
                                                        reset PLC (ADS)        ──> all variables to initial values
                                                        write enable bools     ──> bRun_... := TRUE / FALSE
                                                        start PLC (ADS)        ──> TcUnit runs the switched-on tests
                                    <── one JSON event  read TcUnit's table    <── <suite>.Tests[i]: finished, failed, ...
                                        per line        (every 300 ms)
                                                        failure texts          <── runtime messages (EXP / ACT / MSG)
                                                        reset PLC again
 📄 Report                          ── tcunit report ─> HTML from the run (last.json) and the /// texts of the code
```

- **The tests come from the code.** TcAgent reads the project files: every function block that extends
  `TcUnit.FB_TestSuite` (also through other suites), every instance of it in a `PROGRAM` or GVL, every
  `TEST('…')` / `TEST_ORDERED('…')` with a literal name, the `///` comments and the enable bools. Nothing is
  registered or listed by hand; the list is read again after every build and when code files are saved.
- **TcUnit itself has no test filter.** The selection works with ordinary `BOOL` variables in the suites (`bRunSuite`,
  `bRun_<Test>`, all `TRUE` initially) around the test calls. Before a run TcAgent resets the PLC and writes them via
  ADS – `TRUE` for the selected tests, `FALSE` for the rest. Nobody writes them in a pipeline or after a normal
  activation, so there all tests run as before.
- **Live results** come from TcUnit's own table of each suite (`Tests[i]` with name, finished, failed, skipped,
  message, duration), not from parsing the log: a test turns red as soon as an assertion fails.
- **No IDE login:** start, stop, reset and the bools go via ADS; the IDE is only used to save, build and activate.
  That avoids the download and online-change questions of the IDE.

## 3. Using the window

The window is laid out like the Test Explorer: a tool bar with words, below it the counters as filter chips and the
search, the progress bar with the state of the run, then the list with the columns **Test**, **Description**,
**Result** and **Time** (drag the column borders in the header to change their width) and the details of the selected
line at the bottom. The status line shows the last message on the left and what the symbols mean on the right.

| Tool bar | What it does |
|---|---|
| ▶▶ **Run all** | Runs every test of the PLC project. |
| ▶ **Run selected** | Runs the ticked suites/tests – or, if nothing is ticked, the selected line. The others are switched off for this run. |
| ▶✖ **Run failed** | Runs the tests that failed in the last run. |
| ■ **Stop** | Stops the run: reset of the PLC; tests that have not finished stay "not run". |
| 📄 **Report** | HTML test report of the last run, opened in the browser ([section 8](#8-test-report)). |
| **⋯** | **Refresh** (F5 – reads the tests from the code again), **Expand all** / **Collapse all**, **Save selection …** / **Load selection …** – the ticked suites and tests as a test selection `*.tcunit.json` (default folder `.tcagent` of the solution, can be versioned with the project). The same file works on the command line: `tcunit run --tests @file`. |
| **All / Passed / Failed / Off** | The counters are filters: a click shows only those tests (several can be combined), **All** shows all again. **Off** = switched off for the last run. |
| Search box (right, Ctrl+F) | Narrows the list to tests whose name, suite or description contains the text. |

- **Ticking:** the tests are chosen with check boxes – a click beside them loses nothing. A ticked suite ticks all
  its tests; if only some tests of a suite are ticked, the suite box is partly filled and only those tests run. A
  greyed-out checkbox means the test has no enable bool – it runs only with its whole suite or Run all (the tooltip says so). Space ticks the
  selected line.
- **Opening the code:** double-click a test (or Enter, or **Open code** in the details) opens its method in the TwinCAT
  editor at the `TEST(...)` line. Double-click on a suite opens/closes it.
- **Result** as a colored pill with symbol and word, a suite has one per kind: ○ not run, ◐ running, ✔ passed, ✖ failed, ⊘ switched off (for this run, or skipped by
  TcUnit). A suite shows its tests in words, e.g. "✖ 1 failed · ✔ 3 passed". A test that runs over many cycles shows
  "◐ running · cycle 37/100" when the progress block of the project reports the cycles (see
  [section 7](#7-configuration)), otherwise the time it has been running.
- **Switched off:** after a run the suites whose tests were all switched off are one line **⊘ switched off (n)** – open
  it to see them. The filter **Off** and a search show them where they are.
- **Progress:** while running "Running · 12 of 87 · <test> · about 1:20 min left · 2:13 min" – the time of the run, of
  the running test, its suite and the total go on every half second, also while one test takes long; after the run its
  result, e.g.
  "✖ 2 failed · 16 passed · 24 switched off · 12.5 s · target local runtime" (red or green). On the right the state of
  the runs with the target, e.g. "Not run yet · 9 tests · target: local runtime" or "Last run: 1 failed · 3 of 9 ticked ·
  target: local runtime". Inside one suite TcUnit calls all `TEST()` tests in the same PLC cycles (only `TEST_ORDERED()`
  tests run one after the other), so the name shown is the test called last; the results per test are exact anyway.
  With `TcUnit.RUN()` (all suites at the same time) the bar shows only "n of N finished". When tests failed, the
  numbers appear as soon as TcUnit is done ("… reading the failure messages …") and the failure texts with expected and
  actual values follow from the error list within a few seconds.
- **Module Tests switched off** ([PLUGINS.md](PLUGINS.md)): the window works as before and says at the top that the AI
  agent does not get the test tools, with "Switch on (for me)".
- **Details** (like the HTML report): name, result and time; description and test case text
  ([section 5](#5-describing-tests)); the failure as **Expected**, **Actual** and **Message**; suite, code (a link),
  the **Enable bool**; **Open code · Run again · Copy failure**; the **last 5 runs** of the test (kept per solution in
  `%LOCALAPPDATA%\TcAgent\tcunit\history.json`). Build errors of a run appear here as well.
- Light and dark theme of the IDE; F5 and Ctrl+F work while the window is active.

## 4. Selectable tests: the enable bools

The AI agent writes tests this way on its own (rule 8 of the TcAgent skill / agent guide); ask it *"make the tests of
FB_Motor_Test selectable"* for an existing suite. By hand:

### 4.1 The rules

| Bool | Where | Effect when `FALSE` |
|---|---|---|
| `RunSuite : BOOL := TRUE;` (with prefixes `bRunSuite`) | in the `VAR` of the suite (or of a base suite) | no test of this suite instance runs |
| `Run_<TestMethod> : BOOL := TRUE;` (with prefixes `bRun_<TestMethod>`) | in the `VAR` of the suite, one per test | this test is not called |

- Exactly these names, in either spelling – TcAgent recognizes both. Which one new suites get follows the existing suites,
  then the [naming style](USER_GUIDE.md#naming-style-with-or-without-prefixes) (without prefixes: `RunSuite`, with
  prefixes: `bRunSuite`). The examples below use the prefixed spelling. For a test in its own method the bool is named after the **method**; for a test written
  directly in the suite body (or called from it with a literal name) after the **test name**.
- Initial value `TRUE`, never written in your code, not `RETAIN`/`PERSISTENT` – the reset before a run must set them
  back to `TRUE`.
- Only the test **calls** are inside the `IF`s; the suite body itself keeps running (TcUnit needs it).
- A switched-off test is simply never called: TcUnit does not know it, and a suite without any switched-on test
  finishes at once – it does not block the run.

### 4.2 One test per method (recommended)

The quickest way to such a suite: *"Create the test suite for FB_Motor"* – `tc_test_skeleton` generates it with the
enable bools, a complete `InitialOutputs` test and one test per public method whose assertion fails until the expected
behaviour is written in.

```
/// Motor block: start, stop and fault handling
FUNCTION_BLOCK FB_Motor_Test EXTENDS TcUnit.FB_TestSuite
VAR
    bRunSuite                        : BOOL := TRUE;
    bRun_WhenStartedExpectRunning    : BOOL := TRUE;
    bRun_WhenStoppedExpectStandstill : BOOL := TRUE;
END_VAR

IF bRunSuite THEN
    IF bRun_WhenStartedExpectRunning THEN WhenStartedExpectRunning(); END_IF
    IF bRun_WhenStoppedExpectStandstill THEN WhenStoppedExpectStandstill(); END_IF
END_IF
```

```
/// The motor reports Running one cycle after Start
METHOD WhenStartedExpectRunning
TEST('WhenStartedExpectRunning');
...
TEST_FINISHED();
```

The name in `TEST('...')` is the method name, so a result maps to its method.

### 4.3 Tests written in the suite body

```
IF bRunSuite THEN
    IF bRun_DefaultsAreValid THEN
        TEST('DefaultsAreValid');
        AssertTrue(Condition := Settings.IsValid(), Message := 'defaults');
        TEST_FINISHED();
    END_IF
END_IF
```

### 4.4 One method, several tests (parameters)

A test method that runs with different parameters gets one call per test, each with a **literal** test name, and one
bool per test name:

```
VAR
    bRunSuite                       : BOOL := TRUE;
    bRun_SyncModes_ClientToServer   : BOOL := TRUE;
    bRun_SyncModes_ServerToClient   : BOOL := TRUE;
END_VAR

IF bRunSuite THEN
    IF bRun_SyncModes_ClientToServer THEN
        SyncModes( Active := TEST_ORDERED('SyncModes_ClientToServer'), Mode := 1 );
    END_IF
    IF bRun_SyncModes_ServerToClient THEN
        SyncModes( Active := TEST_ORDERED('SyncModes_ServerToClient'), Mode := 2 );
    END_IF
END_IF
```

```
/// Synchronization modes of the data sets
METHOD SyncModes
VAR_INPUT
    /// The test runs (result of TEST_ORDERED of the caller)
    Active : BOOL;
    Mode   : INT;
END_VAR
IF Active THEN
    ...
    TEST_FINISHED();
END_IF
```

Generated suites (one test per block, per enum value …) work the same way: the generator writes one `IF bRun_<name>`
with a literal name per test instead of a loop over `TEST(sName)`.

### 4.5 Base suites

`bRunSuite` (and helper methods) may be declared once in a common base suite
(`FUNCTION_BLOCK FB_MyTestSuite EXTENDS TcUnit.FB_TestSuite`); every suite derived from it has it.

### 4.6 Without the bools

Suites without the convention keep working everywhere: without `RunSuite`/`bRunSuite` the suite always runs, tests without
`Run_…`/`bRun_…` run whenever their suite runs ("whole suite only" in the window, greyed-out checkbox). Test names that are
not a literal (`TEST(sName)`) are known only at run time: they appear in the window after the first run, and their
suite runs as a whole.

### 4.7 Check

`TcAgent.exe tcunit list --solution <sln>` (or the agent: `tc_test_run action=list`) lists every test with the path of
its enable bool, e.g. `MAIN.fbMotor.bRun_WhenStartedExpectRunning`; a test without one has `"enable": null` (in the
list of the agent: `[no enable bool Run_…]`).

## 5. Describing tests

The `///` comments in the code are the descriptions of the window and of the report.

- **Suite instance:** a `///` comment above every instance in the test program, e.g.
  `/// UT-GPIB: GPIB commands and GpibSerialFB (without hardware)`.
- **Test:** a `///` comment above every test method – its first line (or sentence) is the description.
- **The whole test case:** below the first line the comment may hold the test case in sections. A line
  `Keyword: text` starts a section, `1.` and `-` lines are lists, links become clickable:

  ```
  /// UT-FN-001: IEC date is days since 1990
  /// Setup: Pure function test of the library conversion functions, no SDK.
  /// Steps:
  /// 1. Convert the dates 1990-01-01 and 2026-09-26 with DATE_TO_IEC_DATE.
  /// Expected:
  /// - 1990-01-01 gives 0.
  /// - 2026-09-26 gives 13417.
  /// Blocks: DATE_TO_IEC_DATE
  /// Link: https://example.com/cases/UT-FN-001
  METHOD UT_FN_001_IecDateIsDaysSince1990
  ```

  The first line (up to an empty `///` line or the first section) is the description; a sentence wrapped over several
  lines stays one description. Any keywords can be used; `reportGroupBy` ([section 7](#7-configuration)) groups the
  report by one of them (e.g. `Blocks`).
- **Tables:** lines that start and end with `|` become a table – the first line is the head, a Markdown separator line
  (`|---|---|`) may follow and is left out, columns of numbers are right-aligned. Any other line ends the table:

  ```
  /// H1 -> N12: via H2, approach and enter the nest N12.
  /// Path:
  /// | Step | Start      | Target     | Move mode       |
  /// |    1 | H1         | H2         | JOINTS_BLENDED  |
  /// |    2 | H2         | N12 Offset | PTP_BLENDED     |
  /// |    3 | N12 Offset | N12        | LINEAR_ABSOLUTE |
  ```

  The report and the details of the window show it with aligned columns; a line with `|` in the middle of the text
  stays text.
- **Tests called from the suite body** (4.3, 4.4) take the comment of the method they call. A `///` comment directly
  above the call adds to it, e.g. the block of this one test:

  ```
  IF bRun_GEN_04_MC_GroupResetFB THEN
      /// GEN-04 / MC_GroupResetFB: valid command, not executed
      /// Blocks: MC_GroupResetFB
      Run( Active := TEST_ORDERED('GEN_04_MC_GroupResetFB'), Idx := 27 );
  END_IF
  ```

- If the test cases live in a catalog of their own (a document, a YAML file), a small script can write them into the
  comments and check them in CI – e.g. a script that writes several hundred catalog cases into the comments of the
  tests and fails the build when a case has no test.

## 6. What happens during a run

1. **Target:** the local runtime by default. A test PLC in the network only if `target` in `.tcagent\tcunit.json`
   names it and it is allowed in `TCAGENT_ALLOW_TARGETS` (for the window: a Windows environment variable of the
   user, Visual Studio passes it on); then the window asks once per run.
2. **Save all**, then TcAgent compares the code with what the runtime runs (the project files and the build time of
   the PLC program in the runtime).
3. **Only if it changed** (or TwinCAT is in Config mode, or the runtime runs another program): **build**, boot
   project, **activate** and restart TwinCAT in Run mode (the boot project autostart is never changed: with it off the
   program is loaded through the IDE after the activation). TwinCAT stays in Run mode afterwards. Otherwise the run starts
   right away.
4. **Reset** of the PLC via ADS: the PLC stops, TcUnit starts from zero, all enable bools are `TRUE` again.
5. **Selection:** TcAgent writes *all* enable bools via ADS – `TRUE` for the selected tests, `FALSE` for the rest.
6. **Start** of the PLC via ADS; the window follows the progress.
7. **End:** after TcUnit has printed its results TcAgent takes the failure texts from the runtime messages, makes a
   **reset** again (so the next run can start right away) and keeps the results for the report.
8. **Output:** messages a test writes while it runs (`ADSLOGSTR` ...) appear as its **Output** - in the details of the
   window, in the report, in `last.json` and as `system-out` in JUnit, also for passed tests. TcUnit does not mark where a
   test starts in the log, so a message goes to a test when it names it (`fbMotor.TestStart`, `fbMotor@TestStart` or the
   test name as a word), or - on the local runtime, suites one after another - when only that test ran at the time. A
   message that fits no test is left out; to be sure, put the test name in the message.

Clicking a run button is the confirmation for the whole local run; there is no dialog per step. Every run is recorded
in the audit log (`tc_policy` shows where).

## 7. Configuration

Optional, in `<solution folder>\.tcagent\tcunit.json` (versioned in Git with the project):

```json
{
  "plcProject": "Tests",
  "target": "local",
  "timeout": "00:05:00",
  "progress": "GVL_Progress.Progress",
  "reportGroupBy": "Blocks"
}
```

| Key | Default | Meaning |
|---|---|---|
| `plcProject` | the only PLC project with TcUnit suites | PLC project the window runs (name or tree path `TIPC^Tests^Tests Project`) |
| `target` | `local` | `local` or the AmsNetId of a test PLC (must be in `TCAGENT_ALLOW_TARGETS`) |
| `timeout` | 5 minutes | maximum duration of a run (`"hh:mm:ss"` or seconds); then the PLC is reset and open tests stay "not run" |
| `progress` | empty | ADS path of a progress block, see below |
| `reportGroupBy` | empty | the report gets a second view that groups the tests by the values of this `///` section, e.g. `Blocks` for `/// Blocks: MC_GroupResetFB` (several values comma-separated) |
| `report` | TcAgent's own report | a command line of your own that makes the HTML report instead, run in the solution folder; `{junit}` = results of the last run (JUnit XML), `{html}` = file to write, also `{solution}`, `{solutionDir}` |

**Progress block (optional):** if the test project has a block like `TestProgressFB` (`GVL_Progress.Progress` with the
outputs `Total`, `Current`, `Done`, `Test`, `Remaining`, `Finished`, optionally `Cycle` and `Cycles` of the running
test), TcAgent reads it while the run goes and the progress bar shows its values; with `Cycle`/`Cycles` the running test
shows "◐ running · cycle 37/100". Without it TcAgent takes the running test from TcUnit itself.

## 8. Test report

**📄** in the window (or `TcAgent.exe tcunit report --solution <sln>`) makes an HTML report of the last run and opens
it in the browser – one self-contained file to archive or send:

![TcAgent test report](img/tcunit-report.png)

- Run information: time, duration, target, PC, git branch and commit (with a note on uncommitted changes), TcAgent
  version and the selection of the run.
- Cards: tests run, passed, failed, skipped / not run, pass rate and – separately – the tests switched off for this
  run (hidden in the list unless "show switched off" is ticked).
- Every suite instance with its purpose; every test with result, description and duration. Opened: the test case
  text of [section 5](#5-describing-tests) (`|` lines as a table), the failure text (`EXP` / `ACT` / `MSG`; failed tests are open from the
  start), code position, enable bool.
- With `reportGroupBy` a second view, e.g. by the function block under test: a test about several blocks is listed
  under each of them; switch between **Blocks** and **Suite** at the top.
- Search, "only failed", expand / collapse all; a summary table per suite (and per group); light and dark theme.

Good descriptions in the code make a good report – no separate report tool is needed. The texts are read from the
files when the report is made; a run and the 📄 button save what is open in the IDE first, so a changed comment is in
the report without a new download. Every run keeps its results in
`%LOCALAPPDATA%\TcAgent\tcunit\<solution>-<hash>\` (`last.xml` JUnit, `last.json` the run), outside the repository.
For a report tool of your own set `report` in the configuration; `tcunit report --builtin` still makes TcAgent's own.
The command comes with the solution (a cloned repository, say), so it runs only after you approved it once for this
solution and exactly this command text: the window shows the command and asks; on the command line `tcunit report`
prints an id, `tcunit report --approve <id>` approves and runs it. Until then, and after the command changed, TcAgent's
own report is made. TcAgent's own report encodes every text of the code and the runtime, links only http(s) URLs and
allows no external resources (Content-Security-Policy).

## 9. Without the window

A run started by the AI agent in the chat (`tc_test_run`) is shown live in the window as well – progress, results and the final state, as if it had been started there (the window opens without taking the focus). **Stop** in the window stops it as well: within about a second the run resets the PLC and ends as "cancelled" in the chat, and the agent does not start it again on its own. A run started by a TcAgent before 0.62 can only be stopped in the chat.

A run started anywhere else – in the IDE (activate the configuration, login, start), by another client or by a
pipeline on the same target – is followed too while the window is open: `TcAgent.exe tcunit watch` runs in the
background, sees the run start over ADS, takes the tests that run from the enable bools in the PLC and shows the
progress and the results. It only reads (the target must be allowed like for `ads_read`); stop such a run where it was
started. The window pauses it during its own runs.

- `TcAgent.exe tcunit list --solution <sln> [--plc <name>]` – the tests from the code as JSON: projects, suites,
  instances, tests with file, line, description, test case text (`details`) and the paths of the enable bools. No IDE
  needed.
- `TcAgent.exe tcunit run --solution <sln> | --attach [pid] [--tests <a,b>] [--plc <name>] [--target local|<AmsNetId>]
  [--timeout <s>] [--junit <file>] [--no-build] [--download]` – the run of [section 6](#6-what-happens-during-a-run).
  `--tests` takes instances (`MAIN.fbMotor`), suite types (`FB_Motor_Test`), single tests
  (`MAIN.fbMotor@WhenStartedExpectRunning`, `FB_Motor_Test.WhenStartedExpectRunning` or just the test name) or
  `@<file>` – a test selection saved in the window (`*.tcunit.json`, relative to the solution folder) or a `*.txt` file
  with one entry per line (a selection never sets the target); default all. The output is one JSON event per line (`plan`, `step`, `suite`, `running`,
  `result`, `progress`, `done`); a line `cancel` on stdin (or Ctrl+C) stops the run. `--download` builds and activates
  even if the code did not change. Exit code 0 = all passed, 1 = failed tests or build errors, 2 = refused target or
  unknown test names, 3 = infrastructure problem or timeout.
- `TcAgent.exe tcunit ensure --solution <sln> | --attach [pid] [--plc <name>]` – installs the TcUnit shipped with TcAgent
  (MIT license, `thirdparty\TcUnit`) into the library repository only if TcUnit is missing or older, and says whether the
  PLC project references it. In the chat: *"Make TcUnit ready for this project"* (`tc_library action=ensure_tcunit`, also
  adds the reference).
- `TcAgent.exe tcunit report --solution <sln> [--junit <file>] [--out <file.html>] [--builtin] [--approve <id>]` – the report of
  [section 8](#8-test-report). No IDE needed.
- In the chat: *"Run only the tests of FB_Motor_Test"*, *"Which tests failed and why?"* (tool `tc_test_run`,
  `action=list` lists the tests).

Pipelines keep using `sil` / `hil` ([PIPELINE.md](PIPELINE.md)); there nobody switches tests off, so all tests run.
A saved selection can run in a pipeline with `tcunit run --solution <sln> --tests @.tcagent\smoke.tcunit.json --junit
results\tcunit.xml`.

## 10. Limits and troubleshooting

| Situation | Explanation / remedy |
|---|---|
| A test has a greyed-out checkbox | No `Run_<Test>`/`bRun_<Test>` bool: it runs with its whole suite ([4.1](#41-the-rules)). |
| A suite always runs | No `RunSuite`/`bRunSuite` bool in the suite (or its base suite). |
| Tests appear only after the first run | Their names are not literals (`TEST(sName)`); give each test a literal name ([4.4](#44-one-method-several-tests-parameters)). |
| The window stays empty, "PLC project … file … not found" | The PLC project points to a `.plcproj` that is not there (in the `.tsproj` or its own `.xti` in `_Config\PLC`, path relative to that file) – check the path, or open and save the project once in TwinCAT. |
| A suite instance is missing | Instances are found in `PROGRAM`s and GVLs (also `ARRAY[..] OF`), not inside other function blocks. |
| "Writing … failed" at the start | The runtime runs an older program than the code – run once with download (`--download`) or build and activate. |
| "No PLC task calls …, the program with TcUnit.RUN" | The run stops at once, because the tests would never start. Call the program in a task (the message names the `tc_task` call), then run again. |
| Progress only "n of N finished" | `TcUnit.RUN()` runs all suites at the same time; `TcUnit.RUN_IN_SEQUENCE()` gives the test names. |
| A remote test PLC is refused | It must be in `TCAGENT_ALLOW_TARGETS` (user environment variable for the window, `--allow` is only for `hil`). |
| Report not created | No run yet, or the `report` command failed – the status line of the window shows its output. |
| A manual step ends at once as "manual" | Nobody can answer: no Visual Studio, a hidden IDE, `TCAGENT_CONFIRM=off` or `TCAGENT_MANUAL=off` ([11.3](#113-nobody-there-to-answer)). The start of the run says why. |

TcAgent reads TcUnit's internal tables (`GVL_TcUnit`, `<suite>.Tests[i]`); tested with TcUnit 1.3.2.

## 11. Manual test steps (Operator in the Loop, OIL)

**Operator in the Loop (OIL)** means a person at the machine takes part in a test run: judges what happened or enters a
value. It is not **Hardware in the Loop (HIL)** – `TcAgent.exe hil`, TcUnit on a remote test PLC with real I/O – and it
can be part of both a HIL and a SIL run, as long as somebody is there to answer.

Some tests cannot be judged by the code: the software moves real hardware and **a person has to say whether it was
right** (position reached, gripper closed, part placed), or has to **enter a value** (a teach position). The PLC library
**TcAgent**, shipped with TcAgent, adds two function blocks for this; TcUnit itself stays unchanged.

| Block | What the person sees | What the test gets |
|---|---|---|
| `TcAgent.ManualCheckFB` | title, instruction, optional image, the buttons of the step (`'OK\|Not OK\|Repeat'`), a comment field | `Answer`, `Comment`, `User`, `AnsweredAt`; `TcAgent.AssertManual(Check, 'OK')` evaluates it |
| `TcAgent.UserInputFB` | up to 8 fields: number (range, unit, decimals), text (length), selection list, checkbox – each with label and default | `Values.Number[i]`, `Values.Text[i]`, `Values.Selection[i]`, `Values.Checked[i]`, typed and checked; `TcAgent.AssertUserInput(Input)` |

### 11.1 When to use it - and when not

- **Use it** when a person has to judge something on real hardware that the code cannot measure (part placed, gripper
  closed, no collision, the right colour), or has to enter a value only a person knows (a teach position, a part size).
- **Not** as a replacement for an automatic assert: whatever the PLC can check, it checks itself. A test with a manual
  step needs a person at the machine and does not run unattended - keep such tests in a suite of their own, so a pipeline
  can leave them out.
- Not for questions to the developer while writing tests - an AI agent asks those in the chat (`tc_ask_user`).

### 11.2 How it runs
- The test calls the block in **every cycle** until `Done` (a TcUnit test over several cycles), then `TEST_FINISHED()`.
- **One step at a time.** The library has one request slot; steps of parallel suites wait. The time limit
  (`Timeout`, default 5 minutes) counts only while the step's own dialog is shown.
  `Timeout := T#0S` means **no time limit**: the dialog shows "No time limit" instead of the remaining time and stays until
  the person answers or presses **Abort test run**. It still never hangs without a person: no operator = `MANUAL` at
  once, and when TcAgent goes away while the dialog is open the step ends as `Aborted` after 5 s.
- During a run (TcUnit Tests window, `tc_test_run`, `tcunit run --attach`) TcAgent reads the active step over ADS and
  shows a **modal dialog in Visual Studio**: title, instruction, image, buttons or fields, comment, remaining time and
  always **Abort test run**. Input fields are checked while typing (type, range, decimals, length); **OK** is enabled only
  when every value is valid, and TcAgent checks them again before it writes them.
- TcAgent writes back the button, the comment, the values, the **Windows user** and the **time**, nothing else: what
  happens with the values is in the test code. The run's own timeout pauses while a step is shown and waits for its
  answer, at most for the step's own time limit plus a minute. A run also ends when every selected test has its final
  result, even if TcUnit's "finished" flag cannot be read.
- **Abort test run** ends the step as `Aborted`; the test fails (its own clean-up code still runs for about 2 s), then
  TcAgent stops the run and resets the PLC – the remaining tests are "not run", the run's status is `aborted`.

<p><img src="img/tcunit-manual-step.png" width="640" alt="Manual test step dialog of a UserInputFB: a distance with range, a speed as a selection list, a checkbox, an optional comment, the time left, Abort test run and OK"></p>

> **Abort test run is a software stop of the test run only. It never replaces the emergency stop of the machine.**
> Whoever runs tests that move hardware stands at the machine with the emergency stop within reach.

### 11.3 Nobody there to answer

When nobody can answer – a pipeline or command line run without Visual Studio, a hidden IDE, `TCAGENT_CONFIRM=off` or
`TCAGENT_MANUAL=off` – TcAgent does not count the heartbeat of the library, and the block ends **at once** as
`Skipped`: never as passed, it never waits. `AssertManual` / `AssertUserInput` then fail the test with
`MANUAL SKIPPED: …`, and TcAgent reports such a test as **manual**: its own status in `last.json`, a hand in the
window, "manual" in the HTML report, `<skipped>` in JUnit; it does not fail the run (exit code). `UserInputFB` with
`UseDefaultsWithoutOperator := TRUE` uses the default values instead (`DefaultsUsed`) – only when the test says so.
Other TcUnit tools (without TcAgent) see such a test as failed, never as passed.

### 11.4 Only a person answers

There is no tool to answer a step. `ads_write` and the runtime restore (`tc_backup`) refuse the handshake
(`TcAgentManualQueue`) and every symbol inside an `ManualCheckFB` / `UserInputFB` for AI agents. The answer comes
only from a click in the dialog. The agent sees the answers afterwards in the result of `tc_test_run`.

### 11.5 Traceability

Every step is recorded with title, instruction, buttons or field definitions, outcome (answered, timeout, aborted),
answer, values, comment, person and time: in `last.json` (`results[].manual`), in the HTML report (section "Manual
steps" of the test, with the image), in JUnit (`<system-out>` of the test case) and in the audit log
(`tcunit_manual_step`).

### 11.6 The library in a project

The library is shipped with TcAgent (`plc\library\TcAgent\<version>\TcAgent.library` next to `TcAgent.exe`; source in
`plc\TcAgentLib` of the repository). TcAgent installs it only when you ask:

- in the chat: *"Make the TcAgent PLC library ready for the test project"* – `tc_library action=ensure_tcagent` asks
  you first, installs it into the library repository if it is missing or older, and adds the reference only with
  `reference=true`;
- on the command line: `TcAgent.exe tcunit ensure --tcagent-lib --solution <sln> [--reference] [--yes]` (asks, or
  `--yes` in a pipeline).

The library depends on TcUnit (`AssertManual` uses TcUnit's asserts). `TcAgentManualQueue.LibraryVersion` and
`TcAgentManualQueue.InterfaceVersion` tell TcAgent which version runs; when the interface version does not fit, TcAgent says so at the
start of the run and the steps end as skipped – update the library with `ensure_tcagent`.

### 11.7 Example: a demo gripper

A simulated gripper (`DemoGripperFB`: `Close` in, `Closed` out after 300 ms) stands in for real hardware; the same code
works with a real one. Names follow the library's style: no type prefixes, `FB`/`Enum` as suffix.

```
/// Demo gripper: manual checks by a person (TcAgent.ManualCheckFB, TcAgent.UserInputFB)
FUNCTION_BLOCK DemoGripperTestFB EXTENDS TcUnit.FB_TestSuite
VAR
    RunSuite : BOOL := TRUE;
    Run_GripperHoldsPart : BOOL := TRUE;
    Run_TeachPickPosition : BOOL := TRUE;
    /// Simulated gripper of the demo station (stands in for real hardware)
    Gripper : DemoGripperFB;
    Check : TcAgent.ManualCheckFB;
    Input : TcAgent.UserInputFB;
    /// The pick position the person entered (used by the next step of the test)
    PickPosition : LREAL;
    PartSize : INT;
END_VAR

IF RunSuite THEN
    IF Run_GripperHoldsPart THEN GripperHoldsPart(); END_IF
    IF Run_TeachPickPosition THEN TeachPickPosition(); END_IF
END_IF
```

```
/// The gripper closes on the part - a person confirms that the part is held
METHOD GripperHoldsPart
TEST('GripperHoldsPart');
Gripper(Close := TRUE);
IF Gripper.Closed THEN
    Check(Title := 'Gripper holds the part?',
          Instruction := 'Look at the gripper of the demo station: is the part held firmly and centred between the jaws?',
          Buttons := 'OK|Not OK|Repeat',
          Timeout := T#2M);
    IF Check.Done AND Check.Answer = 'Repeat' THEN
        Check.Reset();                                  // ask again in the next cycle
    ELSIF TcAgent.AssertManual(Check, 'OK') THEN
        Gripper(Close := FALSE);                        // clean-up after every outcome (also abort)
        TEST_FINISHED();
    END_IF
END_IF
```

```
/// A person enters the pick position and the part size; the test uses the values
METHOD TeachPickPosition
TEST('TeachPickPosition');
Input.SetNumber(Index := 1, Label := 'Pick position', DefaultNumber := 120.0, Minimum := 0.0, Maximum := 500.0, Unit := 'mm', Decimals := 1);
Input.SetSelection(Index := 2, Label := 'Part size', Options := 'Small|Medium|Large', DefaultSelection := 2);
Input.SetCheckbox(Index := 3, Label := 'Gripper fingers changed', DefaultChecked := FALSE);
Input(Title := 'Teach pick position',
      Instruction := 'Jog the axis to the pick position of the demo station and enter the position shown on the axis display.',
      Timeout := T#5M);
IF TcAgent.AssertUserInput(Input) THEN
    // the test decides what happens with the values - TcAgent only wrote them into Input.Values
    PickPosition := Input.Values.Number[1];
    PartSize := Input.Values.Selection[2];
    AssertTrue(Condition := PickPosition >= 0.0 AND PickPosition <= 500.0, Message := 'pick position out of range');
END_IF
IF Input.Done THEN
    TEST_FINISHED();
END_IF
```

`Image` names a file relative to the PLC project folder (or the solution folder), e.g. `'Images\gripper.png'`; it is
shown in the dialog and kept in the HTML report.
