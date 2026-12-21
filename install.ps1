<#
.SYNOPSIS
    ClamshellWatcher を、サインイン時に「最上位の特権で」起動するタスクとして登録する。

.DESCRIPTION
    MSI を使わずに手で配置する場合や、開発中のビルドを試す場合に使う。
    配布用には installer\build-msi.ps1 で作る MSI を使うこと（同じタスク定義を登録する）。

    タスクの定義は installer\ClamshellWatcher.task.xml を使い、実行ファイルの場所だけを
    -ExePath に差し替えて登録する。定義の中身（バッテリー駆動でも止めない、実行時間無制限 など）は
    MSI と共通。

    管理者の PowerShell で実行すること。

.PARAMETER ExePath
    ClamshellWatcher.exe の場所。省略時は dotnet build の出力
    （artifacts\bin\<Arch>\Release\ClamshellWatcher.exe）。

.EXAMPLE
    .\install.ps1
    .\install.ps1 -ExePath "D:\Tools\ClamshellWatcher\ClamshellWatcher.exe"
#>

param(
    [string] $ExePath
)

$ErrorActionPreference = "Stop"

$TaskName = "ClamshellWatcher"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "管理者として実行した PowerShell から実行してください。" -ForegroundColor Red
    exit 1
}

if (-not $ExePath) {
    $arch = if ([System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -eq "Arm64") { "arm64" } else { "x64" }
    $ExePath = Join-Path $PSScriptRoot "artifacts\bin\$arch\Release\ClamshellWatcher.exe"
}

if (-not (Test-Path $ExePath -PathType Leaf)) {
    Write-Host "実行ファイルが見つかりません: $ExePath" -ForegroundColor Red
    Write-Host "先に dotnet build ClamshellWatcher.slnx -c Release -p:Platform=x64（または arm64）を実行するか、-ExePath を指定してください。" -ForegroundColor Yellow
    exit 1
}

$ExePath = (Resolve-Path $ExePath).Path

# 定義は UTF-16 で保存してある。BOM から自動で判別される。
$definition = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "installer\ClamshellWatcher.task.xml"))
$placeholder = '%ProgramFiles%\ClamshellWatcher\ClamshellWatcher.exe'

if (-not $definition.Contains($placeholder)) {
    Write-Host "タスク定義に実行ファイルの場所（$placeholder）が見つかりません。" -ForegroundColor Red
    exit 1
}

$definition = $definition.Replace($placeholder, [Security.SecurityElement]::Escape($ExePath))

Write-Host "タスクを登録しています: $TaskName → $ExePath" -ForegroundColor Cyan
Register-ScheduledTask -TaskName $TaskName -Xml $definition -Force | Out-Null

# 次のサインインを待たずに起動する。すでに動いていれば、新しい方はすぐに終わる。
Start-ScheduledTask -TaskName $TaskName

Write-Host "登録して起動しました。通知領域にアイコンが出ていることを確認してください。" -ForegroundColor Green
