# Builds TcAgentBridge.dll for Visual Studio 2022 with the Roslyn compiler from the VS installation (normal user).
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$fw   = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -version '[17.0,18.0)' -latest -property installationPath
if (-not $vs) { throw "Visual Studio 2022 not found" }
$csc = Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe'
if (-not (Test-Path $csc)) { throw "Roslyn compiler not found: $csc" }
Write-Host "VS 2022: $vs"

# Index: assembly name -> path (VS assemblies first, then the framework)
$index = @{}
$roots = @("$vs\Common7\IDE\PublicAssemblies", "$vs\Common7\IDE\PrivateAssemblies", "$vs\Common7\IDE",
           "$vs\Common7\IDE\CommonExtensions\Microsoft", $fw, "$fw\WPF")
foreach ($r in $roots) {
    if (-not (Test-Path $r)) { continue }
    $recurse = $r -like '*CommonExtensions*'
    Get-ChildItem $r -Filter *.dll -Recurse:$recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.Name -notlike '*.resources.dll' } | ForEach-Object {
            $n = [IO.Path]::GetFileNameWithoutExtension($_.Name)
            if (-not $index.ContainsKey($n)) { $index[$n] = $_.FullName }
            else {
                # present more than once (e.g. Microsoft.VisualStudio.Threading 15.8 and 17.x): take the highest assembly version
                try {
                    $vNew = [Reflection.AssemblyName]::GetAssemblyName($_.FullName).Version
                    $vOld = [Reflection.AssemblyName]::GetAssemblyName($index[$n]).Version
                    if ($vNew -gt $vOld) { $index[$n] = $_.FullName }
                } catch { }
            }
        }
}
Write-Host "Index: $($index.Count) Assemblies"

$refs = New-Object System.Collections.Generic.List[string]
foreach ($n in 'Microsoft.VisualStudio.Shell.15.0', 'Microsoft.VisualStudio.Shell.Framework', 'Microsoft.VisualStudio.Interop',
               'Microsoft.VisualStudio.Shell.Interop', 'Microsoft.VisualStudio.OLE.Interop', 'Microsoft.VisualStudio.Threading',
               'Microsoft.VisualStudio.Validation', 'Microsoft.VisualStudio.Imaging', 'Microsoft.VisualStudio.ImageCatalog',
               'Microsoft.VisualStudio.Imaging.Interop.14.0.DesignTime', 'System.Xml', 'PresentationFramework', 'PresentationCore', 'WindowsBase', 'System.Xaml',
               'System.Web.Extensions', 'System.Windows.Forms', 'System.Drawing', 'System.Core',
               'System.IO.Compression', 'System.IO.Compression.FileSystem', 'System') {
    if ($index.ContainsKey($n)) { $refs.Add($index[$n]) } else { Write-Host "  (not found: $n)" -ForegroundColor Yellow }
}

# Windows speech recognition (WindowsDictation.cs): the WinRT metadata of the NuGet package Microsoft.Windows.SDK.Contracts
# (restored by build-vsix.ps1) and the framework's WinRT bridge
$contracts = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.contracts" -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
if ($contracts) {
    Get-ChildItem (Join-Path $contracts.FullName 'ref\netstandard2.0') -Filter *.winmd | ForEach-Object { $refs.Add($_.FullName) }
    foreach ($f in "$fw\System.Runtime.WindowsRuntime.dll", "$fw\System.Runtime.InteropServices.WindowsRuntime.dll", "$fw\System.Runtime.dll") { if (Test-Path $f) { $refs.Add($f) } }
} else { Write-Host "Microsoft.Windows.SDK.Contracts not in the NuGet cache - run build-vsix.ps1 once" -ForegroundColor Yellow }

$out = Join-Path $here 'bin'
New-Item -ItemType Directory -Force -Path $out | Out-Null
# menu commands (View > Other Windows > TcAgent Chat / TcUnit Tests): TcAgentBridge.vsct -> .cto with VSCT.exe of the
# VS SDK build tools (NuGet cache, restored by build-vsix.ps1), as resource Menus.ctmenu in VSPackage.resources like the VS SDK build
$menuRes = @()
$vsct = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.vssdk.buildtools" -Recurse -Filter VSCT.exe -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
$cto = Join-Path $out 'TcAgentBridge.cto'; $resFile = Join-Path $out 'VSPackage.resources'
if ($vsct) {
    & $vsct.FullName "$here\TcAgentBridge.vsct" $cto "-I$(Join-Path $vsct.Directory.Parent.FullName 'inc')" | Out-Null
    if ($LASTEXITCODE -eq 0) {
        $w = New-Object System.Resources.ResourceWriter($resFile)
        $w.AddResource('Menus.ctmenu', [IO.File]::ReadAllBytes($cto)); $w.Generate(); $w.Close()
        $menuRes = @("/resource:$resFile,VSPackage.resources")
    } else { Write-Host "VSCT failed - no menu entries (the TcUnit window opens from the chat's Tests button)" -ForegroundColor Yellow }
} else { Write-Host "VSCT.exe not found (NuGet package Microsoft.VSSDK.BuildTools - run build-vsix.ps1 once) - no menu entries" -ForegroundColor Yellow }
# the TcAgent figure as WPF resources of the dll (TcAgentBridge.g.resources, pack URI /TcAgentBridge;component/...) for
# TcAgentBridge.imagemanifest - the csproj does the same with <Resource>
$gRes = Join-Path $out 'TcAgentBridge.g.resources'
$gw = New-Object System.Resources.ResourceWriter($gRes)
foreach ($p in 'TcAgentFigure.16.png', 'TcAgentFigure.32.png') { $gw.AddResource($p.ToLowerInvariant(), [IO.Stream](New-Object IO.MemoryStream(, [IO.File]::ReadAllBytes("$here\$p")))) }
$gw.Generate(); $gw.Close()
$menuRes += "/resource:$gRes,TcAgentBridge.g.resources"
for ($i = 1; $i -le 25; $i++) {
    $args_ = @('/nologo', '/target:library', '/optimize+', '/langversion:latest', '/nowarn:1701,1702,CS1998', "/out:$out\TcAgentBridge.dll") + $menuRes +
             @("/resource:$here\..\docs\img\logo.png,TcAgent.logo.png") +     # the logo of About (ChatUpdates.cs)
             ($refs | ForEach-Object { "/r:$_" }) + (Get-ChildItem "$here\*.cs" | ForEach-Object { $_.FullName }) +
         "$here\..\src\ChatHistory.cs" + "$here\..\src\OilProtocol.cs" + "$here\..\src\KnowledgeLanguage.cs" + "$here\..\src\RegisteredVersion.cs" + "$here\..\src\TcUnitEvents.cs" + "$here\..\src\ModuleSearch.cs" + "$here\..\src\KnowledgeIconCatalog.cs" + "$here\..\src\TreePaths.cs"     # shared with the TcAgent server (also linked in TcAgentBridge.csproj)
    $output = & $csc @args_ 2>&1 | Out-String
    if ($LASTEXITCODE -eq 0) { Write-Host $output; break }
    $missing = [regex]::Matches($output, 'CS0012[^\r\n]*?["''„“]([A-Za-z0-9_.]+), Version=') | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique
    $added = 0
    foreach ($m in $missing) {
        if ($index.ContainsKey($m) -and -not $refs.Contains($index[$m])) { $refs.Add($index[$m]); $added++; Write-Host "  + reference $m" }
        elseif (-not $index.ContainsKey($m)) { Write-Host "  ! not in index: $m" -ForegroundColor Yellow }
    }
    if ($added -eq 0) { Write-Host $output -ForegroundColor Red; throw "Build failed" }
}
if (-not (Test-Path "$out\TcAgentBridge.dll")) { throw "Build failed" }
Remove-Item $cto, $resFile, $gRes -ErrorAction SilentlyContinue
Copy-Item "$here\TcAgentBridge.pkgdef", "$here\extension.vsixmanifest" $out -Force
Copy-Item "$here\TcAgentBridge.imagemanifest" $out -Force     # the TcAgent figure (menu, chat tab); its PNGs are in the dll
Copy-Item "$here\..\LICENSE" "$out\LICENSE.txt" -Force
Copy-Item "$here\..\docs\img\icon.png" "$out\icon.png" -Force
# the sound pack of the chat notices (ChatSounds.cs), next to the dll
Remove-Item "$out\sounds" -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item "$here\sounds" "$out\sounds" -Recurse -Force
Write-Host "OK: $out\TcAgentBridge.dll  ($($refs.Count) references)" -ForegroundColor Green
