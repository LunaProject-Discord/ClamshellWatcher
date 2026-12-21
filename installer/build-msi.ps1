<#
.SYNOPSIS
    ClamshellWatcher-<版>-<Arch>.msi を一から作る。

.DESCRIPTION
    次を順番に行う（TouchKeyboard の build-msi.ps1 から、署名と証明書の手順を除いたもの）。

      1. 出力フォルダを空にしてから dotnet build でビルドする（-SkipBuild で省略可）
      2. generate-files.ps1 でビルド出力から Files.wxs を作る
      3. wix build で MSI を作る

    元データは dotnet build の出力（artifacts/bin/<Arch>/<Configuration>）。常駐（ClamshellWatcher.exe）と
    設定ウィンドウ（ClamshellWatcher.Settings.exe）が同じフォルダーに並ぶ（src/Directory.Build.props）。
    dotnet build は出力フォルダの古いファイルを消さない。前のビルドの残り（使わなくなった
    DLL など）が MSI に紛れ込まないよう、ビルドの前に空にする。

    署名はしない。uiAccess を使わないので起動には不要。ただし未署名の MSI は
    他の端末で SmartScreen の警告が出る（README に記載）。

.PARAMETER Arch
    MSI の対象アーキテクチャ（x64 / arm64）。
    省略時はこの PC の OS のアーキテクチャに合わせる。

.NOTES
    事前に一度だけ:
      dotnet tool install --global wix
      wix extension add WixToolset.Util.wixext
#>

param(
    [string] $Configuration = "Release",
    [ValidateSet("x64", "arm64")]
    [string] $Arch,
    [switch] $SkipBuild
)

$ErrorActionPreference = "Stop"

# エミュレーション下の PowerShell でも、プロセスではなく OS のアーキテクチャを見る。
if (-not $Arch) {
    $Arch = if ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq "Arm64") { "arm64" } else { "x64" }
}

$installerDir = $PSScriptRoot
$projectRoot  = Split-Path -Parent $installerDir
$versionFile  = Join-Path $projectRoot "src\Directory.Build.props"
$solution     = Join-Path $projectRoot "ClamshellWatcher.slnx"
$buildDir     = Join-Path $projectRoot "artifacts\bin\$Arch\$Configuration"
$filesWxs     = Join-Path $installerDir "Files.wxs"
$productWxs   = Join-Path $installerDir "ClamshellWatcher.wxs"

# 版は src\Directory.Build.props の <Version> から取る（3 つのプロジェクトの版もここで決まる）。MSI の版と exe の版を食い違わせない。
$version = ([xml](Get-Content $versionFile -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) {
    Write-Host "Version を読めませんでした: $versionFile" -ForegroundColor Red
    exit 1
}

$msiOut = Join-Path $installerDir "ClamshellWatcher-$version-$Arch.msi"

# ClamshellWatcher.wxs 内の相対パスは、wix build を実行した時点の
# カレントディレクトリ基準で解決される。どこから呼ばれても壊れないよう固定する。
Set-Location $installerDir

# dotnet 系のグローバルツールが PATH に無い環境でも動くようにする。
$dotnetToolsPath = Join-Path $env:USERPROFILE ".dotnet\tools"
if (Test-Path $dotnetToolsPath -PathType Container) {
    $env:PATH = "$env:PATH;$dotnetToolsPath"
}

if (-not (Get-Command wix -ErrorAction SilentlyContinue)) {
    Write-Host "wix コマンドが見つかりません。次を実行してから再試行してください:" -ForegroundColor Red
    Write-Host "  dotnet tool install --global wix" -ForegroundColor Yellow
    Write-Host "  wix extension add WixToolset.Util.wixext" -ForegroundColor Yellow
    exit 1
}

if (-not $SkipBuild) {
    if (Test-Path $buildDir) {
        Write-Host "前のビルド出力を消しています: $buildDir" -ForegroundColor Cyan
        try {
            Remove-Item $buildDir -Recurse -Force
        } catch {
            Write-Host "消せませんでした。この出力の ClamshellWatcher（常駐・設定ウィンドウ）が動いていないか確認してください（常駐は --exit で終了できます）。" -ForegroundColor Red
            Write-Host $_.Exception.Message -ForegroundColor Red
            exit 1
        }
    }

    Write-Host "ビルドしています ($Configuration, $Arch)..." -ForegroundColor Cyan
    dotnet build $solution -c $Configuration "-p:Platform=$Arch"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} elseif (-not (Test-Path $buildDir)) {
    Write-Host "ビルド出力がありません: $buildDir" -ForegroundColor Red
    Write-Host "-SkipBuild を外すか、先に dotnet build を実行してください。" -ForegroundColor Yellow
    exit 1
}

Write-Host "Files.wxs を生成しています..." -ForegroundColor Cyan
if (Test-Path $filesWxs) { Remove-Item $filesWxs -Force }
& (Join-Path $installerDir "generate-files.ps1") `
    -PublishDir $buildDir `
    -OutFile $filesWxs `
    -ExcludeAtRoot @("ClamshellWatcher.exe", "ClamshellWatcher.Settings.exe") `
    -ExcludeDirsAtRoot @("publish") `
    -ExcludeExtensions @(".pdb")

Write-Host "MSI をビルドしています ($version, $Arch)..." -ForegroundColor Cyan
if (Test-Path $msiOut) { Remove-Item $msiOut -Force }
& wix build $productWxs $filesWxs -arch $Arch -ext WixToolset.Util.wixext `
    -d "BuildDir=$buildDir" -d "Version=$version" -o $msiOut
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host ""
Write-Host "できました: $msiOut" -ForegroundColor Green
