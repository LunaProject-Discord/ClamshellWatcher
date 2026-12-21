<#
.SYNOPSIS
    ジャンプリストのタスクのアイコン（assets\Tasks\Light・Dark\*.ico）を作る。

.DESCRIPTION
    Windows 11 の「Segoe Fluent Icons」の記号を、そのまま .ico にする（設定ウィンドウの各項目と同じ記号）。
      Pause    E769（一時停止）
      Resume   E768（Play。再開）
      Status   E946（Info。状態を通知）
      Settings E713（設定を開く）

    ジャンプリストのアイコンはファイル（.ico）でしか指定できず、フォントの文字を直接は使えないため、ここで描いておく。
    記号は単色なので、タスクバーのライト / ダークそれぞれで見える色の 2 組を作る。
      Light\  ライト用（黒に近い色。Windows の文字色と同じ #1B1B1B）
      Dark\   ダーク用（白）
    どちらを使うかは常駐が決め、Windows の表示が切り替わったらジャンプリストを登録し直す（JumpList.cs）。

    Segoe Fluent Icons は em の正方形いっぱいに記号を描く設計なので、アイコンの大きさ = 文字の大きさにして、
    ヒンティング（ピクセルへの合わせ込み）を効かせて描く。16 px でもにじまない。

.PARAMETER Preview
    確認用に、各アイコンを明るい背景と暗い背景に並べた PNG を書き出す先。省略時は書き出さない。
#>

param(
    [string] $Preview
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$projectRoot = Split-Path -Parent $PSScriptRoot
$sizes = 16, 20, 24, 32, 40, 48, 64, 256

$icons = [ordered]@{
    Pause    = [char]0xE769
    Resume   = [char]0xE768
    Status   = [char]0xE946
    Settings = [char]0xE713
}

$themes = [ordered]@{
    Light = "#1B1B1B"
    Dark  = "#FFFFFF"
}

$family = New-Object System.Drawing.FontFamily "Segoe Fluent Icons"
if ($family.Name -ne "Segoe Fluent Icons") { throw "Segoe Fluent Icons が見つかりません（Windows 11 で実行してください）。" }

function Color([string] $hex) { [System.Drawing.ColorTranslator]::FromHtml($hex) }

function Render([char] $glyph, [string] $color, [int] $size) {
    $bitmap = New-Object System.Drawing.Bitmap -ArgumentList $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

    # 文字の大きさ = アイコンの大きさ（px）。DrawString は行の上端（ベースライン − アセント）に描くので、
    # em の正方形の上端が画像の上端に来るよう、アセントと em の差だけ上へずらす。
    $style = [System.Drawing.FontStyle]::Regular
    $font = New-Object System.Drawing.Font($family, [single]$size, $style, [System.Drawing.GraphicsUnit]::Pixel)
    $ascent = $size * $family.GetCellAscent($style) / $family.GetEmHeight($style)
    $brush = New-Object System.Drawing.SolidBrush((Color $color))
    $g.DrawString([string]$glyph, $font, $brush, [single]0, [single]($size - $ascent), [System.Drawing.StringFormat]::GenericTypographic)
    $brush.Dispose()
    $font.Dispose()

    $g.Dispose()
    return $bitmap
}

function Write-Ico([string] $file, [object[]] $pngs) {
    $stream = [System.IO.File]::Create($file)
    $writer = New-Object System.IO.BinaryWriter($stream)
    $writer.Write([uint16]0)               # 予約
    $writer.Write([uint16]1)               # 1 = アイコン
    $writer.Write([uint16]$sizes.Count)

    # ICONDIRENTRY（16 バイトずつ）。画像の本体は、すべての項目の後ろに続ける。
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dimension = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }   # 256 は 0 で表す
        $writer.Write([byte]$dimension)
        $writer.Write([byte]$dimension)
        $writer.Write([byte]0)             # パレットの色数（無し）
        $writer.Write([byte]0)             # 予約
        $writer.Write([uint16]1)           # プレーン数
        $writer.Write([uint16]32)          # 1 ピクセルのビット数
        $writer.Write([uint32]$pngs[$i].Length)
        $writer.Write([uint32]$offset)
        $offset += $pngs[$i].Length
    }

    foreach ($png in $pngs) { $writer.Write([byte[]]$png) }
    $writer.Close()
}

# 以前の形式（assets\Tasks 直下の .ico）が残っていれば消す
Get-ChildItem (Join-Path $projectRoot "assets\Tasks") -Filter *.ico -File -ErrorAction SilentlyContinue | Remove-Item

foreach ($theme in $themes.Keys) {
    $folder = Join-Path $projectRoot "assets\Tasks\$theme"
    New-Item -ItemType Directory -Force $folder | Out-Null

    foreach ($name in $icons.Keys) {
        $pngs = foreach ($size in $sizes) {
            $bitmap = Render $icons[$name] $themes[$theme] $size
            $memory = New-Object System.IO.MemoryStream
            $bitmap.Save($memory, [System.Drawing.Imaging.ImageFormat]::Png)
            $bitmap.Dispose()
            , $memory.ToArray()
        }

        $file = Join-Path $folder "$name.ico"
        Write-Ico $file $pngs
        Write-Host "作りました: $file" -ForegroundColor Green
    }
}

# ---------------- 確認用の一覧（上: ライト背景にライト用、下: ダーク背景にダーク用） ----------------
if ($Preview) {
    $shown = 16, 20, 24, 32, 64
    $width = [int](($shown | Measure-Object -Sum).Sum + 16 * ($shown.Count + 1))
    $half = (64 + 16) * $icons.Count + 16
    $sheet = New-Object System.Drawing.Bitmap -ArgumentList $width, ($half * 2)
    $g = [System.Drawing.Graphics]::FromImage($sheet)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush((Color "#F3F3F3"))), 0, 0, $width, $half)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush((Color "#202020"))), 0, $half, $width, $half)

    $row = 0
    foreach ($theme in $themes.Keys) {
        $y = 16 + $row * $half
        foreach ($name in $icons.Keys) {
            $x = 16
            foreach ($size in $shown) {
                $bitmap = Render $icons[$name] $themes[$theme] $size
                $g.DrawImageUnscaled($bitmap, $x, [int]($y + 64 - $size))
                $bitmap.Dispose()
                $x += $size + 16
            }
            $y += 64 + 16
        }
        $row++
    }

    $g.Dispose()
    $sheet.Save($Preview, [System.Drawing.Imaging.ImageFormat]::Png)
    $sheet.Dispose()
    Write-Host "確認用: $Preview" -ForegroundColor Green
}
