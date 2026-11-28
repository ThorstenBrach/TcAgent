<#
.SYNOPSIS
    Lists the issues a release resolves and tells every ticket which commits and which version contain its fix.

.DESCRIPTION
    Reads the commits between two tags, collects their ticket references (#123, owner/repo#123,
    Fixes #123 ...) and
      * writes a markdown section "Resolved issues" with the public issues of this repository
        (stdout, and -NotesFile),
      * with -Apply: appends that section to the body of the existing GitHub release (the body is kept),
        and posts one comment per ticket - public and private - naming the commits and the version.
        A ticket that already has a comment for this version is skipped, so the script can run again.

    Without -Apply nothing is changed (dry run). Titles of private tickets are never printed or written.

    References are classified per commit:
      #N and <PublicRepo>#N   public issue (a bare #N that also appears as <PrivateRepo>#N in the same
                              commit counts as that private ticket; a bare #N that is no issue here is
                              skipped with a warning)
      <PrivateRepo>#N         private ticket (the tracker is never named in this repository: pass it with
                              -PrivateRepo or the environment variable TCAGENT_PRIVATE_TRACKER)
      any other owner/repo#N  ignored with a warning

    Needs git and the GitHub CLI (gh, logged in). Windows PowerShell 5.1 or PowerShell 7.

.EXAMPLE
    .\tools\release-tickets.ps1 -Version 0.57.0
    Dry run for tag v0.57.0 (or HEAD if the tag does not exist yet) since the previous tag.

.EXAMPLE
    .\tools\release-tickets.ps1 -Version 0.57.0 -PrivateRepo owner/tracker -NotesFile bin\resolved-0.57.0.md -Apply
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Tag,
    [string]$FromTag,
    [string]$PublicRepo,
    [string]$PrivateRepo = $env:TCAGENT_PRIVATE_TRACKER,
    [string]$NotesFile,
    [switch]$Apply,
    [switch]$DryRun
)

$ErrorActionPreference = 'Stop'
if ($Apply -and $DryRun) { throw 'Use either -Apply or -DryRun, not both.' }
$doApply = [bool]$Apply

function Invoke-Native {
    # Runs a native command and returns its output lines; throws on a non-zero exit code unless -AllowFail.
    param([string]$Exe, [string[]]$Arguments, [switch]$AllowFail)
    # Windows PowerShell 5.1 turns stderr of a native command into a terminating error under 'Stop'.
    $eap = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $out = & $Exe @Arguments 2>$null } finally { $ErrorActionPreference = $eap }
    if ($LASTEXITCODE -ne 0) {
        if ($AllowFail) { return $null }
        throw "$Exe $($Arguments -join ' ') failed (exit $LASTEXITCODE)."
    }
    return $out
}

function Write-Utf8File([string]$Path, [string]$Text) {
    [IO.File]::WriteAllText($Path, $Text, (New-Object Text.UTF8Encoding($false)))
}

$oldEncoding = [Console]::OutputEncoding
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
try {
    if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw 'The GitHub CLI (gh) is needed: https://cli.github.com' }

    # --- range -------------------------------------------------------------------------------------------
    if (-not $Tag) { $Tag = "v$Version" }
    $tagExists = $null -ne (Invoke-Native git @('rev-parse', '-q', '--verify', "refs/tags/$Tag") -AllowFail)
    if ($tagExists) {
        $end = $Tag
        if (-not $FromTag) { $FromTag = (Invoke-Native git @('describe', '--tags', '--abbrev=0', "$Tag^")) | Select-Object -First 1 }
    } else {
        $end = 'HEAD'
        Write-Warning "Tag $Tag does not exist yet - using HEAD."
        if (-not $FromTag) { $FromTag = (Invoke-Native git @('describe', '--tags', '--abbrev=0', 'HEAD')) | Select-Object -First 1 }
    }
    if (-not $PublicRepo) { $PublicRepo = (Invoke-Native gh @('repo', 'view', '--json', 'nameWithOwner', '-q', '.nameWithOwner')) | Select-Object -First 1 }
    if (-not $PrivateRepo) { Write-Warning 'No private tracker given (-PrivateRepo or TCAGENT_PRIVATE_TRACKER): references to other repositories are ignored.' }
    $mode = 'dry run, nothing is changed (use -Apply)'
    if ($doApply) { $mode = 'APPLY' }
    Write-Host "Release ${Version}: commits $FromTag..$end, public $PublicRepo - $mode"

    # --- commits and references --------------------------------------------------------------------------
    $raw = (Invoke-Native git @('log', '--format=%H%x1f%h%x1f%s%x1f%B%x1e', "$FromTag..$end")) -join "`n"
    $refRe = '(?<![A-Za-z0-9_./-])(?:(?<repo>[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+))?#(?<num>\d+)\b'
    $closeRe = '(?i)\b(close[sd]?|fix(e[sd])?|resolve[sd]?)\s*:?\s*$'
    $tickets = [ordered]@{}
    $commitCount = 0
    foreach ($record in ($raw -split [char]0x1e)) {
        $record = $record.Trim("`r", "`n")
        if (-not $record) { continue }
        $f = $record -split [char]0x1f, 4
        if ($f.Count -lt 4) { continue }
        $commitCount++
        $short = $f[1]; $subject = $f[2]; $body = $f[3]
        $found = [regex]::Matches($body, $refRe)
        $privateNums = @($found | Where-Object { $PrivateRepo -and $_.Groups['repo'].Value -ieq $PrivateRepo } | ForEach-Object { $_.Groups['num'].Value })
        foreach ($m in $found) {
            $repo = $m.Groups['repo'].Value
            $num = [int]$m.Groups['num'].Value
            if (-not $repo) {
                if ($privateNums -contains "$num") { $repo = $PrivateRepo; $kind = 'private' } else { $repo = $PublicRepo; $kind = 'public' }
            } elseif ($repo -ieq $PublicRepo) { $repo = $PublicRepo; $kind = 'public' }
            elseif ($PrivateRepo -and $repo -ieq $PrivateRepo) { $repo = $PrivateRepo; $kind = 'private' }
            else { Write-Warning "$short references $repo#$num - not this repository or the private tracker, ignored."; continue }
            $key = "$repo#$num"
            if (-not $tickets.Contains($key)) {
                $tickets[$key] = [pscustomobject]@{ Repo = $repo; Number = $num; Kind = $kind; Commits = New-Object System.Collections.ArrayList; Closing = $false; Title = ''; State = ''; Valid = $true }
            }
            $t = $tickets[$key]
            if (-not ($t.Commits | Where-Object { $_.Short -eq $short })) { [void]$t.Commits.Add([pscustomobject]@{ Short = $short; Subject = $subject }) }
            if ($body.Substring(0, $m.Index) -match $closeRe) { $t.Closing = $true }
        }
    }
    Write-Host "$commitCount commit(s), $($tickets.Count) ticket reference(s)."

    # --- look the tickets up -----------------------------------------------------------------------------
    foreach ($t in $tickets.Values) {
        $json = Invoke-Native gh @('api', "repos/$($t.Repo)/issues/$($t.Number)") -AllowFail
        if (-not $json) {
            if ($t.Kind -eq 'public') { Write-Warning "#$($t.Number) is no issue of $PublicRepo (a private number written without its repository?) - skipped." }
            else { Write-Warning "$($t.Repo)#$($t.Number) not found - skipped." }
            $t.Valid = $false; continue
        }
        $issue = ($json -join "`n") | ConvertFrom-Json
        if ($issue.pull_request) { Write-Host "#$($t.Number) is a pull request - not listed."; $t.Valid = $false; continue }
        $t.State = $issue.state
        if ($t.Kind -eq 'public') { $t.Title = $issue.title }
    }

    # --- release notes section (public issues only) ------------------------------------------------------
    $public = @($tickets.Values | Where-Object { $_.Valid -and $_.Kind -eq 'public' } | Sort-Object Number)
    $resolved = @($public | Where-Object { $_.Closing -or $_.State -eq 'closed' })
    $worked = @($public | Where-Object { -not ($_.Closing -or $_.State -eq 'closed') })
    $sb = New-Object Text.StringBuilder
    [void]$sb.AppendLine('## Resolved issues').AppendLine()
    if ($resolved.Count -eq 0) { [void]$sb.AppendLine('No public issues resolved in this release.') }
    foreach ($t in $resolved) { [void]$sb.AppendLine("- #$($t.Number) $($t.Title)") }
    if ($worked.Count -gt 0) {
        [void]$sb.AppendLine().AppendLine('Also worked on (still open):').AppendLine()
        foreach ($t in $worked) { [void]$sb.AppendLine("- #$($t.Number) $($t.Title)") }
    }
    $section = $sb.ToString().TrimEnd() + "`n"
    Write-Host ''
    Write-Host $section
    if ($NotesFile) { Write-Utf8File $NotesFile $section; Write-Host "Written to $NotesFile" }

    $private = @($tickets.Values | Where-Object { $_.Valid -and $_.Kind -eq 'private' } | Sort-Object Number)
    if ($private.Count -gt 0) {
        # Numbers and states only - private titles stay out of any output.
        Write-Host ("Private tickets: " + (($private | ForEach-Object { "#$($_.Number) ($($_.State))" }) -join ', '))
    }

    # --- release body --------------------------------------------------------------------------------------
    $tmp = [IO.Path]::GetTempFileName()
    try {
        $releaseBody = Invoke-Native gh @('release', 'view', $Tag, '-R', $PublicRepo, '--json', 'body', '-q', '.body') -AllowFail
        if ($null -eq $releaseBody) {
            Write-Host "No GitHub release $Tag yet - create it, then run again to add the section."
        } else {
            $releaseBody = ($releaseBody -join "`n").TrimEnd()
            if ($releaseBody -match '(?m)^## Resolved issues\s*$') {
                Write-Host "Release $Tag already has a 'Resolved issues' section - left as it is."
            } elseif ($doApply) {
                Write-Utf8File $tmp ($releaseBody + "`n`n" + $section)
                Invoke-Native gh @('release', 'edit', $Tag, '-R', $PublicRepo, '--notes-file', $tmp) | Out-Null
                Write-Host "Release ${Tag}: section appended."
            } else {
                Write-Host "Would append the section to release $Tag."
            }
        }

        # --- ticket comments -------------------------------------------------------------------------------
        $marker = "Included in TcAgent $Version."
        foreach ($t in @($public + $private)) {
            $verb = 'Referenced in'
            if ($t.Closing -or $t.State -eq 'closed') { $verb = 'Resolved in' }
            $lines = @("${verb}:")
            foreach ($c in $t.Commits) {
                # In the private tracker a bare hash does not link to the public repository.
                $hash = $c.Short
                if ($t.Kind -eq 'private') { $hash = "$PublicRepo@$($c.Short)" }
                $lines += "- $hash $($c.Subject)"
            }
            $lines += '', $marker
            $label = "$($t.Repo)#$($t.Number)"
            if ($t.Kind -eq 'public') { $label = "#$($t.Number)" } else { $label = "private #$($t.Number)" }
            $existing = (Invoke-Native gh @('api', '--paginate', "repos/$($t.Repo)/issues/$($t.Number)/comments", '--jq', '.[].body') -AllowFail) -join "`n"
            if ($existing.Contains($marker)) { Write-Host "$label already has a comment for $Version - skipped."; continue }
            if ($doApply) {
                Write-Utf8File $tmp (($lines -join "`n") + "`n")
                Invoke-Native gh @('issue', 'comment', "$($t.Number)", '-R', $t.Repo, '--body-file', $tmp) | Out-Null
                Write-Host "$label commented ($($t.Commits.Count) commit(s))."
            } else {
                Write-Host "Would comment $label`: $verb $(($t.Commits | ForEach-Object { $_.Short }) -join ', ') - $marker"
            }
        }
    } finally {
        Remove-Item $tmp -ErrorAction SilentlyContinue
    }
} finally {
    [Console]::OutputEncoding = $oldEncoding
}
