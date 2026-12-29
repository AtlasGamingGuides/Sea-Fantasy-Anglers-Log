# Sea Fantasy Angler's Log: install both companion plugins and, if approved, BepInEx.
# Never writes game saves or changes the game's managed assemblies.
$ErrorActionPreference = 'Stop'
$BuildHash = 'b33dd202663f05141738b400e062614aba0defd908a47311b5b76a5d167a80df'
$LoaderHash = '41a089e5b1b1f0713b331346baf6677b1184c69eabebf51101097954e854c749'
$LoaderUrl = 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.3/BepInEx_win_x64_5.4.23.3.zip'
$src = Join-Path $PSScriptRoot 'Native\Advisor'
$frog = Join-Path $PSScriptRoot 'Native\SeaFantasyGoldenFrogMap.cs'
function Confirm-Yes([string]$message) { return (Read-Host "$message [y/N]") -match '^(y|yes)$' }
function Game-Exe([string]$root) {
    if (-not (Test-Path -LiteralPath $root -PathType Container)) { return $null }
    $matches = @(Get-ChildItem -LiteralPath $root -File -Filter '*.exe' | Where-Object {
        (($_.BaseName -replace ' ','') -ieq 'SeaFantasy') -and (Test-Path -LiteralPath (Join-Path $root ($_.BaseName+'_Data\Managed\Assembly-CSharp.dll')) -PathType Leaf)
    })
    if ($matches.Count -eq 1) { return $matches[0] }
    return $null
}
function PE-Machine([string]$path) {
    $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($path))
    try {
        if ($reader.ReadUInt16() -ne 0x5A4D) { throw 'Not a Windows executable.' }
        $reader.BaseStream.Position = 0x3c
        $reader.BaseStream.Position = $reader.ReadInt32()
        if ($reader.ReadUInt32() -ne 0x4550) { throw 'Invalid PE header.' }
        return $reader.ReadUInt16()
    } finally { $reader.Dispose() }
}
try {
    if (!(Test-Path -LiteralPath $src -PathType Container) -or !(Test-Path -LiteralPath $frog -PathType Leaf)) { throw 'Extract the ENTIRE tracker ZIP before running the installer.' }
    $root = 'C:\Program Files (x86)\Steam\steamapps\common\Sea Fantasy'
    $exe = Game-Exe $root
    if (-not $exe) {
        $steam = (Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction SilentlyContinue).SteamPath
        if ($steam) { $root = Join-Path $steam 'steamapps\common\Sea Fantasy'; $exe = Game-Exe $root }
    }
    if (-not $exe) {
        $root = (Read-Host 'Enter the Sea Fantasy game folder (Steam > Manage > Browse local files)').Trim('"')
        $exe = Game-Exe $root
    }
    if (-not $exe) { throw 'Could not identify a Unity Mono game executable in that folder.' }
    $root = $exe.Directory.FullName
    $managed = Join-Path $root ($exe.BaseName+'_Data\Managed\Assembly-CSharp.dll')
    if ((Get-FileHash -LiteralPath $managed -Algorithm SHA256).Hash.ToLowerInvariant() -ne $BuildHash) {
        throw 'Game build differs from the supplied Assembly-CSharp.dll. Stop here and obtain a release verified against your game build.'
    }
    if (Get-Process -Name $exe.BaseName -ErrorAction SilentlyContinue) { throw 'Close Sea Fantasy before installing.' }
    if ((PE-Machine $exe.FullName) -ne 0x8664) { throw 'This installer requires the 64-bit game. Install matching BepInEx 5 manually if needed.' }
    Write-Host "Verified Sea Fantasy build: $root"
    if (-not (Confirm-Yes 'Install Sea Fantasy Native Advisor and Goldenfrog Map in this game folder?')) { Write-Host 'Cancelled.'; exit 0 }
    $core = Join-Path $root 'BepInEx\core\BepInEx.dll'
    if (-not (Test-Path -LiteralPath $core -PathType Leaf)) {
        foreach($relative in @('winhttp.dll','doorstop_config.ini','BepInEx')) {
            if (Test-Path -LiteralPath (Join-Path $root $relative)) { throw "Existing loader file/folder $relative found; refusing to overwrite. Install BepInEx 5 manually or restore the existing loader first." }
        }
        if (-not (Confirm-Yes 'Download official BepInEx 5.4.23.3 x64 from GitHub and verify its pinned SHA-256?')) { Write-Host 'Cancelled. Install BepInEx 5 Mono manually and rerun.'; exit 0 }
        $tmp = Join-Path ([IO.Path]::GetTempPath()) ('SF-BepInEx-'+[Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $tmp | Out-Null
        try {
            $zip = Join-Path $tmp 'BepInEx.zip'
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest -Uri $LoaderUrl -OutFile $zip -UseBasicParsing
            if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant() -ne $LoaderHash) { throw 'Loader hash mismatch. No loader files installed.' }
            $staging = Join-Path $tmp 'files'
            Expand-Archive -LiteralPath $zip -DestinationPath $staging
            $stagedFiles = @(Get-ChildItem -LiteralPath $staging -Force -Recurse -File)
            foreach($f in $stagedFiles) {
                $relative = $f.FullName.Substring($staging.Length+1)
                if (Test-Path -LiteralPath (Join-Path $root $relative)) { throw "Loader file already exists: $relative. No files overwritten." }
            }
            foreach($f in $stagedFiles) {
                $relative = $f.FullName.Substring($staging.Length+1)
                $dest=Join-Path $root $relative
                New-Item -ItemType Directory -Path (Split-Path $dest -Parent) -Force | Out-Null
                Copy-Item -LiteralPath $f.FullName -Destination $dest
            }
        } finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
    }
    $version = [Reflection.AssemblyName]::GetAssemblyName($core).Version
    if ($version.Major -ne 5 -or $version.Minor -lt 4) { throw "BepInEx 5.4.x required; found $version. Existing loader was not replaced." }
    if (-not (Test-Path -LiteralPath (Join-Path $root 'winhttp.dll'))) { throw 'BepInEx core found but Windows loader winhttp.dll is missing; repair the existing loader.' }
    $managedDir = Split-Path -Parent $managed
    $coreDir = Split-Path -Parent $core
    $plugins = Join-Path $root 'BepInEx\plugins'
    $csc = @("$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe", "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe") | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (!$csc) { throw 'Windows .NET Framework C# compiler not found.' }
    $refs = @()
    foreach ($n in @('mscorlib.dll','System.dll','System.Core.dll','netstandard.dll','UnityEngine.dll')) {
        $p = Join-Path $managedDir $n
        if (Test-Path -LiteralPath $p) { $refs += "/reference:$p" }
    }
    foreach ($module in Get-ChildItem -LiteralPath $managedDir -Filter 'UnityEngine.*Module.dll') { $refs += "/reference:$($module.FullName)" }
    $harmony = Join-Path $coreDir '0Harmony.dll'
    if (!(Test-Path -LiteralPath $harmony)) { throw 'Existing BepInEx 5 Harmony DLL required.' }
    $refs += "/reference:$harmony"
    $refs += "/reference:$core"
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('SF-Community-'+[Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try {
        $advisorDll = Join-Path $tmp 'SeaFantasySellAdvisor.dll'
        $frogDll = Join-Path $tmp 'SeaFantasyGoldenFrogMap.dll'
        $sources = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' | ForEach-Object { $_.FullName })
        if ($sources.Count -ne 12) { throw 'Extract all source files from the ZIP.' }
        & $csc /nologo /codepage:65001 /noconfig /nostdlib+ /target:library /optimize+ "/out:$advisorDll" $refs $sources
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $advisorDll)) { throw 'Native Advisor compilation failed. Existing plugins were not modified.' }
        & $csc /nologo /codepage:65001 /noconfig /nostdlib+ /target:library /optimize+ "/out:$frogDll" $refs $frog
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $frogDll)) { throw 'Goldenfrog compilation failed. Existing plugins were not modified.' }
        $testExe = Join-Path $tmp 'TestCrownMode.exe'
        $testSrc = Join-Path $PSScriptRoot 'tests\TestCrownMode.cs'
        $policySrc = @('RodSwapPolicy.cs','CrownPolicy.cs','FarmCatalog.cs','FarmPolicy.cs') | ForEach-Object { Join-Path $src $_ }
        & $csc /nologo /codepage:65001 /target:exe "/out:$testExe" $testSrc $policySrc
        if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $testExe)) { throw 'Policy test compilation failed. Existing plugins were not modified.' }
        & $testExe
        if ($LASTEXITCODE -ne 0) { throw 'Policy tests failed. Existing plugins were not modified.' }
        # Old releases installed to different subdirectories. Back up every exact
        # companion DLL name outside plugins so duplicate plugin GUIDs cannot load.
        New-Item -ItemType Directory -Path $plugins -Force | Out-Null
        $names = @('SeaFantasySellAdvisor.dll','SeaFantasyGoldenFrogMap.dll')
        $old = @(Get-ChildItem -LiteralPath $plugins -Recurse -File | Where-Object { $_.Name -in $names })
        $backup = Join-Path $root ('BepInEx\SeaFantasyAdvisorBackups\'+(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+[Guid]::NewGuid().ToString('N').Substring(0,6))
        $moved = @()
        $newFiles = @()
        try {
            foreach ($f in $old) {
                $relative = $f.FullName.Substring($plugins.Length+1)
                $to = Join-Path $backup $relative
                New-Item -ItemType Directory -Path (Split-Path -Parent $to) -Force | Out-Null
                Move-Item -LiteralPath $f.FullName -Destination $to
                $moved += @{Original=$f.FullName;Backup=$to}
            }
            foreach ($dll in @($advisorDll,$frogDll)) {
                $dest = Join-Path $plugins (Split-Path -Leaf $dll)
                $newFiles += $dest
                Copy-Item -LiteralPath $dll -Destination $dest
                if ((Get-FileHash -LiteralPath $dest).Hash -ne (Get-FileHash -LiteralPath $dll).Hash) { throw 'Plugin copy verification failed.' }
            }
        } catch {
            foreach ($f in $newFiles) { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force } }
            foreach ($f in $moved) { Move-Item -LiteralPath $f.Backup -Destination $f.Original }
            throw
        }
        if ($old.Count -gt 0) { Write-Host "Previous versions backed up in: $backup" }
        Write-Host 'Installed Native Advisor v1.3.6 and Goldenfrog Map.'
        Write-Host 'Run Start-Sea-Fantasy.cmd and then launch Sea Fantasy through Steam.'
        Write-Host 'No save files or unrelated mods were modified.'
    } finally { Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue }
} catch {
    Write-Host "INSTALL STOPPED: $($_.Exception.Message)" -ForegroundColor Red
    Write-Host 'If Windows denied write access, close the game and rerun the CMD as administrator. See README.txt.'
    exit 1
}
