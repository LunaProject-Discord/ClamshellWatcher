<#
.SYNOPSIS
    install.ps1 で登録したタスクを解除する。蓋の設定は利用者のものに戻す。

.DESCRIPTION
    次を順番に行う。

      1. 動作中の ClamshellWatcher に終了を求める（WM_CLOSE）。アプリは蓋の設定を
         利用者のものに戻してから終わる。5 秒待っても終わらなければ強制終了する
      2. ClamshellWatcher.exe を --restore 付きで呼び、念のためもう一度戻す
         （強制終了した場合や、アプリが落ちていた場合のため）
      3. タスクを削除する

    MSI でインストールした場合は、この代わりに「設定 > アプリ」からアンインストールすること。

    管理者の PowerShell で実行すること。
#>

$ErrorActionPreference = "Stop"

$TaskName = "ClamshellWatcher"

$principal = New-Object Security.Principal.WindowsPrincipal([Security.Principal.WindowsIdentity]::GetCurrent())
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "管理者として実行した PowerShell から実行してください。" -ForegroundColor Red
    exit 1
}

Add-Type -Namespace ClamshellWatcherUninstall -Name Native -MemberDefinition @'
[DllImport("user32.dll", CharSet = CharSet.Unicode)]
public static extern IntPtr FindWindowW(string className, string windowName);

[DllImport("user32.dll")]
[return: MarshalAs(UnmanagedType.Bool)]
public static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
'@

$task = Get-ScheduledTask -TaskName $TaskName -ErrorAction SilentlyContinue
$exe = $null
if ($task) {
    $exe = [Environment]::ExpandEnvironmentVariables($task.Actions[0].Execute.Trim('"'))
}

# 1. 終了を求める。アプリの SystemWatcher のウィンドウが WM_CLOSE を受けて後片付けをする。
#    見つかるのはこのセッションのものだけ。他のセッションで動いているものは強制終了になる。
$WM_CLOSE = 0x0010
$hwnd = [ClamshellWatcherUninstall.Native]::FindWindowW("ClamshellWatcher.SystemWatcher", $null)
if ($hwnd -ne [IntPtr]::Zero) {
    Write-Host "動作中の ClamshellWatcher に終了を求めています..." -ForegroundColor Cyan
    [ClamshellWatcherUninstall.Native]::PostMessageW($hwnd, $WM_CLOSE, [IntPtr]::Zero, [IntPtr]::Zero) | Out-Null
}

$deadline = (Get-Date).AddSeconds(5)
while ((Get-Process ClamshellWatcher -ErrorAction SilentlyContinue) -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 200
}

$remaining = Get-Process ClamshellWatcher -ErrorAction SilentlyContinue
if ($remaining) {
    Write-Host "終了しなかったため強制終了します (pid=$($remaining.Id -join ', '))" -ForegroundColor Yellow
    $remaining | Stop-Process -Force
}

# 2. 念のため戻す。
if ($exe -and (Test-Path $exe -PathType Leaf)) {
    Write-Host "蓋の設定を利用者のものに戻しています..." -ForegroundColor Cyan
    # WinExe は & で呼ぶと終了を待たずに戻るので、Start-Process -Wait で待つ。
    Start-Process -FilePath $exe -ArgumentList "--restore" -Wait
}

# 3. タスクを削除する。
if ($task) {
    Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
    Write-Host "タスクを削除しました: $TaskName" -ForegroundColor Green
} else {
    Write-Host "タスクは登録されていませんでした: $TaskName" -ForegroundColor Yellow
}
