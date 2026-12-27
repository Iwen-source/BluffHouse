param(
    [string]$Version = "0.5.0",
    [string]$ReleaseTag = "",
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

    # 1. 堵死脏工作区出包：检查 Assets/、Tools/、docs/ 下是否存在未提交改动或未跟踪文件
    $gitExe = if (Test-Path "C:\Program Files\Git\cmd\git.exe") { "C:\Program Files\Git\cmd\git.exe" } else { "git" }
    $dirtyFiles = & $gitExe -C $ProjectPath status --porcelain -- Assets/ Tools/ docs/
    if ($dirtyFiles) {
        Write-Host "[BuildRelease] 检测到以下未提交改动或未跟踪文件：" -ForegroundColor Red
        $dirtyFiles | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        throw "[BuildRelease] 存在未提交改动，请先提交后再出包。"
    }

    # 2. 解析构建标识（优先显式 ReleaseTag -> 当前 HEAD 精确 tag -> git rev-parse --short HEAD）并写入 BuildInfo.cs
    $commitHash = ""
    if (-not [string]::IsNullOrWhiteSpace($ReleaseTag)) {
        $commitHash = $ReleaseTag.Trim()
    } else {
        $exactTag = (& $gitExe -C $ProjectPath describe --tags --exact-match HEAD 2>$null)
        if ($LASTEXITCODE -eq 0 -and -not [string]::IsNullOrWhiteSpace($exactTag)) {
            $commitHash = $exactTag.Trim()
        } else {
            $commitHash = (& $gitExe -C $ProjectPath rev-parse --short HEAD).Trim()
        }
    }
    if ([string]::IsNullOrWhiteSpace($commitHash)) { $commitHash = "unknown" }
    if ($commitHash -notmatch '^[A-Za-z0-9._-]+$') { throw "[BuildRelease] ReleaseTag/commit hash contains characters unsafe for generated C#: $commitHash" }
    $buildInfoPath = Join-Path $ProjectPath "Assets\_Project\Scripts\Game\Bootstrap\BuildInfo.cs"
    $buildInfoContent = @"
#nullable enable

using System;
using System.Diagnostics;
using System.Globalization;

namespace BluffHouse.Game.Bootstrap
{
    /// <summary>构建元信息（CommitShortHash 由 Tools/BuildRelease.ps1 在构建前写入）与当前进程启动时刻。</summary>
    public static class BuildInfo
    {
        /// <summary>出包时刻的 Git 短哈希（由 Tools/BuildRelease.ps1 自动生成）。</summary>
        public const string CommitShortHash = "$commitHash";

        /// <summary>当前进程启动时刻（精确到秒，运行时动态读取，用于区分独立进程截图）。</summary>
        public static readonly string ProcessStartTimeText = ResolveProcessStartTime();

        private static string ResolveProcessStartTime()
        {
            try
            {
                return Process.GetCurrentProcess().StartTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            }
            catch
            {
                return DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            }
        }
    }
}
"@
    Set-Content -Path $buildInfoPath -Value $buildInfoContent -Encoding UTF8
    Write-Host "[BuildRelease] Generated BuildInfo.CommitShortHash=$commitHash"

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

Remove-Item -Force (Join-Path $outDir "steam_appid.txt") -ErrorAction SilentlyContinue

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
