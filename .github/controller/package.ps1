$ErrorActionPreference = 'Stop'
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
