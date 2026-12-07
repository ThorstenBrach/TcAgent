# Builds TcAgent (MCP server for TwinCAT). Requirements: .NET 8 SDK, TwinCAT 3.1 (4024/4026), internet access for NuGet.
param([switch]$InteropOnly)   # only generate the interop (for build-vsix.ps1)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
Set-Location $here

# 1) Generate the interop assembly for the Automation Interface from the TwinCAT type library
$interop = Join-Path $here 'lib\Interop.TCatSysManagerLib.dll'
if (-not (Test-Path $interop)) {
    $tlbDir = 'C:\Program Files (x86)\Beckhoff\TwinCAT\3.1\Components\Base\TypeLib'
    $tlb = Get-ChildItem $tlbDir -Recurse -Filter TCatSysManager.tlb | Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1
    if (-not $tlb) { throw "TCatSysManager.tlb not found under $tlbDir" }
    $tlbimp = Get-ChildItem 'C:\Program Files (x86)\Microsoft SDKs\Windows' -Recurse -Filter TlbImp.exe -ErrorAction SilentlyContinue |
              Where-Object { $_.FullName -notmatch 'x64' } | Sort-Object FullName -Descending | Select-Object -First 1
    if (-not $tlbimp) { throw "TlbImp.exe not found (install the Windows SDK / .NET Framework 4.8 Developer Pack via the VS Installer)" }
    New-Item -ItemType Directory -Force -Path (Split-Path $interop) | Out-Null
    Write-Host "TlbImp: $($tlbimp.FullName)`nTLB:    $($tlb.FullName)"
    & $tlbimp.FullName $tlb.FullName /out:$interop /namespace:TCatSysManagerLib /nologo /silent
    if ($LASTEXITCODE -ne 0) { throw "TlbImp failed" }
}

if ($InteropOnly) { return }
# shipped audio without a documented licence: only a warning here, build-vsix.ps1 -Release fails on it
& "$here\tools\check-audio-licences.ps1"

# 2) Build into a fresh folder, then copy into bin\publish. AI clients registered to bin\publish\TcAgent.exe (Claude, the
#    TcAgent Chat ...) keep its files open while they run, so a publish straight into the folder failed and left the old
#    program in place. A file in use is renamed (*.old-<time>, Windows allows that for a running program) and the new one
#    copied next to it: running clients keep the old version, every client started afterwards gets the new one.
$dest = Join-Path $here 'bin\publish'
$stage = Join-Path $here 'bin\publish-stage'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
dotnet publish "$here\TcAgent.csproj" -c Release -r win-x64 --self-contained false -o $stage 2>&1 | Tee-Object -FilePath "$here\build.log"
if ($LASTEXITCODE -ne 0) { throw "Build failed - see build.log" }
New-Item -ItemType Directory -Force -Path $dest | Out-Null
Get-ChildItem $dest -Recurse -File -Filter '*.old-*' -ErrorAction SilentlyContinue | ForEach-Object { Remove-Item $_.FullName -Force -ErrorAction SilentlyContinue }
$stamp = Get-Date -Format 'yyyyMMddHHmmss'
$inUse = 0
foreach ($file in Get-ChildItem $stage -Recurse -File) {
    $target = Join-Path $dest $file.FullName.Substring($stage.Length + 1)
    New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
    try { Copy-Item -LiteralPath $file.FullName -Destination $target -Force -ErrorAction Stop }
    catch {
        Rename-Item -LiteralPath $target -NewName ((Split-Path $target -Leaf) + ".old-$stamp") -ErrorAction Stop
        Copy-Item -LiteralPath $file.FullName -Destination $target -Force -ErrorAction Stop
        $inUse++
    }
}
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
Write-Host "OK: $dest\TcAgent.exe" -ForegroundColor Green
if ($inUse -gt 0) {
    Write-Host "$inUse file(s) were in use by running AI clients and were set aside (*.old-$stamp). Restart the AI clients" -ForegroundColor Yellow
    Write-Host "(Claude Desktop: tray icon > Quit; Claude Code / CLIs; TcAgent Chat: restart Visual Studio) to get the new version." -ForegroundColor Yellow
}
