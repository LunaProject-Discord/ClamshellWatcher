<#
.SYNOPSIS
    ビルド結果を Program Files へ配置して起動する。開発中の反復用（TouchKeyboard の install-dev.ps1 と同じ使い方）。

.DESCRIPTION
    MSI を作らずに、ビルドしたものをインストールした状態で試すためのもの。次を順番に行う。

      1. -Build を付けたときは、ソリューションをビルドする
      2. 動作中の常駐を終了させる（--exit。蓋の設定を既存の設定に戻してから終わる）
         設定ウィンドウも閉じる
      3. ビルド結果（常駐と設定ウィンドウ）を C:\Program Files\ClamshellWatcher に配置する
      4. サインイン時に起動するタスクを、MSI と同じ定義（installer\ClamshellWatcher.task.xml）で登録する
      5. タスク経由で起動する（最上位の特権で動く。MSI でインストールしたときと同じ）

    TouchKeyboard と違い、署名と証明書の登録は要らない（uiAccess を使わないため）。

    MSI でインストール済みの場合も、同じフォルダーに上書きする。その場合、あとで
    「設定 > アプリ」からアンインストールすると、ここで置いたファイルもまとめて消える。

.PARAMETER Configuration
    配置するビルドの構成（Debug / Release）。既定は Debug。

.PARAMETER Arch
    配置するビルド出力のアーキテクチャ（x64 / arm64）。
    省略時はこの PC の OS のアーキテクチャに合わせる。

.PARAMETER Build
    配置の前にビルドする。付けなければ、既存のビルド結果をそのまま配置する。

.PARAMETER NoLaunch
    配置とタスクの登録だけ行い、起動しない。

.NOTES
    管理者権限が必要（Program Files への書き込みと、最上位の特権で動くタスクの登録）。

.EXAMPLE
    .\tools\install-dev.ps1 -Build
    .\tools\install-dev.ps1 -Configuration Release -Arch arm64 -Build
#>

param(
    [ValidateSet("Debug", "Release")]
    [string] $Configuration = "Debug",
    [ValidateSet("x64", "arm64")]
    [string] $Arch,
    [switch] $Build,
    [switch] $NoLaunch
)

$ErrorActionPreference = "Stop"

# エミュレーション下の PowerShell でも、プロセスではなく OS のアーキテクチャを見る。
if (-not $Arch) {
    $Arch = if ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq "Arm64") { "arm64" } else { "x64" }
}

$TaskName    = "ClamshellWatcher"
$installDir  = Join-Path $env:ProgramFiles "ClamshellWatcher"
$projectRoot = Split-Path -Parent $PSScriptRoot
$solution    = Join-Path $projectRoot "ClamshellWatcher.slnx"
$buildDir    = Join-Path $projectRoot "artifacts\bin\$Arch\$Configuration"
$taskXml     = Join-Path $projectRoot "installer\ClamshellWatcher.task.xml"

function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)

    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        Write-Host ""
        Write-Host "管理者権限が必要です。" -ForegroundColor Red
        Write-Host "Program Files への書き込みと、最上位の特権で動くタスクの登録を行うためです。" -ForegroundColor Red
        Write-Host ""
        Write-Host "管理者として PowerShell を開き、もう一度実行してください:" -ForegroundColor Yellow
        Write-Host "  powershell -ExecutionPolicy Bypass -File `"$PSCommandPath`"" -ForegroundColor Yellow
        exit 1
    }
}

# 常駐は --exit で終わらせる。強制終了すると蓋の設定が「何もしない」のまま残る。
# 終わらなければ強制終了し、--restore で戻す。
function Stop-Resident {
    $running = @(Get-Process ClamshellWatcher -ErrorAction SilentlyContinue)
    if ($running.Count -eq 0) { return }

    Write-Host "動作中の常駐を終了します（蓋の設定を既存の設定に戻します）..." -ForegroundColor Cyan

    # 動いている方の exe に --exit を渡す。昇格して動いていると Path が読めないことがあるので、配置先を優先する。
    $exe = Join-Path $installDir "ClamshellWatcher.exe"
    if (-not (Test-Path $exe)) { $exe = Join-Path $buildDir "ClamshellWatcher.exe" }

    if (Test-Path $exe) {
        Start-Process -FilePath $exe -ArgumentList "--exit" -Wait
    }

    $deadline = (Get-Date).AddSeconds(5)
    while ((Get-Process ClamshellWatcher -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 200
    }

    $remaining = @(Get-Process ClamshellWatcher -ErrorAction SilentlyContinue)
    if ($remaining.Count -gt 0) {
        # 別のセッションで動いているものは --exit が届かない。
        Write-Host "終了しなかったため強制終了します (pid=$($remaining.Id -join ', '))" -ForegroundColor Yellow
        $remaining | Stop-Process -Force
        Start-Sleep -Milliseconds 500

        if (Test-Path $exe) {
            Write-Host "蓋の設定を既存の設定に戻しています..." -ForegroundColor Cyan
            Start-Process -FilePath $exe -ArgumentList "--restore" -Wait
        }
    }
}

function Stop-SettingsWindow {
    Get-Process ClamshellWatcher.Settings -ErrorAction SilentlyContinue | ForEach-Object {
        Write-Host "設定ウィンドウを閉じます (pid=$($_.Id))" -ForegroundColor Cyan
        try {
            if (-not ($_.CloseMainWindow() -and $_.WaitForExit(3000))) { $_.Kill(); $_.WaitForExit(3000) }
        } catch { }
    }
}

Assert-Administrator

if ($Build) {
    Write-Host "ビルドしています ($Configuration, $Arch)..." -ForegroundColor Cyan
    dotnet build $solution -c $Configuration "-p:Platform=$Arch"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if (-not (Test-Path (Join-Path $buildDir "ClamshellWatcher.exe"))) {
    Write-Host "ビルド結果がありません: $buildDir" -ForegroundColor Red
    Write-Host "-Build を付けるか、先にビルドしてください:" -ForegroundColor Yellow
    Write-Host "  dotnet build ClamshellWatcher.slnx -c $Configuration -p:Platform=$Arch" -ForegroundColor Yellow
    exit 1
}

# MSI で入れたものがあれば知らせる。上書きはするが、アンインストールすると一緒に消える。
$installed = Get-ItemProperty HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\* -ErrorAction SilentlyContinue |
    Where-Object DisplayName -eq "ClamshellWatcher" | Select-Object -First 1
if ($installed) {
    Write-Host "MSI 版（$($installed.DisplayVersion)）がインストールされています。同じフォルダーに上書きします。" -ForegroundColor Yellow
}

Stop-SettingsWindow
Stop-Resident

Write-Host "配置しています: $buildDir → $installDir" -ForegroundColor Cyan
if (-not (Test-Path $installDir)) { New-Item -ItemType Directory -Force $installDir | Out-Null }

# MSI で入れていなければ、前の配置の残り（使わなくなった DLL など）を消してから置く。
# MSI で入れている場合は、MSI が管理するファイルを消さないよう上書きだけにする。
if (-not $installed) {
    Get-ChildItem $installDir -Force | Remove-Item -Recurse -Force
}

Copy-Item "$buildDir\*" $installDir -Recurse -Force -Exclude "*.pdb"
Copy-Item $taskXml $installDir -Force

# タスクを登録する。定義は MSI と同じ（Command は %ProgramFiles%\ClamshellWatcher\ClamshellWatcher.exe）。
Write-Host "タスクを登録しています: $TaskName" -ForegroundColor Cyan
Register-ScheduledTask -TaskName $TaskName -Xml ([IO.File]::ReadAllText($taskXml)) -Force | Out-Null

if ($NoLaunch) {
    Write-Host "配置しました（起動はしていません）。次にサインインしたときに起動します。" -ForegroundColor Green
    exit 0
}

Write-Host "起動します..." -ForegroundColor Cyan
Start-ScheduledTask -TaskName $TaskName
Start-Sleep -Seconds 5

$running = @(Get-Process ClamshellWatcher -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    Write-Host "起動しました (pid=$($running[0].Id))" -ForegroundColor Green
    Write-Host "設定ウィンドウ: $(Join-Path $installDir 'ClamshellWatcher.Settings.exe')" -ForegroundColor Green
} else {
    Write-Host ""
    Write-Host "起動を確認できませんでした。ログを確認してください:" -ForegroundColor Red
    Write-Host "  $(Join-Path $env:LOCALAPPDATA 'ClamshellWatcher\logs')" -ForegroundColor Yellow
    exit 1
}
