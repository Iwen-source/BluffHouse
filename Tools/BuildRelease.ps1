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

$outDir = Join-Path $ProjectPath "Builds\Release"
$logDir = Join-Path $ProjectPath "Logs"
$logFile = Join-Path $logDir "build_release_c6.log"
New-Item -ItemType Directory -Force -Path "D:\Unity\Temp", $outDir, $logDir | Out-Null

if (-not $SkipUnityBuild) {
    if (-not (Test-Path $UnityPath)) {
        throw "Unity Editor not found at: $UnityPath"
    }

    if (Test-Path $logFile) { Remove-Item -Force $logFile }

    Write-Host "[BuildRelease] Starting Windows64 IL2CPP Release build (BuildOptions.None, version=$Version)..."
    $unityArgs = "-batchmode -nographics -quit -projectPath `"$ProjectPath`" -buildTarget Win64 -buildVersion $Version -executeMethod BluffHouse.Tools.C6ReleaseBuilder.BuildReleasePlayer -logFile `"$logFile`""
    $proc = Start-Process -FilePath $UnityPath -ArgumentList $unityArgs -PassThru
    $proc.WaitForExit()

    if ($proc.ExitCode -ne 0) {
        Write-Error "[BuildRelease] Unity build failed with exit code $($proc.ExitCode). Inspect log: $logFile"
        exit $proc.ExitCode
    }
}

$exePath = Join-Path $outDir "BluffHouse.exe"
$gameAssemblyPath = Join-Path $outDir "GameAssembly.dll"

if (-not (Test-Path $exePath)) {
    throw "[BuildRelease] Expected executable not found: $exePath"
}
if (-not (Test-Path $gameAssemblyPath)) {
    throw "[BuildRelease] Expected IL2CPP GameAssembly.dll not found: $gameAssemblyPath"
}

# 统计清理前目录体积，并删除 Unity 禁止分发的调试备份目录
$beforeBytes = (Get-ChildItem -Path $outDir -Recurse -File -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
$beforeMB = [math]::Round($beforeBytes / 1MB, 2)

$removedDirs = @()
Get-ChildItem -Path $outDir -Directory -ErrorAction SilentlyContinue | Where-Object {
    $_.Name -like "*_BackUpThisFolder_ButDontShipItWithYourGame" -or $_.Name -like "*_BurstDebugInformation_DoNotShip"
} | ForEach-Object {
    $removedDirs += $_.Name
    Remove-Item -Recurse -Force $_.FullName
}

$afterBytes = (Get-ChildItem -Path $outDir -Recurse -File -ErrorAction SilentlyContinue | Measure-Object -Property Length -Sum).Sum
$afterMB = [math]::Round($afterBytes / 1MB, 2)
$savedMB = [math]::Round(($beforeBytes - $afterBytes) / 1MB, 2)

$exeInfo = Get-Item $exePath
$dllInfo = Get-Item $gameAssemblyPath
$csWarnCount = if (Test-Path $logFile) { (Select-String -Path $logFile -Pattern "warning CS\d+" -ErrorAction SilentlyContinue).Count } else { 0 }
$csErrCount = if (Test-Path $logFile) { (Select-String -Path $logFile -Pattern "error CS\d+" -ErrorAction SilentlyContinue).Count } else { 0 }
$summaryLine = if (Test-Path $logFile) { (Select-String -Path $logFile -Pattern "\[C6ReleaseBuilder\]" -ErrorAction SilentlyContinue | Select-Object -Last 1).Line } else { "" }

Write-Host "[BuildRelease] OutputDir:        $outDir"
Write-Host "[BuildRelease] Executable:       $($exeInfo.FullName) ($([math]::Round($exeInfo.Length / 1KB, 1)) KB)"
Write-Host "[BuildRelease] GameAssembly.dll: $($dllInfo.FullName)"
Write-Host "[BuildRelease] GameAssembly.dll LastWriteTime: $($dllInfo.LastWriteTime.ToString('yyyy-MM-dd HH:mm:ss.fff zzz'))"
Write-Host "[BuildRelease] GameAssembly.dll Size: $([math]::Round($dllInfo.Length / 1MB, 2)) MB"
Write-Host "[BuildRelease] Cleanup Removed:  $(if ($removedDirs.Count -gt 0) { $removedDirs -join ', ' } else { '(none)' })"
Write-Host "[BuildRelease] Size Before/After Cleanup: $beforeMB MB -> $afterMB MB (saved $savedMB MB)"
Write-Host "[BuildRelease] C# Compiler CS Diagnostics: warnings=$csWarnCount errors=$csErrCount (log: $logFile)"
if (-not [string]::IsNullOrEmpty($summaryLine)) {
    Write-Host "[BuildRelease] Unity BuildSummary: $summaryLine"
}
