# Plain-text ST files

TcAgent can write the PLC code of a TwinCAT project as plain Structured Text files – one `.st` file per POU, GVL, DUT
and interface, with the methods, properties and actions in the POU file – and take changed files back into the
existing project. Use it for code reviews and diffs in Git, for editing with any text editor or AI tool, and as a CI
gate that keeps a committed text mirror of the project up to date.

```powershell
TcAgent.exe st export --solution MyMachine.sln              # project -> st\<PLC project>\...\<name>.st
TcAgent.exe st check  --solution MyMachine.sln              # exit 1 if the .st files or references.json differ
TcAgent.exe st import --solution MyMachine.sln --dry-run    # what would change in the project
TcAgent.exe st import --solution MyMachine.sln              # .st files -> existing project
```

The agent uses the same with `tc_plaintext` (`action` = `export`, `check` or `import`, see [TOOLS.md](TOOLS.md#tc_plaintext)).
All three work on the whole PLC project, on single folders or on **single objects** (one POU, GVL, DUT or interface = one
`.st` file): `only` / `--only` with folders and object names, see [Only a part of the project](#only-a-part-of-the-project).
In Visual Studio / the XAE Shell the same is in the context menu of the project tree: **Export ST …** / **Import ST …** on
the PLC project or a folder (a tree to choose the objects) or on a single object (a Save / Open dialog for its one `.st` file).

All three commands work on the project files (`.plcproj`, `.TcPOU`, `.TcGVL`, `.TcDUT`, `.TcIO`) – no IDE is started,
a large project takes seconds. Tasks (`.TcTTO`) and other files are not exported.

## Folder layout

```
<folder>\<PLC project>\references.json                         library references of the PLC project
<folder>\<PLC project>\<folder in the PLC project>\<name>.st
```

For example `st\ExampleLibrary\references.json` next to `st\ExampleLibrary\Core\...`.

`<folder>` is `--out` (export/check) or `--from` (import), default `<solution folder>\st`. `<PLC project>` is the name of
the `.plcproj` file without extension - a folder exported from a project with another name is imported with
`--from-plc <name>` (tool: `fromPlc`) into the one PLC project chosen with `--plc`. The folders below it are the folders of the PLC project
(`<Compile Include="Gpib\GpibSerialFB.TcPOU">` → `st\MyPlc\Gpib\GpibSerialFB.st`). The `.plcproj` files are found by
searching the solution folder (without `bin`, `obj`, `_Boot`, `_Libraries`, `.git`, `.vs`); `--plc` selects PLC projects
by `.plcproj` name or PLC project name, also with ` Project` (`--plc MyPlc` or `--plc "MyPlc Project"`).

## references.json

`export` writes the library references of each PLC project to `<folder>\<PLC project>\references.json` (an array of
`Name`, `Version`, `DistributorName`, `Namespace`): UTF-8 without BOM, CRLF, 2 blanks indentation, no line end after the
closing `]`.

```json
[
  {
    "Name": "MyLibrarySysDep",
    "Version": "*",
    "DistributorName": "Thorsten Brach",
    "Namespace": null
  },
  {
    "Name": "Tc3_IotBase",
    "Version": "*",
    "DistributorName": "Beckhoff Automation GmbH",
    "Namespace": "IotBase"
  }
]
```

Source is the `.plcproj`:

| `.plcproj` | references.json |
|---|---|
| `<PlaceholderReference Include="Standard">` with `<DefaultResolution>Tc2_Standard, 3.4.5.0 (Beckhoff Automation GmbH)</DefaultResolution>` | `Name` `Tc2_Standard`, `Version` `3.4.5.0`, `DistributorName` `Beckhoff Automation GmbH` – from the default resolution, not from `Include` |
| `<PlaceholderResolution Include="Standard">` with `<Resolution>Tc2_Standard, 3.4.7.0 (…)</Resolution>` (placeholder properties in the library manager) | overrides the default resolution of that placeholder – the library TwinCAT really uses; an unreadable resolution is a warning and the default stays |
| `<LibraryReference Include="Tc3_IotBase,newest,Beckhoff Automation GmbH">` | `Name`, `Version`, `DistributorName` from `Include`; `newest` becomes `*` |
| `<Namespace>` | `null` when it equals the name, otherwise the namespace |
| `<Parameters>` of a placeholder (e.g. TcUnit's `GVL_PARAM_TCUNIT`) | not taken over |

The entries are sorted by name (ordinal, case-insensitive), so that Git diffs stay small. The versions are the ones
the project asks for (`*` = newest installed), not the resolved ones – for the resolved versions see `TcAgent.exe lock`
and `TcAgent.exe sbom`. A placeholder whose `DefaultResolution` is not `Name, Version (Distributor)` is left out with a
warning.

* `export` writes the file only when its content changes (counted with the `.st` files in "file(s) written" /
  "unchanged"); `--clean` never removes it – only `.st` files.
* `check` compares it like a `.st` file, line ends ignored: `missing: <PLC project>\references.json` or
  `differs: …` → exit 1.
* `import` ignores it: references are not written back into the project (no warning).

## File format

Every block (POU, method, `GET`, `SET`, action) is written the same way: its declaration, an empty line, its
implementation **indented by two blanks** and an empty line, then the `END_` line (column 1) and an empty line.
Whitespace at the beginning and end of TwinCAT's declaration and implementation text is not written; empty lines inside
the implementation are indented too. The POU ends with its `END_FUNCTION_BLOCK` (`END_PROGRAM`, `END_FUNCTION`) right
after its own body; its methods, properties and actions follow **after** it, in the order of the project file.

```
// comments and attributes before the header belong to the declaration
FUNCTION_BLOCK FB_Axis EXTENDS FB_Base
VAR_INPUT
  Execute : BOOL;
END_VAR

  _trig(CLK := Execute);                 <- implementation of the POU, indented by two blanks

END_FUNCTION_BLOCK                       <- END_PROGRAM / END_FUNCTION / END_FUNCTION_BLOCK

/// comments directly above a header belong to that method/property/action
METHOD PUBLIC M_Start : BOOL
VAR_INPUT
  Speed : LREAL;
END_VAR

  M_Start := TRUE;

END_METHOD

PROPERTY PUBLIC P_Speed : LREAL          <- no END_PROPERTY: two empty lines, then GET / SET


GET
VAR
END_VAR

  P_Speed := _speed;

END_GET

SET

  _speed := P_Speed;

END_SET

ACTION A_Reset:

  _speed := 0;

END_ACTION

```

| Object | Content of the `.st` file |
|---|---|
| POU (program, function block, function) | declaration, implementation, `END_PROGRAM`/`END_FUNCTION_BLOCK`/`END_FUNCTION`, then `METHOD … END_METHOD`, `PROPERTY …` with `GET … END_GET` / `SET … END_SET`, `ACTION <name>: … END_ACTION` |
| Interface (`.TcIO`) | declaration and two empty lines (no `END_INTERFACE`), then the methods (declaration, empty line, `END_METHOD`) and properties (`PROPERTY P : INT`, `GET` / `END_GET`, `SET` / `END_SET`) without implementations |
| GVL, DUT | the declaration (`VAR_GLOBAL … END_VAR`, `TYPE … END_TYPE` are complete) and two empty lines |

**How the import reads it:** the POU body ends at its `END_` line; after it every block starts with its
`METHOD <name>`, `PROPERTY <name>` or `ACTION <name>:` line in column 1 – comment and attribute lines directly above it
(`//`, `(*`, `{attribute ...}`) belong to it. A property ends at the next block (or the end of the file); an
`END_PROPERTY` / `END_INTERFACE` line is accepted and ignored. A method or action before the `END_` line of the POU (the
layout of earlier builds) is refused – export again.

**Safety net:** no declaration or implementation may contain a block line (`METHOD …`, `PROPERTY …`, `ACTION …:`, `GET`,
`SET`, `END_METHOD`, `END_PROPERTY`, `END_ACTION`, `END_GET`, `END_SET`, `END_FUNCTION_BLOCK`, `END_PROGRAM`,
`END_FUNCTION`, `END_INTERFACE` – also indented). Such a file is refused with its line number, e.g. a `METHOD` without
its `END_METHOD`.

### Declaration and implementation

On import a block is split into declaration and implementation:

1. the implementation is the indented part at the end of the block – lines that start with two blanks (or a tab), and
   empty lines between them; the two blanks are removed;
2. the declaration is the rest. It ends with its last `END_VAR` line or, without `END_VAR`, with the header line
   (`FUNCTION_BLOCK …`, `PROGRAM …`, `FUNCTION …`, `METHOD …`); a `GET`/`SET` without `END_VAR` has an empty declaration.
   Between the declaration and the implementation only empty lines and comments may stand – code there that is not
   indented is refused with its line number.

The export checks every object: if the text would not give back TwinCAT's declaration and implementation, it reports
the object as a warning (`the text does not reproduce the project exactly`).

### Graphical implementations

SFC, LD, FBD, CFC (and other non-ST) implementations are not plain text. The file contains the declaration and,
indented as an implementation, the line

```
  // @implementation SFC - not plain text, kept as it is in the project
```

instead of the implementation. Import keeps such implementations untouched – only the declaration can be changed.
Actions of an SFC chart are ordinary `ACTION` blocks when they are written in ST. SFC transitions, `<Folder>` entries
inside a POU and other XML (ObjectProperties …) are not exported and stay as they are.

### Line ends, whitespace, encoding

* `.st` files (and `references.json`) are UTF-8 without BOM, CRLF line ends. Non-ASCII characters (umlauts …) stay as
  they are. Import accepts LF line ends too (e.g. Git with `core.autocrlf`); `st check` compares independent of line ends.
* On import a block counts as **unchanged** when its text equals the project text apart from whitespace at the
  beginning and end of the text and at the ends of its lines (what the file does not keep, also when an editor removes
  trailing blanks) – then the project text is kept byte for byte, including its own line ends. A changed block keeps the
  style of the original text: a trailing line end only if the original had one, LF only if the original was LF-only,
  otherwise CRLF. New blocks: the declaration ends with a line end, the implementation not.

## What import does

* **Matching:** a `.st` file belongs to the object with the same PLC project, folder and name (file name = object name;
  the name in the declaration header must be the same). Methods, properties and actions are matched by name, case
  insensitive like IEC 61131-3; `GET`/`SET` by kind.
* **Changed blocks:** the CDATA text of the changed declaration/implementation is replaced. Ids, attributes, order and
  unchanged blocks stay byte-identical; the `<LineIds>` of a changed block are removed (TwinCAT creates them again).
* **New blocks:** new `METHOD`, `PROPERTY` (with its `GET`/`SET`), `ACTION`, or a new `GET`/`SET` of an existing property
  are added in TwinCAT's XML layout with new Ids.
* **New files:** a `.st` file without object creates a new `.TcPOU`, `.TcIO`, `.TcGVL` or `.TcDUT` (from the first
  `FUNCTION_BLOCK`/`PROGRAM`/`FUNCTION`, `INTERFACE`, `VAR_GLOBAL` or `TYPE` keyword) with the `TcPlcObject` version of
  the project's other files, and the `<Compile Include>` entry (plus missing `<Folder Include>` entries) in the
  `.plcproj` – inserted sorted, the rest of the file unchanged.
* **Never deleted:** objects without `.st` file are listed as "not in the text folder" and kept; methods, properties,
  actions and accessors missing in the file are listed as "kept".
* **Refused** (the whole import writes nothing, exit 1): a file that cannot be parsed (missing `END_` marker …), a
  renamed object (declaration header ≠ file name), an object moved to another folder, a sub-object whose kind changed
  (method ↔ action), a new object or block with a graphical implementation, a file that is not UTF-8, a new file whose
  `.TcPOU` already exists on disk without being in the `.plcproj`.
* Files are only written when their content changes; BOM and line ends of the project files are kept.
* Building a new project from `.st` files is not supported – import works on an existing PLC project.
* Code lines that start with a block keyword of the format (`END_METHOD`, `END_FUNCTION_BLOCK`, `METHOD <name>`, `GET`
  …, e.g. inside a block comment) cannot be represented: the export warns ("cannot be read back" / "does not reproduce
  the project exactly") and `st check` lists the object as `cannot be represented exactly`.

### The IDE must not have the solution open

TwinCAT keeps the project in memory and would overwrite files changed behind its back on the next save (or ask to
reload them). Therefore:

* `TcAgent.exe st import` (without `--dry-run`) looks in the Running Object Table for Visual Studio / XAE Shell
  instances and is **refused (exit 2) when one has the solution open**. If the check itself fails (e.g. an IDE does not
  answer within 60 s) the import is refused too, unless `--force` is given – use it only when you know the IDE is closed.
* `tc_plaintext action=import` (the agent) writes **through the connected IDE** when the solution is open there: changed
  declarations/implementations with the same write path as `tc_plc_write`, new methods/properties/actions/accessors
  like `tc_plc_create`, new objects as generated object files imported like `tc_import kind=pou_files`. Before it
  compares, it saves what is open in the IDE (agent mode), so objects created there before - e.g. by an import that a
  dialog stopped half-way - are in the `.plcproj` and are updated instead of reported as "exists on disk but is not in
  the plcproj". A new object that is in the IDE tree but not in the saved project is never created twice. The imported
  changes are not saved until `tc_save`; then `tc_check`. If the solution is open in a different IDE than the connected one the import
  is refused; if it is not open anywhere the files are written directly. `dryRun=true` (always in `propose` mode) only
  lists the changes.
* `TcAgent.exe st import --attach <pid>` does the same through that running IDE, without the agent (the context menu
  uses it); it does not save either.

`st export`/`st check` read the files on disk: save the project in the IDE first if it has unsaved changes.

## Only a part of the project

`--only <folder or object>[,…]` (tool: `only`) limits `export`, `check` and `import` to a part of the PLC project. Each
entry is relative to the PLC project (`/` works like `\`, `.st`/`.TcPOU` … at the end are ignored):

| Entry | Selects |
|---|---|
| `POUs\Motors` | the folder and everything below it |
| `POUs\Motors\FB_Motor` | this object |
| `FB_Motor` | the object of this name in any folder |
| `POUs\Motors\FB_Motor\Run` | a method, property or action: its object (the whole `.st` file) |

```powershell
TcAgent.exe st export --solution MyMachine.sln --plc MyPlc --only POUs\Motors,GVL_Main
TcAgent.exe st import --solution MyMachine.sln --plc MyPlc --only POUs\Motors --dry-run
```

* `export` writes only the `.st` files of the part; `--clean` removes only `.st` files of the part. `references.json` is
  neither written nor compared (it belongs to the whole project).
* `check` compares only the part.
* `import` reads only the `.st` files of the part: other changed files in the text folder are not taken; new files below
  a selected folder are created; objects of the part without `.st` file are kept as always.
* An entry that matches nothing is a warning; an export where nothing matches is an error.

`--json` (export, check, `import --dry-run`) prints one JSON line instead of the text: `items` (every object of the part
with `path`, `kind` POU/GVL/DUT/ITF and `status` – check: `same`, `differs`, `missing` = no .st file, `new` = .st file
without object; export: `written`, `unchanged`), `changes` (import: one entry per changed or new object), `warnings`,
`errors`.

**Context menu (only for the user – the agent and pipelines use `tc_plaintext` / `st` with `only`/`--only` and never see a
dialog):** **Export ST …** / **Import ST …** on nodes of a PLC project in the Solution Explorer save the solution first.

* **One object** (POU, GVL, DUT, interface; a method, property or action means its object): Export opens a Save dialog
  for one `.st` file (default `<solution folder>\st\<PLC project>\<folder>\<name>.st`), Import an Open dialog for one
  `.st` file – its name does not matter, it goes into the selected object.
* **A folder, the PLC project or several nodes:** a dialog like TwinCAT's PLCopenXML dialog – the objects below the node
  as a tree with check boxes and their state (✎ changed, + new / no .st file yet, ✓ unchanged; from `st check --json`),
  the text folder with **Browse …**, **Select all / Select none / Changed only**. Export checks everything, Import only
  the changed and new files.
* **Import** then shows the changes per object (from `st import --dry-run --json`) with **Import** / **Cancel** (Enter
  and Esc cancel) and writes them with `st import --attach <pid of this IDE> --only …`: the same import as `tc_plaintext`
  through the open IDE (see below), not saved afterwards.
* Success is a line in the status bar of the IDE; errors are a dialog with the log behind **Details**.

<p><img src="img/st/context-menu.png" width="220" alt="Export ST … and Import ST … in the context menu of a PLC folder, next to PLCopenXML"> <img src="img/st/export-tree.png" width="500" alt="Export ST: the objects of the folder as a tree with check boxes and their state"></p>
<p><em>Right-click a PLC folder or project: Export ST … opens the tree of its objects – all checked, the changed ones marked.</em></p>

<p><img src="img/st/import-tree.png" width="500" alt="Import ST: only the changed .st file is checked"> <img src="img/st/import-preview.png" width="470" alt="Import ST: the changes per object before anything is written"></p>
<p><em>Import ST … checks only the changed and new files, then shows what changes in the project – Import or Cancel.</em></p>

## In the pipeline

```powershell
TcAgent.exe st check --solution MyMachine.sln     # exit 1: the committed st\ folder is out of date
```

Commit the `st` folder together with the project: pull requests then show readable ST diffs next to the XML, and
`st check` fails the pipeline when someone changed the project without running `st export`. In
`.tcagent/pipeline.json`: `{ "run": "st", "args": ["check"] }`. See [PIPELINE.md](PIPELINE.md#plain-text-st-files).

`st check` covers `references.json` too: a changed library reference without `st export` fails the gate.

Exit codes: `0` OK · `1` `check`: differences (listed as `missing`, `differs`, `not in the project`,
`cannot be represented exactly`); `import`: errors,
nothing written · `2` wrong call, no matching PLC project, or `import` refused because the solution is open in an IDE ·
`3` the project files cannot be read.
