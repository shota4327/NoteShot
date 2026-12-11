<#
.SYNOPSIS
    NoteShot の配布バイナリをビルドして dist/ ディレクトリへ出力するスクリプト。

.PARAMETER Target
    出力ターゲットを指定します。
    - framework-dependent (既定): .NET ランタイム依存版を dist/NoteShot/ に出力します。
    - self-contained: 単一実行ファイル形式を dist/self-contained/ に出力します。
    - all: 両方のターゲットを出力します。

.PARAMETER Configuration
    ビルド構成を指定します（既定: Release）。
#>
param(
    [ValidateSet("framework-dependent", "self-contained", "all")]
    [string]$Target = "framework-dependent",

    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectPath = Join-Path $repoRoot "src\NoteShot\NoteShot.csproj"
$propsPath = Join-Path $repoRoot "Directory.Build.props"

if (-not (Test-Path $propsPath)) {
    throw "Directory.Build.props が見つかりません: $propsPath"
}

[xml]$propsXml = Get-Content -Path $propsPath -Encoding UTF8
$version = $propsXml.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($version)) {
    throw "Directory.Build.props から Version を取得できませんでした。"
}

Write-Host "NoteShot v$version ビルド開始 (Target=$Target, Configuration=$Configuration)" -ForegroundColor Cyan

function Invoke-PublishTarget {
    param(
        [string]$OutputDir,
        [bool]$SelfContained
    )

    if (Test-Path $OutputDir) {
        Remove-Item -Path $OutputDir -Recurse -Force
    }

    $publishArgs = @(
        "publish", $projectPath,
        "-c", $Configuration,
        "-r", "win-x64",
        "-o", $OutputDir
    )

    if ($SelfContained) {
        $publishArgs += @(
            "--self-contained", "true",
            "-p:PublishSingleFile=true",
            "-p:IncludeNativeLibrariesForSelfExtract=true"
        )
    }
    else {
        $publishArgs += @("--self-contained", "false")
    }

    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish が終了コード $LASTEXITCODE で失敗しました。"
    }

    $exePath = Join-Path $OutputDir "NoteShot.exe"
    if (Test-Path $exePath) {
        $sizeMb = [Math]::Round(((Get-Item $exePath).Length / 1MB), 2)
        Write-Host "出力完了: $exePath ($sizeMb MB)" -ForegroundColor Green
    }
}

if ($Target -eq "framework-dependent" -or $Target -eq "all") {
    $fdDir = Join-Path $repoRoot "dist\NoteShot"
    Invoke-PublishTarget -OutputDir $fdDir -SelfContained $false
}

if ($Target -eq "self-contained" -or $Target -eq "all") {
    $scDir = Join-Path $repoRoot "dist\self-contained"
    Invoke-PublishTarget -OutputDir $scDir -SelfContained $true
}
