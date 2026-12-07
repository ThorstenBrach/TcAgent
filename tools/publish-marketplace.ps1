<#
.SYNOPSIS
    Optional release step: uploads TcAgent-<version>.vsix to the Visual Studio Marketplace with VsixPublisher.exe.

.DESCRIPTION
    Uses marketplace\publishManifest.json and marketplace\overview.md. The personal access token (PAT) is read only
    from the environment variable named by -TokenVariable (default VS_MARKETPLACE_PAT); it is never written to a file
    or to the console. Without -Publish the script only checks that everything is in place (dry run).

    The FIRST upload of the extension is done once in the web UI (https://marketplace.visualstudio.com/manage),
    later versions can use this script. The PAT needs the scope "Marketplace > Manage" and the organization
    "All accessible organizations".

.EXAMPLE
    .\tools\publish-marketplace.ps1 -Version 0.58.0              # dry run: checks VSIX, manifests, VsixPublisher.exe
.EXAMPLE
    $env:VS_MARKETPLACE_PAT = Read-Host -MaskInput 'PAT'           # PowerShell 7; in 5.1 use -AsSecureString
    .\tools\publish-marketplace.ps1 -Version 0.58.0 -Publish
    Remove-Item Env:\VS_MARKETPLACE_PAT
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [switch]$Publish,
    [string]$TokenVariable = 'VS_MARKETPLACE_PAT',
    [string]$IgnoreWarnings = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
# release guard: no shipped audio without a documented licence (fails also in the dry run)
& (Join-Path $PSScriptRoot 'check-audio-licences.ps1') -Release

$vsix = Join-Path $root "bin\TcAgent-$Version.vsix"
$manifest = Join-Path $root 'marketplace\publishManifest.json'
foreach ($f in $vsix, $manifest, (Join-Path $root 'marketplace\overview.md')) {
    if (-not (Test-Path $f)) { throw "Missing: $f (build the package with build-vsix.ps1 first)" }
}

# the version inside the package must be the one asked for - never upload an older build by mistake
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [IO.Compression.ZipFile]::OpenRead($vsix)
try {
    $entry = $zip.GetEntry('extension.vsixmanifest')
    $reader = New-Object IO.StreamReader($entry.Open())
    $xml = [xml]$reader.ReadToEnd(); $reader.Close()
} finally { $zip.Dispose() }
$identity = $xml.PackageManifest.Metadata.Identity
if ($identity.Version -ne $Version) { throw "The VSIX contains version $($identity.Version), not $Version" }
$publisher = (Get-Content $manifest -Raw | ConvertFrom-Json).publisher
Write-Host "VSIX:      $vsix ($([math]::Round((Get-Item $vsix).Length / 1MB, 1)) MB)"
Write-Host "Identity:  $($identity.Id) $($identity.Version), author '$($identity.Publisher)'"
Write-Host "Publisher: $publisher (Marketplace)"

# VsixPublisher.exe comes with the workload "Visual Studio extension development" (VSSDK) or the NuGet package
# Microsoft.VSSDK.BuildTools that build-vsix.ps1 restores
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$candidates = @()
if (Test-Path $vswhere) {
    $candidates += & $vswhere -all -prerelease -property installationPath |
        ForEach-Object { Join-Path $_ 'VSSDK\VisualStudioIntegration\Tools\Bin\VsixPublisher.exe' }
}
$nugetRoot = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $env:USERPROFILE '.nuget\packages' }
$candidates += Get-ChildItem (Join-Path $nugetRoot 'microsoft.vssdk.buildtools') -Recurse -Filter VsixPublisher.exe -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | ForEach-Object FullName
$publisherExe = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
if (-not $publisherExe) { throw "VsixPublisher.exe not found (Visual Studio Installer: workload 'Visual Studio extension development')" }
Write-Host "Tool:      $publisherExe"

if (-not $Publish) {
    Write-Host ""
    Write-Host "Dry run OK. Upload with -Publish (PAT in `$env:$TokenVariable)." -ForegroundColor Green
    return
}

$pat = [Environment]::GetEnvironmentVariable($TokenVariable)
if (-not $pat) { throw "Environment variable $TokenVariable is empty - set the PAT there for this session only" }
$arguments = @('publish', '-payload', $vsix, '-publishManifest', $manifest, '-personalAccessToken', $pat)
if ($IgnoreWarnings) { $arguments += @('-ignoreWarnings', $IgnoreWarnings) }
& $publisherExe @arguments
if ($LASTEXITCODE -ne 0) { throw "VsixPublisher failed (exit code $LASTEXITCODE)" }
Write-Host "Uploaded TcAgent $Version to the Visual Studio Marketplace (publisher $publisher)." -ForegroundColor Green
