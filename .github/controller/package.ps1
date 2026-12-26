$ErrorActionPreference = 'Stop'
dotnet run --project Tests/Conquerors.Reader.Tests -c Release -p:RestoreSources=https://api.nuget.org/v3/index.json
if ($LASTEXITCODE -ne 0) { throw "Conquerors reader tests failed" }
if (Test-Path Plugins/PoBCompare/PoBCompare.csproj) {
    foreach ($name in @('PoBCompare.dll','Worker/PobWorker.dll','Worker/compare.lua','Worker/gear.lua')) {
        if (!(Test-Path "GameHelper/bin/Release/net10.0-windows/win-x64/Plugins/PoBCompare/$name")) { throw "Missing PoBCompare output: $name" }
    }
}
$build = Resolve-Path 'GameHelper/bin/Release/net10.0-windows/win-x64'
$archive = 'GameHelper2-Controller-win-x64.zip'
foreach ($file in @('GameHelper.exe', 'GameHelper.dll', 'GameOffsets.dll', 'Launcher.exe', 'Plugins/Radar/Radar.dll', 'Plugins/Conquerors/Conquerors.dll', 'cimgui.dll')) {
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
Push-Location $stage
try {
    Compress-Archive -LiteralPath GameHelper -DestinationPath $archive
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $archive" | Set-Content -Encoding ascii -LiteralPath "$archive.sha256"
    Write-Output "SHA256 $hash"
} finally {
    Pop-Location
}
