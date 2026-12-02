param(
    [string]$SteamCmdPath = $env:STEAM_CMD,
    [string]$SteamUser = $env:STEAM_USER,
    [string]$AppBuildVdf = (Join-Path $PSScriptRoot "app_build.vdf")
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($SteamUser)) {
    throw "STEAM_USER environment variable is required. Never hardcode Steam credentials in scripts."
}

if ([string]::IsNullOrWhiteSpace($SteamCmdPath)) {
    $SteamCmdPath = "D:\Tools\steamcmd\steamcmd.exe"
}

if (-not (Test-Path $SteamCmdPath)) {
    throw "steamcmd.exe not found at '$SteamCmdPath'. Set STEAM_CMD env var to your steamcmd.exe path."
}

if (-not (Test-Path $AppBuildVdf)) {
    throw "app_build.vdf not found: $AppBuildVdf"
}

Write-Host "[BluffHouse] Uploading build via SteamCMD for user '$SteamUser'..."
& $SteamCmdPath +login $SteamUser +run_app_build $AppBuildVdf +quit
if ($LASTEXITCODE -ne 0) {
    throw "SteamCMD upload failed with exit code $LASTEXITCODE"
}

Write-Host "[BluffHouse] Steam build upload completed."
