# Web Advisor (experimental)

> **Prototype.** It listens on `localhost` only, so only the PC it runs on can open it. Network access with TLS and a login,
> running it on the controller of a machine, other AI clients than Claude Code and a local model are not built yet.

The web Advisor is a page for the person at a running machine: an operator or a service technician who does not know the
program or its variables. They ask in their own words - "why does the station not start?" - and get an answer in plain
language, with the signals named by what they mean and the evidence below it. Next to the chat the page shows, without any
AI, live values, a trace, why a condition is FALSE and what the Advisor sees right now.

The page is plain HTML: it works in any browser, offline, and inside an HMI page (an iFrame control).

**It only reads.** Nothing on the page and nothing the chat can call changes code, values or the PLC state.

## Start

```
TcAgent.exe serve --solution D:\Projects\LineA --target local
```

Then open <http://localhost:8851/>. Ctrl+C ends the server.

| Option | Meaning |
|---|---|
| `--solution <dir or .sln>` | The TwinCAT project of the machine: the chat reads its code, the page compares it with what runs on the PLC. |
| `--target local\|<AmsNetId>` | The PLC to read from (default `local`). A remote target needs an ADS route. |
| `--plc-port 851` | ADS port of the PLC. |
| `--port 8851` | Port of the page. |
| `--no-chat` | Only the parts without AI. |
| `--frame-ancestors <origin>,...` | Other origins that may show the page in a frame (an HMI page on another port is allowed anyway when it is on localhost). |
| `--lang de\|en` | Language of the page (default: the answer language of the TcAgent Chat). |

The chat uses **Claude Code**, signed in on this PC (`claude auth login`). Questions go to the AI service of that login,
together with the values and code the agent reads to answer them.

## What keeps it read-only

- **The page's own endpoints** only read over ADS and read files. A test checks that their code has no ADS write call.
- **The chat** runs Claude Code without a window with **no built-in tools** (no shell, no file access, no web) and with one MCP
  server only: TcAgent started in the **diagnosis role** (`TCAGENT_ROLE=diagnosis`, `TCAGENT_MODE=ask`). That server lists
  and runs only an allow list of reading tools - `ads_read`, `ads_symbols`, `tc_plc_state`, `tc_condition`, `tc_plc_read`,
  `tc_plc_search`, `tc_plc_references`, `tc_tree`, `tc_status`, `tc_io_vars`, `tc_lib_signatures`, `tc_version` and
  `tc_advisor` with `list`, `stats`, `watch_list`, `watch_check` - and refuses every other tool by name, plugin tools too.
  Tools that read but compile, open a project, move the editor or write files (`tc_build`, `tc_check`, `tc_open`,
  `tc_editor_open`, `tc_export` ...) are not in the list.
- **Only this PC:** the server answers only requests for `localhost`, `127.0.0.1` or `[::1]` (a foreign web page that points its
  own name at this PC is refused). A request that starts something (`POST`) needs JSON and the header `X-TcAgent-Request: 1`,
  which a foreign page cannot send.
- **Limits** protect the runtime: at most 50 symbols per read, 20 live values, 8 trace channels, 10 ms interval, 120 s per trace,
  2 traces and 2 chats at a time.
- **Audit:** the server's start and stop, every trace and every question go to `audit.jsonl`.

## The page

| Part | What it does |
|---|---|
| Chat | The question in plain language. The answer names signals by their comment; "What I looked at" lists the tools and values the agent used. |
| Live values | Search a signal by name or comment and watch its value (twice a second). |
| Trace | Records up to 8 signals for up to 120 s, shows them, counts edges and gaps, CSV download. The samples are read in an interval (at best about 10-20 ms on Windows), not every PLC cycle. |
| Condition | A condition as in the code: the value of each part and which part keeps it FALSE (as `TcAgent.exe condition --online`). With POU and instance the names are resolved like in the code. |
| Advisor | What is wrong now (runtime, PLC, cycle time, the fault signals of `.tcagent\advisor-watch.json`) and the open findings of the project, with the order for an engineer to copy. |

The header shows the PLC state and whether the project matches the code on the PLC ([ADVISOR.md](ADVISOR.md#advisor-live)).

## In an HMI page

Put an iFrame control on the HMI page with the address `http://localhost:8851/`. The page allows frames from localhost
origins; an HMI served from another host needs `--frame-ancestors https://<hmi-host>:<port>` (and, for now, a browser on
the same PC as the server).
