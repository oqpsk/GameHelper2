$ErrorActionPreference = 'Stop'
dotnet run --project Tests/ControllerAtlas.Tests -c Release -p:RestoreSources=https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw "Controller Atlas tests failed" }
dotnet run --project Tests/Conquerors.Reader.Tests -c Release -p:RestoreSources=https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw "Conquerors reader tests failed" }
dotnet run --project Tests/HideoutTracker.Tests -c Release -p:RestoreSources=https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw "HideoutTracker tests failed" }
if (Test-Path Plugins/PoBCompare/PoBCompare.csproj) {
    foreach ($name in @('PoBCompare.dll','Worker/PobWorker.dll','Worker/compare.lua','Worker/gear.lua')) {
        if (!(Test-Path "GameHelper/bin/Release/net10.0-windows/win-x64/Plugins/PoBCompare/$name")) { throw "Missing PoBCompare output: $name" }
    }
}
$build = Resolve-Path 'GameHelper/bin/Release/net10.0-windows/win-x64'
$archive = 'GameHelper2-Controller-win-x64.zip'
foreach ($file in @('GameHelper.exe', 'GameHelper.dll', 'GameOffsets.dll', 'Launcher.exe', 'Plugins/Radar/Radar.dll', 'Plugins/HideoutTracker/HideoutTracker.dll', 'Plugins/Conquerors/Conquerors.dll', 'cimgui.dll')) {
    if (!(Test-Path -LiteralPath (Join-Path $build $file) -PathType Leaf)) {
        throw "Missing build output: $file"
    }
}
$stage = New-Item -ItemType Directory -Path 'controller-dist'
Copy-Item -LiteralPath $build.Path -Destination (Join-Path $stage.FullName 'GameHelper') -Recurse
$plugin = Join-Path $stage.FullName 'GameHelper/Plugins/Conquerors'
$assembly = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $plugin 'Conquerors.dll')))
if (!$assembly.Contains('ReadController') -or !$assembly.Contains('UpgradeStrategy')) { throw 'Missing controller planner or settings migration' }
if (!$assembly.Contains('EdgePlan') -or !$assembly.Contains('ShiftPlan')) { throw 'Missing Conquerors strategies' }
foreach ($language in 'en-US', 'zh-CN', 'zh-Hant') {
    $labels = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $plugin "Localization/$language.json") | ConvertFrom-Json
    if (!$labels.'controller.tip') { throw "Missing controller hint in $language" }
    if (!$labels.'strategy.edge') { throw "Missing Edge tanks label in $language" }
}
$hideouts = Join-Path $stage.FullName 'GameHelper/Plugins/HideoutTracker/Localization'
$english = Get-Content -Raw -Encoding UTF8 (Join-Path $hideouts 'en-US.json') | ConvertFrom-Json -AsHashtable
foreach ($language in 'zh-CN', 'zh-Hant') {
    $translated = Get-Content -Raw -Encoding UTF8 (Join-Path $hideouts "$language.json") | ConvertFrom-Json -AsHashtable
    foreach ($key in $english.Keys) {
        if (!$translated[$key]) { throw "Missing HideoutTracker $language label $key" }
    }
}
# Keep the author's updater manifest, MIT license and unmodified DLL together.
$recruits = Join-Path $stage.FullName 'GameHelper/Plugins/RecruitTracker'
$recruitZip = Join-Path $env:RUNNER_TEMP 'RecruitTracker-1.0.2.zip'
$source = 'https://github.com/APXEOLOG/GameHelper2-RecruitTracker/releases/download/v1.0.2/RecruitTracker.zip'
Invoke-WebRequest -Uri $source -OutFile $recruitZip -MaximumRetryCount 3 -RetryIntervalSec 3
if ((Get-FileHash $recruitZip -Algorithm SHA256).Hash -ne '4812d06d547651229e95e24de3faa9d2b51ec634029b1fff61fc632c654e23db') {
    throw 'Unexpected RecruitTracker archive'
}
Expand-Archive -LiteralPath $recruitZip -DestinationPath $recruits
$english = Get-Content -Raw -Encoding UTF8 (Join-Path $recruits 'Localization/en-US.json') | ConvertFrom-Json -AsHashtable
foreach ($language in 'zh-CN','zh-Hant') {
    $resource = Join-Path $PSScriptRoot "RecruitTracker/$language.json"
    $labels = Get-Content -Raw -Encoding UTF8 $resource | ConvertFrom-Json -AsHashtable
    foreach ($key in $english.Keys) {
        if (!$labels[$key]) { throw "Missing RecruitTracker $language label $key" }
    }
    Copy-Item -LiteralPath $resource -Destination (Join-Path $recruits 'Localization')
}
$hostCode = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $stage.FullName 'GameHelper/GameHelper.dll')))
if (!$hostCode.Contains('ControllerAtlasResolver') -or !$hostCode.Contains('EnsureRecruitGlyphs')) {
    throw 'Missing controller Atlas or RecruitTracker font support'
}
Push-Location $stage
try {
    Compress-Archive -LiteralPath GameHelper -DestinationPath $archive
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $archive" | Set-Content -Encoding ascii -LiteralPath "$archive.sha256"
    Write-Output "SHA256 $hash"
} finally {
    Pop-Location
}
