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
Push-Location $stage
try {
    Compress-Archive -LiteralPath GameHelper -DestinationPath $archive
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $archive" | Set-Content -Encoding ascii -LiteralPath "$archive.sha256"
    Write-Output "SHA256 $hash"
} finally {
    Pop-Location
}
