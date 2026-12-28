# Builds DetectionRings and stages the two release zips in .\dist:
#   DetectionRings-<ver>.zip               the plugin only (for players who already have BepInEx 5 x64)
#   DetectionRings-<ver>-with-BepInEx.zip  plugin + BepInEx 5 x64 (extract into the game folder and play)
# Usage: powershell -File package.ps1 [-GameDir "D:\SteamLibrary\steamapps\common\Sea Power"] [-BepInExZip path]
param(
    [string]$GameDir = "D:\SteamLibrary\steamapps\common\Sea Power",
    [string]$BepInExZip = ""
)
$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$dist = Join-Path $root "dist"

$version = (Select-String -Path (Join-Path $root "Plugin.cs") -Pattern 'Version = "([0-9.]+)"').Matches[0].Groups[1].Value
Write-Host "DetectionRings $version"

& dotnet build (Join-Path $root "DetectionRings.csproj") -c Release -nologo -p:Deploy=false -p:GameDir="$GameDir"
if ($LASTEXITCODE -ne 0) { throw "build failed" }

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
$stage = Join-Path $dist "stage"
$plugin = Join-Path $stage "BepInEx\plugins\DetectionRings"
New-Item -ItemType Directory -Force $plugin | Out-Null
Copy-Item (Join-Path $root "bin\Release\DetectionRings.dll") $plugin
Copy-Item (Join-Path $root "README.md") (Join-Path $plugin "README.md")
if (Test-Path (Join-Path $root "LICENSE")) { Copy-Item (Join-Path $root "LICENSE") (Join-Path $plugin "LICENSE") }
Copy-Item (Join-Path $root "THIRD-PARTY-NOTICES.txt") (Join-Path $plugin "THIRD-PARTY-NOTICES.txt")

$pluginZip = Join-Path $dist "DetectionRings-$version.zip"
Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $pluginZip
Write-Host "-> $pluginZip"

# The bundle: BepInEx's own files (its changelog renamed, so it never collides with the game's changelog.txt).
if ($BepInExZip -eq "") {
    $BepInExZip = Get-ChildItem (Join-Path $root "vendor") -Filter "BepInEx_win_x64_5.*.zip" -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if ($BepInExZip -and (Test-Path $BepInExZip)) {
    $bep = Join-Path $dist "bepinex"
    Expand-Archive $BepInExZip -DestinationPath $bep
    if (Test-Path (Join-Path $bep "changelog.txt")) { Rename-Item (Join-Path $bep "changelog.txt") "BepInEx_changelog.txt" }
    Copy-Item (Join-Path $bep "*") $stage -Recurse -Force
    New-Item -ItemType Directory -Force (Join-Path $stage "BepInEx\config") | Out-Null
    $bundleZip = Join-Path $dist "DetectionRings-$version-with-BepInEx.zip"
    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $bundleZip
    Write-Host "-> $bundleZip"
    Remove-Item $bep -Recurse -Force
} else {
    Write-Warning "No BepInEx zip found (put BepInEx_win_x64_5.x.zip in .\vendor or pass -BepInExZip); only the plugin zip was made."
}
Remove-Item $stage -Recurse -Force
