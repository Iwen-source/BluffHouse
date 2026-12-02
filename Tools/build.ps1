param(
    [string]$Version = "0.5.0",
    [string]$UnityPath = "D:\Unity\Editors\6000.0.85f2\Editor\Unity.exe",
    [string]$ProjectPath = (Resolve-Path "$PSScriptRoot\..").Path,
    [switch]$SkipUnityBuild
)

$ErrorActionPreference = "Stop"

# 严格将 Unity 缓存与临时目录锁定在 D 盘
$env:UPM_CACHE_ROOT = "D:\Unity\Cache\upm"
$env:UNITY_CACHE_SERVER_DATA_DIR = "D:\Unity\Cache"
$env:TEMP = "D:\Unity\Temp"
$env:TMP = "D:\Unity\Temp"
New-Item -ItemType Directory -Force -Path "D:\Unity\Temp", "$ProjectPath\Logs", "$ProjectPath\Build\Windows", "$ProjectPath\Build\DebugSymbols" | Out-Null

if (-not $SkipUnityBuild) {
    if (-not (Test-Path $UnityPath)) {
        throw "Unity Editor not found at: $UnityPath"
    }

    $logFile = Join-Path $ProjectPath "Logs\build_windows.log"
    if (Test-Path $logFile) { Remove-Item -Force $logFile }

    Write-Host "[BluffHouse] Starting Windows 64-bit IL2CPP build (version=$Version)..."
    $args = "-batchmode -nographics -quit -projectPath `"$ProjectPath`" -buildTarget Win64 -buildVersion $Version -executeMethod BluffHouse.Tools.M5BuildTool.BuildWindows -logFile `"$logFile`""
    $proc = Start-Process -FilePath $UnityPath -ArgumentList $args -PassThru
    $proc.WaitForExit()

    if ($proc.ExitCode -ne 0) {
        Write-Error "Unity build failed with exit code $($proc.ExitCode). Inspect log: $logFile"
        exit $proc.ExitCode
    }
}

$outDir = Join-Path $ProjectPath "Build\Windows"
$symDir = Join-Path $ProjectPath "Build\DebugSymbols"
$exePath = Join-Path $outDir "BluffHouse.exe"
if (-not (Test-Path $exePath)) {
    throw "Expected output executable not found: $exePath"
}

# 将 Unity 禁止分发的调试符号目录移出玩家发布目录，保留在 Build/DebugSymbols 供崩溃定位
Get-ChildItem -Path $outDir -Directory | Where-Object {
    $_.Name -like "*_ButDontShipItWithYourGame" -or $_.Name -like "*_DoNotShip"
} | ForEach-Object {
    $dst = Join-Path $symDir $_.Name
    if (Test-Path $dst) { Remove-Item -Recurse -Force $dst }
    Move-Item -Path $_.FullName -Destination $dst
}
Get-ChildItem -Path $outDir -Filter "*.pdb" -File -ErrorAction SilentlyContinue | ForEach-Object {
    Move-Item -Force -Path $_.FullName -Destination (Join-Path $symDir $_.Name)
}
Remove-Item -Force (Join-Path $outDir "steam_appid.txt") -ErrorAction SilentlyContinue

# 计算纯净发布包体积并校验 < 500 MB
$totalBytes = (Get-ChildItem -Path $outDir -Recurse -File | Measure-Object -Property Length -Sum).Sum
$totalMB = [math]::Round($totalBytes / 1MB, 2)
Write-Host "[BluffHouse] Clean shippable build: $exePath ($totalMB MB)"
if ($totalMB -ge 500) {
    throw "Shippable build size ($totalMB MB) exceeded 500 MB budget!"
}

$zipPath = Join-Path $ProjectPath "Build\BluffHouse-Windows-$Version.zip"
if (Test-Path $zipPath) { Remove-Item -Force $zipPath }
Compress-Archive -Path "$outDir\*" -DestinationPath $zipPath -CompressionLevel Optimal
$zipMB = [math]::Round((Get-Item $zipPath).Length / 1MB, 2)
Write-Host "[BluffHouse] Packaged shippable zip: $zipPath ($zipMB MB)"
