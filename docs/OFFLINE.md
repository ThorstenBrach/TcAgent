# Offline operation with a local model

TcAgent itself runs on your PC and needs no internet: it talks to TwinCAT through the Automation Interface and ADS. What
needs a cloud model is the AI agent in front of it. This page shows how to run the TcAgent Chat with a **local model**
instead, and what TcAgent still sends over the network when you let it.

> Status: the backend preset, the model picker and the settings are built. Tested so far: Qwen3 8B in LM Studio, with a
> question that needed one TcAgent tool call (see [Which models work](#which-models-work)); other setups may differ.
> Report what works and what does not with `tc_feedback` or an issue.

## The local backend: OpenCode over ACP

[OpenCode](https://opencode.ai) is an open-source agent CLI that speaks the Agent Client Protocol (`opencode acp`). It can
use any server that offers the OpenAI interface (`/v1`): [Ollama](https://ollama.com), [LM Studio](https://lmstudio.ai),
vLLM or a server of your company – on this PC or on another PC in your network. The TcAgent Chat runs it like the Copilot
backend: a persistent session, the `tcagent` MCP server handed over with the session, tool calls live, permission cards.

The chain is always the same: **TcAgent Chat → OpenCode → model server → model**. Only the address of the server changes.

1. Install OpenCode: `npm install -g @opencode/cli` (version 2, the current one; `opencode-ai` is the older version 1 line
   of the same project – both work), or the Windows zip from its download page.
2. Start a model server (one of the variants below) and load a model that can call tools.
3. Restart the IDE (or open a new TcAgent Chat window): once `opencode` is found, the backend list at the top left of
   the chat offers **Local model**. Nothing to set up; the entry in `%LOCALAPPDATA%\TcAgent\chat-backends.json` is only
   needed to change it:

   ```json
   "opencode": { "name": "Local model", "exe": "opencode", "args": "acp", "format": "acp" }
   ```

4. Enter the server in the TcAgent settings (below), choose **Local model** at the top left of the chat and ask. The
   model drop-down next to **Send** shows the models OpenCode offers: the local ones first, then OpenCode's cloud models
   marked **(cloud)** – those send your questions over the internet. The choice is remembered. Right of each local model
   the menu shows in grey what the server reports: **loaded · 16k context** for a model LM Studio has loaded (with the
   context it was loaded with), **up to 128k context** for one it has not, the size for Ollama; the tooltip adds
   quantization and architecture. Nothing is shown when the server does not answer.

## Where the model runs

### Ollama on this PC

`ollama pull qwen3:8b`, then `ollama serve` – it listens on `http://127.0.0.1:11434`. OpenCode finds a local Ollama by
itself; the setting is only needed to make one model the default. Give it a larger context: set `OLLAMA_CONTEXT_LENGTH=32768`
before `ollama serve`.

### LM Studio on this PC

1. In LM Studio search and download a model (to start: **Qwen3 8B**, quantization **Q4_K_M**, about 5 GB).
2. Tab **Developer**: load the model, set the context length to **32768** and **Start server**. The server listens on
   `http://127.0.0.1:1234`. Also set 32768 as the model's default context length (**My Models** > the gear of the model >
   *Context Length*): LM Studio loads a model on demand ("just in time") with that default, otherwise with 4096 tokens –
   too little for TcAgent.
3. The model id is shown in LM Studio next to the loaded model (e.g. `qwen/qwen3-8b`) – that is the model setting.
   OpenCode also finds a running LM Studio by itself and lists its models as `lmstudio/<id>`; the setting makes one of
   them the default.

### A model server on another PC in the network

A PC with a strong graphics card serves the model, your PC runs the IDE, TcAgent and OpenCode.

- **LM Studio** on that PC: tab **Developer** > server settings > **Serve on local network**.
- **Ollama** on that PC: set the environment variable `OLLAMA_HOST=0.0.0.0` (Windows: for the user, then restart Ollama).
- Allow the port (1234 for LM Studio, 11434 for Ollama) in the Windows firewall of that PC, for the private network only.
- The address is then `http://<name or IP of the PC>:1234/v1` (or `:11434/v1`). Test it in a browser:
  `http://<pc>:1234/v1/models` lists the models.

The requests go over your network unencrypted (http): use it in the company network or behind a VPN, not over the
internet.

### The TcAgent settings

TcAgent settings (Knowledge window **⋯ > TcAgent settings …**, page *Local model*):

| Setting | Example | Meaning |
|---|---|---|
| Local model: server address (`TCAGENT_LOCAL_LLM_URL`) | `http://127.0.0.1:1234/v1` | the server; `/v1` is added when the address has no path |
| Local model: model (`TCAGENT_LOCAL_LLM_MODEL`) | `qwen/qwen3-8b` | the model id as the server names it; the default in the drop-down |
| Local model: key variable (`TCAGENT_LOCAL_LLM_KEY_VAR`) | `LOCAL_LLM_KEY` | only for a server with a key: the *name* of a Windows environment variable that holds it |

With an address set, the chat writes `%LOCALAPPDATA%\TcAgent\opencode-local.json` (a provider `tcagent-local` with that
address and model) and starts OpenCode with `OPENCODE_CONFIG` pointing to it; OpenCode adds it to its own configuration.
The model appears as `tcagent-local/<model>`. A change applies with **New chat**. Without an address nothing is written
and OpenCode uses its own configuration (`%USERPROFILE%\.config\opencode\opencode.json`) – set servers there if you
prefer; never in an `opencode.json` of the solution folder, which OpenCode would read too and which goes into Git.

TcAgent never stores a key: it only writes `{env:<variable>}` into the file, OpenCode reads the variable.

### Which models work

TcAgent offers about a hundred tools. Small models lose track of that many tool descriptions; in our experience a model
needs good tool calling and a context window of at least 32k tokens.

- Switch off the modules you do not need in the Knowledge window, tab **Modules** (for example HMI, Motion, Safety) –
  every module off makes the tool list shorter.
- Prefer coding models with tool calling (Qwen3-Coder, Devstral, GPT-OSS and the like) of 20–30 billion parameters or
  more; 7–8 B models answer questions about the project but often fail at multi-step changes.
- Give the server a larger context (Ollama `OLLAMA_CONTEXT_LENGTH`, LM Studio the context length when loading).
- For a first test on a small PC: **Qwen3 8B** (Q4_K_M) calls tools reliably for its size; expect it to manage questions
  about the project and small changes, not long multi-step work.
- Expect slower answers than a cloud model; the reasoning-effort drop-down only appears for models that offer it.
  Tested: Qwen3 8B in LM Studio (16k context; 32k recommended) answered a question that needed one TcAgent
  tool call in about two to three minutes.
- **"n_keep … >= n_ctx: 4096"** or "context length" in the chat: the server loaded the model with too small a context.
  TcAgent's tool descriptions and instructions alone are about 14k tokens. Load the model with 32768 (LM Studio: see
  above, also as its default; Ollama: `OLLAMA_CONTEXT_LENGTH=32768`), then **New chat**. The chat shows this hint itself.
- Reasoning models (Qwen3, DeepSeek-R1) write their thoughts between `<think>` and `</think>`; the chat leaves them out
  and shows only the answer.

## What TcAgent sends over the network

| What | When | Switch |
|---|---|---|
| Update check (anonymous GET of the release list on GitHub) | at most once a day, from the extension | chat **⋯ > About**, section Updates: "Look for new TcAgent versions once a day"; `updates.json` `{"check": false}` of the company or team level locks it |
| Built-in knowledge and the TcAgent knowledge repository | the daily look for new built-in knowledge; browsing the repository in the Sources tab | the same section: "Look for new built-in knowledge …", "Offer the TcAgent knowledge repository …" (`{"knowledgeSource": false}`) |
| Knowledge and skill sources (Git fetch) | when you refresh or update a source, and the daily look at the sources | "Look for newer versions in the repo sources once a day" (`{"sources": false}`); a source on a folder or share needs no internet |
| Reference documents (`knowledge.md` links, InfoSys) | only when the agent calls `tc_docs` / `tc_knowledge` for a web link | do not list web links; use folders and shares |
| Web search for the agent | only if `TCAGENT_SEARCH` is set | leave it unset |
| [Web Advisor](WEB_ADVISOR.md), chat | only when it is allowed: the questions with the values and code read for them go to the service of Claude Code; a local model is not possible there yet | settings page Web Advisor, **Chat** off (`--no-chat`): page, views, step chains and recordings work without internet |
| Web Advisor, phone (trial) | only when it is allowed and somebody connects a phone: an encrypted port in the local network, for an hour at most | **Connect a phone** (default off) |
| Feedback | `tc_feedback` writes files; opening an issue is a link you click | – |

Without network these calls fail quietly (the update notice stays away, a source keeps its last state); nothing else
in TcAgent needs the internet. The AI client in front of it – here OpenCode with a local model – decides what it sends.

## Voice input without internet

The voice input of the chat (*Settings > Voice input*, see the user guide) works offline with the built-in Whisper: the
recognition runs in `TcAgent.exe stt`, on the graphics card (Vulkan) when there is one, else on the CPU. The speech recognition and a model have to come onto the PC once -
neither is in the TcAgent package. With internet, switching voice input on downloads them (nuget.org, whisper.cpp's model
repository). Without internet, put these files into a folder or company share and choose *Install from folder …* (or set
`"source"` in the `voice.json` of the company or team level, then *Install* takes them from there):

| File | From | Check |
|---|---|---|
| `whisper.net.runtime.1.8.1.nupkg` | https://api.nuget.org/v3-flatcontainer/whisper.net.runtime/1.8.1/whisper.net.runtime.1.8.1.nupkg | SHA-256 `ce839edb02f5ef8967623634b659f8defefa559c6e92c67a1b308f5af0a33821` |
| `whisper.net.runtime.noavx.1.8.1.nupkg` | https://api.nuget.org/v3-flatcontainer/whisper.net.runtime.noavx/1.8.1/whisper.net.runtime.noavx.1.8.1.nupkg | SHA-256 `17f15160ddd0ea0ff5642957cca6d6d527877c0c78a9c32f23d6fb685a91cebd` |
| `whisper.net.runtime.vulkan.1.8.1.nupkg` (graphics card) | https://api.nuget.org/v3-flatcontainer/whisper.net.runtime.vulkan/1.8.1/whisper.net.runtime.vulkan.1.8.1.nupkg | SHA-256 `bdb4eaba49348194c5e8774ff208bb9d056f1ce58e3e8c00a4f8fd1e88f245d1` |
| `ggml-small.bin` (or `ggml-base.bin`, `ggml-large-v3-turbo-q5_0.bin`) | https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin | SHA-1 of whisper.cpp's model list |

TcAgent checks every file and refuses one that does not match. From the command line: `TcAgent.exe stt install --from
<folder>` and `TcAgent.exe stt download small --from <folder>`; `TcAgent.exe stt remove` deletes everything again. A ggml
file can also be chosen directly as *Own model file*. The audio is kept in memory only
and never leaves the PC. An external transcription service (OpenAI-compatible `/v1/audio/transcriptions`) can be a
server in the local network as well, e.g. whisper.cpp's `whisper-server` on a PC with a GPU.
