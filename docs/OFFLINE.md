# Offline operation with a local model

TcAgent itself runs on your PC and needs no internet: it talks to TwinCAT through the Automation Interface and ADS. What
needs a cloud model is the AI agent in front of it. This page shows how to run the TcAgent Chat with a **local model**
instead, and what TcAgent still sends over the network when you let it.

> Status: the backend preset and the model picker are built; a setup with Ollama has not been tested end to end yet.
> Report what works and what does not with `tc_feedback` or an issue.

## The local backend: OpenCode over ACP

[OpenCode](https://opencode.ai) is an open-source agent CLI that speaks the Agent Client Protocol (`opencode acp`) and can
use a model served by [Ollama](https://ollama.com) or any OpenAI-compatible server (LM Studio, vLLM, a server of your
company). The TcAgent Chat runs it like the Copilot backend: a persistent session, the `tcagent` MCP server handed over
with the session, tool calls live, permission cards.

1. Install Ollama and pull a model that can call tools, for example `ollama pull qwen3-coder:30b` (see below for sizes).
   Start it with `ollama serve` (it listens on `http://127.0.0.1:11434`).
2. Install OpenCode: `npm install -g @opencode/cli` (or the Windows zip from its download page).
3. In the TcAgent Chat click **⋯ > Set up clients**: when `opencode` is found, the backend **Local model (OpenCode)** is
   added to `%LOCALAPPDATA%\TcAgent\chat-backends.json`. By hand:

   ```json
   "opencode": { "name": "Local model (OpenCode)", "exe": "opencode", "args": "acp", "format": "acp" }
   ```

4. Choose **Local model (OpenCode)** in the chat. The model drop-down next to **Send** shows the models OpenCode offers
   (with Ollama running, the pulled models appear as `ollama/<model>`); the choice is remembered.

### Endpoint and model

OpenCode finds a local Ollama on `127.0.0.1:11434` by itself. For another server, set it in OpenCode's own configuration
`%USERPROFILE%\.config\opencode\opencode.json` (not in the solution folder – OpenCode also reads an `opencode.json` of the
working folder, which is the solution):

```jsonc
{
  "$schema": "https://opencode.ai/config.json",
  "model": "ollama/qwen3-coder:30b",
  "providers": {
    "ollama": { "settings": { "baseURL": "http://gpu-server.example.local:11434/v1" } }
  }
}
```

A server that needs a key: write `"apiKey": "{env:LOCAL_LLM_KEY}"` and set the variable for your Windows user – never
the key itself into a file in Git. TcAgent stores no key for this backend.

### Which models work

TcAgent offers about a hundred tools. Small models lose track of that many tool descriptions; in our experience a model
needs good tool calling and a context window of at least 32k tokens.

- Switch off the modules you do not need in the Knowledge window, tab **Modules** (for example HMI, Motion, Safety) –
  every module off makes the tool list shorter.
- Prefer coding models with tool calling (Qwen3-Coder, Devstral, GPT-OSS and the like) of 20–30 billion parameters or
  more; 7–8 B models answer questions about the project but often fail at multi-step changes.
- Give Ollama a larger context: `OLLAMA_CONTEXT_LENGTH=32768` (or more) before `ollama serve`.
- Expect slower answers than a cloud model; the reasoning-effort drop-down only appears for models that offer it.

### TwinCAT CoAgent as an offline path

Beckhoff's TwinCAT CoAgent (TE1700) can use a local model too. TcAgent and CoAgent do not exclude each other: CoAgent's
own agent can work alongside, and TcAgent's command line (`TcAgent.exe check`, `tcunit`, `ci`) needs no model at all.

## What TcAgent sends over the network

| What | When | Switch |
|---|---|---|
| Update check (anonymous GET of the release list on GitHub) | at most once a day, from the extension | chat **⋯ > About TcAgent**, section Updates: "Look for new TcAgent versions once a day"; `updates.json` `{"check": false}` of the company or team level locks it |
| Built-in knowledge and the TcAgent knowledge repository | the daily look for new built-in knowledge; browsing the repository in the Sources tab | the same section: "Look for new built-in knowledge …", "Offer the TcAgent knowledge repository …" (`{"knowledgeSource": false}`) |
| Knowledge and skill sources (Git fetch) | when you refresh or update a source, and the daily look at the sources | "Look for newer versions in the repo sources once a day" (`{"sources": false}`); a source on a folder or share needs no internet |
| Reference documents (`knowledge.md` links, InfoSys) | only when the agent calls `tc_docs` / `tc_knowledge` for a web link | do not list web links; use folders and shares |
| Web search for the agent | only if `TCAGENT_SEARCH` is set | leave it unset |
| Feedback | `tc_feedback` writes files; opening an issue is a link you click | – |

Without network these calls fail quietly (the update notice stays away, a source keeps its last state); nothing else
in TcAgent needs the internet. The AI client in front of it – here OpenCode with a local model – decides what it sends.
