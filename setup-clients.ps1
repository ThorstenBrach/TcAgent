# Registers TcAgent as an MCP server in all installed AI clients and distributes the agent guide.
#   Claude Desktop, Claude Code, GitHub Copilot (Visual Studio + Copilot CLI), Gemini CLI, OpenAI Codex CLI (ChatGPT)
# Changes only the "tcagent" entry or the marked section. A file is written only if its content changes; then a backup
# *.bak-<time> is created first. Per file the very first backup (the state before TcAgent) and the last 3 are kept.
#
#   powershell -ExecutionPolicy Bypass -File .\setup-clients.ps1
#   powershell -ExecutionPolicy Bypass -File .\setup-clients.ps1 -SolutionDir C:\Projects\MyMachine
#
# -SolutionDir: additionally writes the guide into the project (for Git/team): AGENTS.md as the single source, CLAUDE.md and
#  GEMINI.md import it, .github\copilot-instructions.md points to it.
# -GuideMode: how the agent CLIs get the guide on the user level (kept in settings.json "guideMode", so later runs, e.g. after
#  an update of the extension, keep the choice):
#    skill  (default) as the skill "twincat-tcagent" (%USERPROFILE%\.claude\skills for Claude Code, %USERPROFILE%\.agents\skills
#           for Copilot CLI, Gemini CLI and Codex): only name and description are in every session, the guide loads when a
#           TwinCAT task needs it. A guide block from earlier versions is removed from the global instruction files (backup).
#    global the whole guide in the global instruction files (~\.copilot\copilot-instructions.md, ~\.gemini\GEMINI.md,
#           ~\.codex\AGENTS.md) - for client versions without skill support. Loaded in every session, also unrelated ones.
#    none   no guide on the user level (existing blocks and the skills are removed); -SolutionDir still writes the project files.
# The settings (environment variables of TcAgent) are kept in %LOCALAPPDATA%\TcAgent\settings.json - the single source.
# Never a downgrade: when the clients already use a newer TcAgent (settings.json "server", its TcAgent.exe still exists), the
# registration is left alone - e.g. an older extension in a second IDE (XAE Shell) runs this script with its own version.
# -AllowDowngrade registers the given TcAgent.exe anyway. -RegisteredBy names who ran the setup (kept in settings.json).
param(
    [string]$TcAgentExe = (Join-Path $PSScriptRoot 'bin\publish\TcAgent.exe'),
    [string]$Solution = $null,        # TCAGENT_SOLUTION (part of the solution path) - only needed to pin one specific instance
    [string]$AllowTargets = $null,    # TCAGENT_ALLOW_TARGETS, empty = keep existing value or default "local"
    [string]$SolutionDir = $null,
    [string]$Search = $null,          # TCAGENT_SEARCH for tc_docs: user-defined, the service described in the settings (empty: the AI client searches itself)
    [ValidateSet('', 'skill', 'global', 'none')]
    [string]$GuideMode = '',          # empty = value from settings.json "guideMode", otherwise "skill"
    [switch]$AllowDowngrade,          # register an older TcAgent.exe than the one the clients use now
    [string]$RegisteredBy = ''        # e.g. "Visual Studio 2022 extension 0.56.0" (default: this script)
)
$ErrorActionPreference = 'Stop'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$utf8 = New-Object System.Text.UTF8Encoding $false
if (-not (Test-Path $TcAgentExe)) { throw "TcAgent.exe not found: $TcAgentExe (run build.ps1 first)" }
$TcAgentExe = (Resolve-Path $TcAgentExe).Path
$done = New-Object System.Collections.Generic.List[string]

# backup before a change: the very first backup of a file (its state before TcAgent) and the last 3 are kept
function Backup($path) {
    if (-not (Test-Path $path)) { return }
    Copy-Item $path "$path.bak-$stamp" -Force
    $all = @(Get-ChildItem -LiteralPath (Split-Path $path -Parent) -File -Filter ((Split-Path $path -Leaf) + '.bak-*') -ErrorAction SilentlyContinue |
             Where-Object { $_.Name -match '\.bak-\d{8}-\d{6}$' } | Sort-Object Name)
    if ($all.Count -gt 4) { $all[1..($all.Count - 4)] | Remove-Item -Force -ErrorAction SilentlyContinue }
}
function Save-Text($path, [string]$text) {
    $dir = Split-Path $path -Parent
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force -Path $dir | Out-Null }
    # unchanged content: neither a write nor a backup
    if ((Test-Path $path) -and [IO.File]::ReadAllText($path) -ceq $text) { return }
    Backup $path
    [IO.File]::WriteAllText($path, $text, $utf8)
}
function Read-Json($path) {
    if (Test-Path $path) {
        $raw = [IO.File]::ReadAllText($path)
        if ($raw.Trim().Length -gt 0) { return $raw | ConvertFrom-Json }
    }
    return New-Object PSObject
}
function Set-Prop($obj, $name, $value) { $obj | Add-Member -NotePropertyName $name -NotePropertyValue $value -Force }
function Save-Json($path, $obj) { Save-Text $path ($obj | ConvertTo-Json -Depth 30) }
function Has-Cmd($name) { return [bool](Get-Command $name -ErrorAction SilentlyContinue) }

# ------------------------------------------------------------------ Settings: %LOCALAPPDATA%\TcAgent\settings.json is the single source
# The settings of TcAgent (environment variables such as TCAGENT_ALLOW_TARGETS, TCAGENT_CONFIRM) live in settings.json;
# every client below is set up from there - no client's own configuration is the source. On the first run (no
# settings.json yet) they are taken over once from an existing client configuration.
$tcDir = Join-Path $env:LOCALAPPDATA 'TcAgent'
$settingsFile = Join-Path $tcDir 'settings.json'
$claudeConfigs = @()
$claudeConfigs += Get-ChildItem "$env:LOCALAPPDATA\Packages\Claude_*\LocalCache\Roaming\Claude\claude_desktop_config.json" -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName }
# newer Claude Desktop (MSIX) keeps its data outside the package folder
$claudeConfigs += Get-ChildItem "$env:LOCALAPPDATA\Claude-Data\Claude_*\claude_desktop_config.json" -ErrorAction SilentlyContinue | ForEach-Object { $_.FullName }
if (Test-Path "$env:APPDATA\Claude") { $claudeConfigs += "$env:APPDATA\Claude\claude_desktop_config.json" }
function Get-TcAgentEnv($j) {
    foreach ($s in @($j.mcpServers, $j.servers)) { if ($s -and $s.tcagent -and $s.tcagent.env) { return $s.tcagent.env } }
    return $null
}
$settings = Read-Json $settingsFile
$envVars = [ordered]@{}
if ($settings.env) {
    $settings.env.PSObject.Properties | ForEach-Object { $envVars[$_.Name] = [string]$_.Value }
}
else {
    $sources = @($claudeConfigs) + @((Join-Path $tcDir 'mcp-claude.json'), (Join-Path $env:USERPROFILE '.mcp.json'),
                                     (Join-Path $env:USERPROFILE '.copilot\mcp-config.json'), (Join-Path $env:USERPROFILE '.gemini\settings.json'))
    foreach ($c in $sources) {
        if (-not (Test-Path $c)) { continue }
        $e = Get-TcAgentEnv (Read-Json $c)
        if ($e) { $e.PSObject.Properties | ForEach-Object { if (-not $envVars.Contains($_.Name)) { $envVars[$_.Name] = [string]$_.Value } }; $done.Add("Settings taken over from: $c") }
    }
    # Do not carry over TCAGENT_SOLUTION: TcAgent finds the IDE itself (its own IDE in the chat, otherwise the only instance or a selection list).
    # An old fixed value would lead to the wrong target in other projects.
    if ($envVars.Contains('TCAGENT_SOLUTION')) { $envVars.Remove('TCAGENT_SOLUTION') }
}
if ($Solution) { $envVars['TCAGENT_SOLUTION'] = $Solution }
if ($AllowTargets) { $envVars['TCAGENT_ALLOW_TARGETS'] = $AllowTargets }
if ($Search) { $envVars['TCAGENT_SEARCH'] = $Search }
$envObj = New-Object PSObject
foreach ($k in $envVars.Keys) { Set-Prop $envObj $k $envVars[$k] }
# the TcAgent.exe all clients start: path and version (version from the folder app\<version>\, otherwise from the file)
$m = [regex]::Match($TcAgentExe, 'app[\\/]+([0-9][0-9.]*[0-9])[\\/]+TcAgent\.exe', 'IgnoreCase')
$serverVersion = if ($m.Success) { $m.Groups[1].Value } else { (Get-Item $TcAgentExe).VersionInfo.ProductVersion }
# never move the clients from a newer TcAgent to an older one (nothing has been written up to here)
# a source build registered up to 0.57.0 recorded the SDK default "1.0.0+<commit>": no version to compare (src\RegisteredVersion.cs)
function Get-Ver([string]$v) {
    if ($v -match '^1\.0\.0(\.0)?\+[0-9a-fA-F]{7,40}$') { return $null }
    $mm = [regex]::Match([string]$v, '^\d+(\.\d+){1,3}'); if ($mm.Success) { return [version]$mm.Value } return $null
}
$current = $settings.server
$curVer = if ($current) { Get-Ver $current.version } else { $null }
$newVer = Get-Ver $serverVersion
if (-not $AllowDowngrade -and $curVer -and $newVer -and $curVer -gt $newVer -and $current.exe -and (Test-Path ([string]$current.exe))) {
    $by = if ($current.registeredBy) { " (registered by $($current.registeredBy)$(if ($current.registeredAt) { ', ' + $current.registeredAt }))" } else { '' }
    Write-Host "Registration left unchanged: the clients use TcAgent $($current.version)$by, newer than $serverVersion ($TcAgentExe)."
    Write-Host "Nothing was changed. To register the older version anyway: setup-clients.ps1 -TcAgentExe <path> -AllowDowngrade"
    exit 0
}
if (-not $RegisteredBy) { $RegisteredBy = 'setup-clients.ps1' }
$server = New-Object PSObject; Set-Prop $server 'exe' $TcAgentExe; Set-Prop $server 'version' $serverVersion
# who registered it and when - unchanged when the same setup runs again (settings.json is then not rewritten)
$same = $current -and [string]$current.exe -eq $TcAgentExe -and [string]$current.version -eq $serverVersion -and [string]$current.registeredBy -eq $RegisteredBy -and $current.registeredAt
Set-Prop $server 'registeredBy' $RegisteredBy
Set-Prop $server 'registeredAt' $(if ($same) { [string]$current.registeredAt } else { Get-Date -Format 'yyyy-MM-dd HH:mm:ss' })
Set-Prop $settings 'env' $envObj
Set-Prop $settings 'server' $server
if (-not $GuideMode) { $GuideMode = if ($settings.guideMode -in @('skill', 'global', 'none')) { [string]$settings.guideMode } else { 'skill' } }
Set-Prop $settings 'guideMode' $GuideMode
Save-Json $settingsFile $settings
$done.Add("Settings: $settingsFile (single source for all clients)")
# user-only settings (SettingsSchema UserOnly) stay in settings.json but are not copied into the clients' configurations:
# TcAgent reads them only from settings.json / Windows, a copy would just show up as "set from outside" in the settings window
foreach ($k in @('TCAGENT_TCPKG_ALLOW_USER_WRITABLE')) { if ($envVars.Contains($k)) { $envVars.Remove($k) } }
$envObj = New-Object PSObject
foreach ($k in $envVars.Keys) { Set-Prop $envObj $k $envVars[$k] }
Write-Host "TcAgent: $TcAgentExe"
Write-Host ("Environment: " + (($envVars.GetEnumerator() | ForEach-Object { if ($_.Key -eq 'TCAGENT_SEARCH') { "$($_.Key)=$(($_.Value -split ':')[0]):***" } else { "$($_.Key)=$($_.Value)" } }) -join '; '))

# ------------------------------------------------------------------ Claude Desktop
foreach ($c in ($claudeConfigs | Select-Object -Unique)) {
    $j = Read-Json $c
    if (-not $j.mcpServers) { Set-Prop $j 'mcpServers' (New-Object PSObject) }
    $e = New-Object PSObject; Set-Prop $e 'command' $TcAgentExe; Set-Prop $e 'args' @(); Set-Prop $e 'env' $envObj
    Set-Prop $j.mcpServers 'tcagent' $e
    Save-Json $c $j
    $done.Add("Claude Desktop: $c")
}

# ------------------------------------------------------------------ Claude Code
if (Has-Cmd 'claude') {
    $envArgs = @(); foreach ($k in $envVars.Keys) { $envArgs += @('-e', "$k=$($envVars[$k])") }
    # With 'Stop', Windows PowerShell 5.1 turns stderr of native programs into a terminating error -> relax it locally here
    $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try {
        $null = & claude mcp remove tcagent -s user 2>&1   # "No MCP server named ..." is normal the first time
        $out = & claude mcp add tcagent -s user @envArgs -- $TcAgentExe 2>&1
        if ($LASTEXITCODE -eq 0) { $done.Add("Claude Code: claude mcp add tcagent (user scope)") }
        else { Write-Warning "Claude Code: 'claude mcp add' failed: $out" }
    } finally { $ErrorActionPreference = $eap }
}

# ------------------------------------------------------------------ GitHub Copilot in Visual Studio (17.14 and later, agent mode)
$vsMcp = Join-Path $env:USERPROFILE '.mcp.json'
$j = Read-Json $vsMcp
if (-not $j.servers) { Set-Prop $j 'servers' (New-Object PSObject) }
$e = New-Object PSObject; Set-Prop $e 'type' 'stdio'; Set-Prop $e 'command' $TcAgentExe; Set-Prop $e 'args' @(); Set-Prop $e 'env' $envObj
Set-Prop $j.servers 'tcagent' $e
# Claude Code reads the same file as project configuration when started in the user folder,
# and requires 'mcpServers'. Empty key = valid for Claude, VS ignores it.
if (-not $j.mcpServers) { Set-Prop $j 'mcpServers' (New-Object PSObject) }
Save-Json $vsMcp $j
$done.Add("Copilot in Visual Studio: $vsMcp (select agent mode in Copilot Chat and enable the tcagent tools)")

# ------------------------------------------------------------------ GitHub Copilot CLI
$copilotDir = Join-Path $env:USERPROFILE '.copilot'
$copilotEntry = New-Object PSObject
Set-Prop $copilotEntry 'type' 'local'; Set-Prop $copilotEntry 'command' $TcAgentExe; Set-Prop $copilotEntry 'args' @()
Set-Prop $copilotEntry 'env' $envObj; Set-Prop $copilotEntry 'tools' @('*')
if ((Has-Cmd 'copilot') -or (Test-Path $copilotDir)) {
    $f = Join-Path $copilotDir 'mcp-config.json'
    $j = Read-Json $f
    if (-not $j.mcpServers) { Set-Prop $j 'mcpServers' (New-Object PSObject) }
    Set-Prop $j.mcpServers 'tcagent' $copilotEntry
    Save-Json $f $j
    $done.Add("Copilot CLI: $f")
}

# ------------------------------------------------------------------ Gemini CLI
$geminiDir = Join-Path $env:USERPROFILE '.gemini'
if ((Has-Cmd 'gemini') -or (Test-Path $geminiDir)) {
    $f = Join-Path $geminiDir 'settings.json'
    $j = Read-Json $f
    if (-not $j.mcpServers) { Set-Prop $j 'mcpServers' (New-Object PSObject) }
    # trust=true: no confirmation per tcagent tool - the guardrails (whitelist, modes, audit) live in TcAgent itself
    $e = New-Object PSObject; Set-Prop $e 'command' $TcAgentExe; Set-Prop $e 'args' @(); Set-Prop $e 'env' $envObj; Set-Prop $e 'trust' $true
    Set-Prop $j.mcpServers 'tcagent' $e
    Save-Json $f $j
    $done.Add("Gemini CLI: $f")
}

# ------------------------------------------------------------------ OpenAI Codex CLI (ChatGPT)
$codexDir = Join-Path $env:USERPROFILE '.codex'
if ((Has-Cmd 'codex') -or (Test-Path $codexDir)) {
    $f = Join-Path $codexDir 'config.toml'
    $toml = if (Test-Path $f) { [IO.File]::ReadAllText($f) } else { '' }
    # remove existing tcagent sections (including the .env subsection)
    $toml = [regex]::Replace($toml, '(?ms)^\[mcp_servers\.tcagent(\.env)?\]\s*$.*?(?=^\[(?!mcp_servers\.tcagent)|\z)', '')
    $block = "`n[mcp_servers.tcagent]`ncommand = '$TcAgentExe'`nargs = []`n"
    if ($envVars.Count -gt 0) {
        $block += "`n[mcp_servers.tcagent.env]`n"
        foreach ($k in $envVars.Keys) { $block += "$k = '$($envVars[$k])'`n" }
    }
    Save-Text $f ($toml.TrimEnd() + "`n" + $block)
    $done.Add("Codex CLI (ChatGPT): $f")
}

# ------------------------------------------------------------------ Files for the chat window in TwinCAT
$m = New-Object PSObject; Set-Prop $m 'mcpServers' (New-Object PSObject)
$e = New-Object PSObject; Set-Prop $e 'command' $TcAgentExe; Set-Prop $e 'args' @(); Set-Prop $e 'env' $envObj
Set-Prop $m.mcpServers 'tcagent' $e
Save-Json (Join-Path $tcDir 'mcp-claude.json') $m
$m2 = New-Object PSObject; Set-Prop $m2 'mcpServers' (New-Object PSObject); Set-Prop $m2.mcpServers 'tcagent' $copilotEntry
Save-Json (Join-Path $tcDir 'mcp-copilot.json') $m2
$chatCfg = Join-Path $tcDir 'chat-backends.json'
if (-not (Test-Path $chatCfg)) {
    Save-Text $chatCfg @'
{
  "default": "claude",
  "showOnStartup": true,
  "sendContext": true,
  "historyChars": 6000,
  "backends": {
    "claude":  { "name": "Claude (Claude Code)",  "exe": "claude",  "args": "-p --input-format stream-json --output-format stream-json --verbose --strict-mcp-config --mcp-config {mcpClaude} --allowedTools mcp__tcagent WebSearch", "stdin": true, "format": "claude-stream" },
    "copilot": { "name": "GitHub Copilot (CLI)",  "exe": "copilot", "args": "--acp --no-ask-user --allow-tool tcagent", "format": "acp" },
    "gemini":  { "name": "Gemini (Gemini CLI)",   "exe": "gemini",  "args": "--allowed-mcp-server-names tcagent", "stdin": true },
    "codex":   { "name": "ChatGPT (Codex CLI)",   "exe": "codex",   "args": "exec --skip-git-repo-check -", "stdin": true },
    "opencode": { "name": "Local model", "exe": "opencode", "args": "acp", "format": "acp" }
  }
}
'@
    $done.Add("Chat window: $chatCfg (backends; paths/arguments can be adjusted here)")
}
else {
    # upgrade the old Claude default (without progress display) to the new one; custom changes are kept
    $t = [IO.File]::ReadAllText($chatCfg)
    $new = '"args": "-p --input-format stream-json --output-format stream-json --verbose --strict-mcp-config --mcp-config {mcpClaude} --allowedTools mcp__tcagent WebSearch", "stdin": true, "format": "claude-stream"'
    $olds = @('"args": "-p --input-format stream-json --output-format stream-json --verbose --strict-mcp-config --mcp-config {mcpClaude} --allowedTools mcp__tcagent", "stdin": true, "format": "claude-stream"', '"args": "-p --output-format stream-json --verbose --strict-mcp-config --mcp-config {mcpClaude} --allowedTools mcp__tcagent", "stdin": true, "format": "claude-stream"', '"args": "-p --allowedTools mcp__tcagent --mcp-config {mcpClaude}", "stdin": true')
    $hit = $olds | Where-Object { $t.Contains($_) } | Select-Object -First 1
    # the former one-shot Copilot default -> the Agent Client Protocol (persistent session, live tool calls, permission cards)
    # (also in the indented layout the chat window writes)
    $oldCopilot = '"args":\s*"-p \{prompt\} --allow-tool tcagent --additional-mcp-config @\{mcpCopilot\}",(\s*)"stdin":\s*false'
    $newCopilot = '"args": "--acp --no-ask-user --allow-tool tcagent",$1"format": "acp"'
    $changed = @()
    if ($hit) { $t = $t.Replace($hit, $new); $changed += 'Claude backend switched to a persistent session with live progress' }
    if ($t -match $oldCopilot) { $t = [regex]::Replace($t, $oldCopilot, $newCopilot); $changed += 'Copilot backend switched to the Agent Client Protocol (ACP)' }
    # OpenCode installed (a local model through Ollama or another OpenAI-compatible server, docs\OFFLINE.md): add it as a backend once
    if ((Has-Cmd 'opencode') -and $t -notmatch '"opencode"\s*:' -and $t -match '"backends"\s*:\s*\{') {
        $t = ([regex]'("backends"\s*:\s*\{)').Replace($t, '$1' + "`r`n    " + '"opencode": { "name": "Local model", "exe": "opencode", "args": "acp", "format": "acp" },', 1)
        $changed += 'backend "Local model" added'
    }
    if ($changed.Count -gt 0) {
        Save-Text $chatCfg $t
        $done.Add("Chat window: $chatCfg - " + ($changed -join '; '))
    }
    else { $done.Add("Chat window: $chatCfg left unchanged (already exists)") }
}

# ------------------------------------------------------------------ Agent guide (one source, four formats)
$guidePath = Join-Path $PSScriptRoot 'agents\TCAGENT_GUIDE.md'
if (Test-Path $guidePath) {
    $guide = [IO.File]::ReadAllText($guidePath)
    function Merge-Guide($path, [string]$content = $guide) {
        $blockText = "<!-- tcagent:begin (managed by setup-clients.ps1) -->`n$content`n<!-- tcagent:end -->"
        $old = if (Test-Path $path) { [IO.File]::ReadAllText($path) } else { '' }
        $new = if ($old -match '(?s)<!-- tcagent:begin.*?<!-- tcagent:end -->') {
            [regex]::Replace($old, '(?s)<!-- tcagent:begin.*?<!-- tcagent:end -->', [System.Text.RegularExpressions.MatchEvaluator]{ param($x) $blockText })
        } else { ($old.TrimEnd() + "`n`n" + $blockText).TrimStart() }
        # TrimEnd: otherwise every run adds a line break, rewrites the file and makes a new backup
        Save-Text $path ($new.TrimEnd() + "`n")
    }
    # the guide block in a file removed again (the rest of the file stays; a file that is then empty is deleted, after a backup)
    function Remove-Guide($path) {
        if (-not (Test-Path $path)) { return $false }
        $old = [IO.File]::ReadAllText($path)
        if ($old -notmatch '(?s)<!-- tcagent:begin.*?<!-- tcagent:end -->') { return $false }
        $rest = [regex]::Replace($old, '(?s)\s*<!-- tcagent:begin.*?<!-- tcagent:end -->[ \t]*', '').Trim()
        if ($rest.Length -eq 0) { Backup $path; Remove-Item -LiteralPath $path -Force }
        else { Save-Text $path ($rest + "`n") }
        return $true
    }
    # a guide skill TcAgent installed earlier removed (after a backup of its SKILL.md next to the folder)
    function Remove-GuideSkill($dir) {
        $f = Join-Path $dir 'SKILL.md'
        if (-not (Test-Path $f)) { return $false }
        if ([IO.File]::ReadAllText($f) -notmatch '(?m)^name:\s*twincat-tcagent\s*$') { return $false }
        Copy-Item $f "$dir.SKILL.md.bak-$stamp" -Force
        Remove-Item -LiteralPath $dir -Recurse -Force
        return $true
    }
    # the global instruction files of the agent CLIs (Copilot CLI, Gemini CLI, Codex) - loaded in every session of the CLI
    $globalFiles = @()
    if (Test-Path $geminiDir) { $globalFiles += (Join-Path $geminiDir 'GEMINI.md') }
    if (Test-Path $codexDir) { $globalFiles += (Join-Path $codexDir 'AGENTS.md') }
    if (Test-Path $copilotDir) { $globalFiles += (Join-Path $copilotDir 'copilot-instructions.md') }
    # the shared user skill folder of Copilot CLI, Gemini CLI and Codex (Agent Skills format)
    $agentsSkill = Join-Path $env:USERPROFILE '.agents\skills\twincat-tcagent'
    $claudeSkill = Join-Path $env:USERPROFILE '.claude\skills\twincat-tcagent'
    $skillSrc = Join-Path $PSScriptRoot 'SKILL.md'
    switch ($GuideMode) {
        'global' {
            foreach ($f in $globalFiles) { Merge-Guide $f; $done.Add("Guide: $f (global instructions, -GuideMode global)") }
            if (Remove-GuideSkill $agentsSkill) { $done.Add("Guide skill removed (now global): $agentsSkill") }
        }
        default {
            foreach ($f in $globalFiles) { if (Remove-Guide $f) { $done.Add("Guide removed from the global instructions (backup next to it): $f") } }
            if ($GuideMode -eq 'skill' -and $globalFiles.Count -gt 0 -and (Test-Path $skillSrc)) {
                # name and description from SKILL.md, the body is the client-neutral guide
                $front = [regex]::Match([IO.File]::ReadAllText($skillSrc), '(?s)^\uFEFF?---\r?\n.*?\r?\n---\r?\n').Value
                if ($front) {
                    Save-Text (Join-Path $agentsSkill 'SKILL.md') ($front.TrimStart([char]0xFEFF) + "`n" + $guide)
                    $done.Add("Guide: $agentsSkill\SKILL.md (skill for Copilot CLI, Gemini CLI, Codex)")
                }
                else { Write-Warning "SKILL.md has no front matter - guide skill for Copilot CLI, Gemini CLI, Codex not installed" }
            }
            if ($GuideMode -eq 'none') {
                if (Remove-GuideSkill $agentsSkill) { $done.Add("Guide skill removed (-GuideMode none): $agentsSkill") }
                if (Remove-GuideSkill $claudeSkill) { $done.Add("Guide skill removed (-GuideMode none): $claudeSkill") }
            }
        }
    }
    # the skills that apply everywhere (built-in, company, user) into the skill folders of the agent CLIs (Agent Skills format)
    $eap = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    try {
        $out = & $TcAgentExe skills mirror 2>&1
        if ($LASTEXITCODE -eq 0) { $out | Where-Object { "$_" -match '→' } | ForEach-Object { $done.Add("Skill: " + "$_".Trim()) } }
        else { Write-Warning "Skills not mirrored: $out" }
    } catch { Write-Warning "Skills not mirrored: $($_.Exception.Message)" } finally { $ErrorActionPreference = $eap }
    # Claude Code: the TcAgent guide as a user skill (loaded on demand, also in the chat window) - in modes skill and global
    if ($GuideMode -ne 'none' -and (Has-Cmd 'claude') -and (Test-Path $skillSrc)) {
        $skillDst = Join-Path $claudeSkill 'SKILL.md'
        Save-Text $skillDst ([IO.File]::ReadAllText($skillSrc))
        $done.Add("Guide: $skillDst (Claude Code skill)")
    }
    if ($SolutionDir) {
        if (-not (Test-Path $SolutionDir)) { throw "SolutionDir not found: $SolutionDir" }
        # AGENTS.md is the single source in the project (cross-tool standard, read by Codex, Copilot and others);
        # CLAUDE.md and GEMINI.md only import it, copilot-instructions.md points to it
        Merge-Guide (Join-Path $SolutionDir 'AGENTS.md'); $done.Add("Guide in project: $SolutionDir\AGENTS.md")
        $import = "The TcAgent guide and the project instructions are in AGENTS.md:`n`n@AGENTS.md"
        foreach ($p in @('CLAUDE.md', 'GEMINI.md')) { Merge-Guide (Join-Path $SolutionDir $p) $import; $done.Add("Guide in project: $SolutionDir\$p (imports AGENTS.md)") }
        Merge-Guide (Join-Path $SolutionDir '.github\copilot-instructions.md') "The TcAgent guide and the project instructions are in AGENTS.md in the root of this repository - follow it."
        $done.Add("Guide in project: $SolutionDir\.github\copilot-instructions.md (points to AGENTS.md)")
    }
}
else { Write-Host "Note: $guidePath is missing - guides not distributed" -ForegroundColor Yellow }

Write-Host ""
Write-Host "Set up:" -ForegroundColor Green
$done | ForEach-Object { Write-Host "  - $_" }
Write-Host ""
Write-Host "CLIs that were not found are skipped. Then restart the clients (quit desktop apps completely, reload VS)."
