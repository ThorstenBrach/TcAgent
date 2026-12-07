<#
.SYNOPSIS
    Release guard: every shipped audio file needs a documented source and licence.

.DESCRIPTION
    Checks the sound pack (default vsbridge\sounds) against its licence file SOUNDS-LICENSE.md:
      * every audio file (.wav, .mp3, .ogg, .flac, .m4a) must match a row of the table "| Files | Source | Licence |"
        - the first cell holds one or more patterns in backticks, relative to the sound folder, e.g. `de/*.wav`;
        - glob rules: `*` and `?` stay inside one folder, `**` spans folders. So `de/*.wav` covers only the top-level
          German files; the voice characters need their own row, e.g. `de/*/*.wav` or `de/funny/*.wav` (each character
          may come from a different source and licence). The first matching row counts;
      * no row and no line of the licence file may still contain the placeholder "TO FILL IN".

    Without -Release a problem is only printed as a yellow warning (developer builds keep working).
    With -Release it is an error: the script throws, so build-vsix.ps1 -Release and tools\publish-marketplace.ps1 stop.
    The release must not ship audio whose licence is unknown - e.g. voice files made with a TTS plan that does not
    allow commercial use (release blocker, internal ticket #532).

.EXAMPLE
    .\tools\check-audio-licences.ps1                 # warning only
.EXAMPLE
    .\tools\check-audio-licences.ps1 -Release        # fails while a licence is missing or "TO FILL IN"
#>
param(
    [string]$Folder = (Join-Path (Split-Path $PSScriptRoot -Parent) 'vsbridge\sounds'),
    [switch]$Release
)
$ErrorActionPreference = 'Stop'
if (Test-Path $Folder) { $Folder = (Resolve-Path $Folder).Path }
$placeholder = 'TO FILL IN'
$licence = Join-Path $Folder 'SOUNDS-LICENSE.md'
$audio = @(Get-ChildItem $Folder -Recurse -File -ErrorAction SilentlyContinue |
           Where-Object { $_.Extension -in '.wav', '.mp3', '.ogg', '.flac', '.m4a' })
$problems = New-Object System.Collections.Generic.List[string]

# a pattern of the licence file as a regex: * and ? within one folder, ** across folders, case ignored
function ConvertTo-GlobRegex([string]$pattern) {
    $rx = ''
    for ($i = 0; $i -lt $pattern.Length; $i++) {
        $ch = $pattern[$i]
        if ($ch -eq '*' -and $i + 1 -lt $pattern.Length -and $pattern[$i + 1] -eq '*') {
            $i++
            if ($i + 1 -lt $pattern.Length -and $pattern[$i + 1] -eq '/') { $i++; $rx += '(?:.*/)?' } else { $rx += '.*' }
        }
        elseif ($ch -eq '*') { $rx += '[^/]*' }
        elseif ($ch -eq '?') { $rx += '[^/]' }
        else { $rx += [regex]::Escape([string]$ch) }
    }
    return '^' + $rx + '$'
}

if ($audio.Count -gt 0 -and -not (Test-Path $licence)) {
    $problems.Add("$licence is missing - $($audio.Count) audio file(s) without documented source and licence")
} elseif (Test-Path $licence) {
    $lines = @(Get-Content $licence -Encoding UTF8)
    # table rows: | `pattern` `pattern` | source | licence |
    $rows = foreach ($line in $lines) {
        if ($line -notmatch '^\s*\|(?<files>[^|]*)\|') { continue }
        $patterns = @([regex]::Matches($Matches.files, '`([^`]+)`') | ForEach-Object { ConvertTo-GlobRegex $_.Groups[1].Value.Replace('\', '/') })
        if ($patterns.Count) { [pscustomobject]@{ Patterns = $patterns; Line = $line } }
    }
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match [regex]::Escape($placeholder)) {
            $problems.Add("${licence}:$($i + 1) still contains '$placeholder': $($lines[$i].Trim())")
        }
    }
    foreach ($f in $audio) {
        $rel = $f.FullName.Substring($Folder.TrimEnd('\', '/').Length + 1).Replace('\', '/')
        $row = $rows | Where-Object { $_.Patterns | Where-Object { $rel -match $_ } } | Select-Object -First 1
        if (-not $row) { $problems.Add("$rel has no row in $licence (source and licence undocumented)") }
    }
}

if ($problems.Count -eq 0) {
    Write-Host "Audio licences: OK ($($audio.Count) file(s), $licence)"
    return
}
$text = "Shipped audio without a documented licence (internal ticket #532: no audio from a non-commercial TTS plan may ship):`n  " +
        ($problems -join "`n  ") +
        "`nFill in source, voice, plan/licence and date in $licence, or remove the files before the release."
if ($Release) { throw "RELEASE BLOCKED. $text" }
Write-Host "WARNING (development build only - a release build fails): $text" -ForegroundColor Yellow
