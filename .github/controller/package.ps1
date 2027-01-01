$ErrorActionPreference = 'Stop'
dotnet run --project Tests/ControllerAtlas.Tests -c Release -p:RestoreSources=https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw "Controller Atlas tests failed" }
dotnet run --project Tests/Conquerors.Reader.Tests -c Release -p:RestoreSources=https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw "Conquerors reader tests failed" }
dotnet run --project Tests/AtlasMinimap.Tests -c Release -p:RestoreSources=https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw "AtlasMinimap tests failed" }
dotnet run --project Tests/HideoutTracker.Tests -c Release -p:RestoreSources=https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw "HideoutTracker tests failed" }
if (Test-Path Plugins/PoBCompare/PoBCompare.csproj) {
    foreach ($name in @('PoBCompare.dll','Worker/PobWorker.dll','Worker/compare.lua','Worker/gear.lua')) {
        if (!(Test-Path "GameHelper/bin/Release/net10.0-windows/win-x64/Plugins/PoBCompare/$name")) { throw "Missing PoBCompare output: $name" }
    }
}
$build = Resolve-Path 'GameHelper/bin/Release/net10.0-windows/win-x64'
$archive = 'GameHelper2-Controller-win-x64.zip'
foreach ($file in @('GameHelper.exe', 'GameHelper.dll', 'GameOffsets.dll', 'Launcher.exe', 'Plugins/Radar/Radar.dll', 'Plugins/AtlasMinimap/AtlasMinimap.dll', 'Plugins/HideoutTracker/HideoutTracker.dll', 'Plugins/RecruitTracker/RecruitTracker.dll', 'Plugins/RecruitTracker/LICENSE', 'Plugins/Conquerors/Conquerors.dll', 'cimgui.dll')) {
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
$mini = Join-Path $stage.FullName 'GameHelper/Plugins/AtlasMinimap'
foreach ($language in 'en-US', 'zh-CN', 'zh-Hant') {
    $labels = Get-Content -Raw -Encoding UTF8 (Join-Path $mini "Localization/$language.json") | ConvertFrom-Json -AsHashtable
    foreach ($key in 'plugin.description','help','scale','x','y','opacity','rim','biomes','player','start','view','cache.info','cache.count','cache.wait','cache.error','cache.clear','cache.confirm','cache.cancel','cache.warn','target.distance','nearby','locating') {
        if (!$labels[$key]) { throw "Missing AtlasMinimap $language label $key" }
    }
}
foreach ($tracker in 'HideoutTracker', 'RecruitTracker') {
    $root = Join-Path $stage.FullName "GameHelper/Plugins/$tracker"
    $code = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $root "$tracker.dll")))
    foreach ($symbol in 'AtlasNavigation','FitNearby','IndexSnapshot','RouteAppearance','RouteWidth','RouteColor','GuideLine','ArrowPositions','ScalePercent','FindChildByAddress','AtlasRoutes','get_Estimated') {
        if (!$code.Contains($symbol)) { throw "Missing $tracker $symbol" }
    }
    if ($tracker -eq 'RecruitTracker' -and (!$code.Contains('OutpostCache') -or !$code.Contains('UseSaved'))) { throw 'Missing recruit recovery' }
    if ($tracker -eq 'HideoutTracker' -and !$code.Contains('RewardCache')) { throw 'Missing reward cache' }
    if ($tracker -eq 'HideoutTracker' -and (!$code.Contains('ScalePercent') -or !$code.Contains('DirectGuide') -or !$code.Contains('get_IsMistNode'))) {
        throw 'Missing hideout scale, direct line or fog checks'
    }
    if (Test-Path (Join-Path $root 'plugin.json')) { throw "Unexpected external updater for $tracker" }
    $english = Get-Content -Raw -Encoding UTF8 (Join-Path $root 'Localization/en-US.json') | ConvertFrom-Json -AsHashtable
    if (!$english['route.color'] -or !$english['route.width'] -or !$english['scale']) { throw "Missing $tracker route settings" }
    foreach ($language in 'zh-CN', 'zh-Hant') {
        $translated = Get-Content -Raw -Encoding UTF8 (Join-Path $root "Localization/$language.json") | ConvertFrom-Json -AsHashtable
        foreach ($key in $english.Keys) {
            if (!$translated[$key]) { throw "Missing $tracker $language label $key" }
        }
    }
}
$hostCode = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes((Join-Path $stage.FullName 'GameHelper/GameHelper.dll')))
if (!$hostCode.Contains('AtlasRefresh') -or !$hostCode.Contains('atlasParents') -or !$hostCode.Contains('MatchesChild')) {
    throw 'Missing Atlas refresh isolation or tracker slot validation'
}
if (!$hostCode.Contains('InputTransitionGuard') -or !$hostCode.Contains('get_IsInputTransition')) {
    throw 'Missing input transition protection'
}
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
