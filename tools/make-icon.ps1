<#
.SYNOPSIS
    アプリのアイコン（assets\AppIcon.ico）を描いて作る。

.DESCRIPTION
    図柄: 青い画面の外部モニターと、その手前に閉じて置いたノート PC（クラムシェル）。
    アプリがしていること（ノート PC を閉じたまま外部モニターで使う）をそのまま絵にした。

    Windows 11 の Fluent Design のアプリアイコンに合わせて描く。
      - 正面から見た単純な形。角は大きく丸める
      - 光沢（斜めの反射）は入れず、上（左上）から光が当たる、やわらかいグラデーションにする
      - 物の下に、ぼかした淡い影を置いて奥行きを出す
      - 色は Fluent の青（画面）と、明るい銀色（ノート PC）

    256 を基準の座標で描き、各サイズへ縮めて描き直す（縮小した画像を使い回すと、細い線がにじむ）。
    16〜24 の小さいサイズでは、モニターの台・影・細かい線を省き、形を太くする。

    各サイズを PNG にして 1 つの .ico にまとめる（Windows Vista 以降は .ico の中の PNG を読める）。
    TouchKeyboard の AppIcon.ico と同じく、16〜256 の 10 サイズを入れる。

.PARAMETER Preview
    確認用に、各サイズを明るい背景と暗い背景に並べた PNG を書き出す先。省略時は書き出さない。
#>

param(
    [string] $Preview
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$projectRoot = Split-Path -Parent $PSScriptRoot
$output = Join-Path $projectRoot "assets\AppIcon.ico"
$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256

function New-RoundedRect([single] $x, [single] $y, [single] $w, [single] $h, [single] $r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = [Math]::Min($r * 2, [Math]::Min($w, $h))
    if ($d -le 0) { $path.AddRectangle((New-Object System.Drawing.RectangleF($x, $y, $w, $h))); return $path }
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Color([string] $hex, [int] $alpha = 255) {
    $c = [System.Drawing.ColorTranslator]::FromHtml($hex)
    return [System.Drawing.Color]::FromArgb($alpha, $c)
}

# 2 点の間のグラデーション（上から下、または左上から右下）。
function New-Gradient([single] $x1, [single] $y1, [single] $x2, [single] $y2, [string] $from, [string] $to) {
    return New-Object System.Drawing.Drawing2D.LinearGradientBrush(
        (New-Object System.Drawing.PointF($x1, $y1)),
        (New-Object System.Drawing.PointF($x2, $y2)),
        (Color $from), (Color $to))
}

# ぼかした影。少しずつ広げた角丸の形を、薄い色で重ねて近づける（GDI+ にぼかしは無い）。
function Fill-SoftShadow($g, [single] $x, [single] $y, [single] $w, [single] $h, [single] $r, [int] $spread, [int] $alpha) {
    $steps = 8
    $brush = New-Object System.Drawing.SolidBrush((Color "#000000" ([int]($alpha / $steps))))
    for ($i = $steps; $i -ge 1; $i--) {
        $grow = $spread * $i / $steps
        $g.FillPath($brush, (New-RoundedRect ($x - $grow) ($y - $grow / 2) ($w + $grow * 2) ($h + $grow * 1.5) ($r + $grow)))
    }
}

<#
    256 を基準にした座標で描く。$small は 16〜24 用の簡略版。
#>
<#
    Windows 11 のアプリアイコン（Fluent Design）の作り方に合わせて描く。
      - 正面から見た図。遠近は付けず、平らな形を重ねる
      - 合わせ目・くぼみのような実物の細部は描かない。形と色だけで見せる
      - 形ごとにやわらかいグラデーション（上・左上が明るい）。重なりの間にだけ、やわらかい影を置く
      - 画面には Windows 11 の壁紙のような、ぼんやりした光の弧（bloom）を入れる

    図柄: 右奥に明るく光る外部モニター、左手前に画面の消えたノート PC。
    「ノート PC は閉じて（使わずに）、外部モニターで作業する」ことを、明るさの対比で表す。
    正面図では閉じたノート PC は薄い板にしかならず、モニターの台と見分けが付かないため、
    画面の付いたノート PC の形にして、その画面を暗くする。

    256 を基準にした座標で描く。$small は 16〜24 用の簡略版（光の弧と影を省き、形を太くする）。
#>
function Draw-Icon([System.Drawing.Graphics] $g, [int] $size) {
    $small = $size -le 24
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.ScaleTransform($size / 256.0, $size / 256.0)

    if ($small) {
        $m = @{ X = 60; Y = 12; W = 190; H = 140; R = 22; Bezel = 16 }
        $standBottom = 0
        $l = @{ X = 10; Y = 110; W = 162; H = 108; R = 16; Bezel = 14; BaseH = 28; BaseOut = 8 }
    } else {
        $m = @{ X = 62; Y = 22; W = 180; H = 128; R = 18; Bezel = 9 }
        $standBottom = 196
        $l = @{ X = 16; Y = 110; W = 150; H = 98; R = 13; Bezel = 8; BaseH = 16; BaseOut = 11 }
    }

    # ---------------- 外部モニター（右奥） ----------------
    if (-not $small) {
        $centerX = $m.X + $m.W / 2

        # 台（首と足）。明るい灰色の平たい形。
        $g.FillPath((New-Gradient 0 ($m.Y + $m.H) 0 $standBottom "#B8BEC7" "#959CA6"),
            (New-RoundedRect ($centerX - 12) ($m.Y + $m.H - 6) 24 ($standBottom - $m.Y - $m.H) 4))
        $g.FillPath((New-Gradient 0 ($standBottom - 12) 0 $standBottom "#D3D8DF" "#A9B0BA"),
            (New-RoundedRect ($centerX - 44) ($standBottom - 12) 88 12 6))
    }

    # 縁。Windows 11 のデバイスのアイコンと同じ、濃い灰色。
    $g.FillPath((New-Gradient 0 $m.Y 0 ($m.Y + $m.H) "#56606C" "#323941"),
        (New-RoundedRect $m.X $m.Y $m.W $m.H $m.R))
    # 暗い背景でも縁が埋もれないよう、内側に明るいふちを付ける（Windows 11 のアイコンの縁取り）。
    $rimWidth = if ($small) { 5 } else { 2 }    $rimPen = New-Object System.Drawing.Pen((Color "#FFFFFF" 50), $rimWidth)
    $g.DrawPath($rimPen, (New-RoundedRect ($m.X + $rimWidth / 2) ($m.Y + $rimWidth / 2) ($m.W - $rimWidth) ($m.H - $rimWidth) ($m.R - $rimWidth / 2)))

    # 画面。左上から右下へ、鮮やかな青。
    $sx = $m.X + $m.Bezel; $sy = $m.Y + $m.Bezel
    $sw = $m.W - $m.Bezel * 2; $sh = $m.H - $m.Bezel * 2
    $screen = New-RoundedRect $sx $sy $sw $sh ([Math]::Max(4, $m.R - $m.Bezel))
    $g.FillPath((New-Gradient $sx $sy ($sx + $sw) ($sy + $sh) "#38C6F4" "#0B5BD3"), $screen)

    if (-not $small) {
        # Windows 11 の壁紙のような光の弧（bloom）。画面の右下から、ぼんやりと広がる。
        $state = $g.Save()
        $g.SetClip($screen)

        foreach ($petal in @(
                @{ X = 0.30; Y = 0.38; W = 1.05; H = 1.10; Alpha = 70 },
                @{ X = 0.52; Y = 0.18; W = 0.85; H = 1.20; Alpha = 55 })) {
            $path = New-Object System.Drawing.Drawing2D.GraphicsPath
            $path.AddEllipse(($sx + $sw * $petal.X), ($sy + $sh * $petal.Y), ($sw * $petal.W), ($sh * $petal.H))
            $brush = New-Object System.Drawing.Drawing2D.PathGradientBrush($path)
            $brush.CenterPoint = New-Object System.Drawing.PointF(($sx + $sw * ($petal.X + 0.15)), ($sy + $sh * ($petal.Y + 0.2)))
            $brush.CenterColor = Color "#A6E8FF" $petal.Alpha
            $brush.SurroundColors = @(Color "#A6E8FF" 0)
            $g.FillPath($brush, $path)
        }

        $g.Restore($state)
    }

    # ---------------- ノート PC（左手前、画面は消えている） ----------------
    $baseY = $l.Y + $l.H
    if (-not $small) {
        # モニターの上に落ちる影。重なりを分ける。
        Fill-SoftShadow $g ($l.X + 4) ($l.Y + 6) ($l.W - 8) ($l.H + $l.BaseH - 2) $l.R 10 70
    }

    # 画面側（蓋）の縁
    $g.FillPath((New-Gradient 0 $l.Y 0 $baseY "#5E6874" "#3A424C"),
        (New-RoundedRect $l.X $l.Y $l.W $l.H $l.R))
    $g.DrawPath($rimPen, (New-RoundedRect ($l.X + $rimWidth / 2) ($l.Y + $rimWidth / 2) ($l.W - $rimWidth) ($l.H - $rimWidth) ($l.R - $rimWidth / 2)))

    # 消えた画面。暗い紺のグラデーション。
    $lx = $l.X + $l.Bezel; $ly = $l.Y + $l.Bezel
    $lw = $l.W - $l.Bezel * 2; $lh = $l.H - $l.Bezel * 2
    $g.FillPath((New-Gradient $lx $ly ($lx + $lw) ($ly + $lh) "#3B4756" "#1C232C"),
        (New-RoundedRect $lx $ly $lw $lh ([Math]::Max(3, $l.R - $l.Bezel))))

    # 本体（キーボード側）。蓋より少し広い、明るい銀色の平たい形。
    $g.FillPath((New-Gradient 0 ($baseY - 2) 0 ($baseY + $l.BaseH) "#E9ECF0" "#B3BAC4"),
        (New-RoundedRect ($l.X - $l.BaseOut) ($baseY - 2) ($l.W + $l.BaseOut * 2) $l.BaseH ($l.BaseH / 2)))
}

function Render([int] $size) {
    $bitmap = New-Object System.Drawing.Bitmap -ArgumentList $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.Clear([System.Drawing.Color]::Transparent)
    Draw-Icon $g $size
    $g.Dispose()
    return $bitmap
}

# ---------------- .ico にまとめる ----------------
$pngs = foreach ($size in $sizes) {
    $bitmap = Render $size
    $stream = New-Object System.IO.MemoryStream
    $bitmap.Save($stream, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    , $stream.ToArray()
}

New-Item -ItemType Directory -Force (Split-Path $output) | Out-Null
$file = [System.IO.File]::Create($output)
$writer = New-Object System.IO.BinaryWriter($file)

# ICONDIR
$writer.Write([uint16]0)               # 予約
$writer.Write([uint16]1)               # 1 = アイコン
$writer.Write([uint16]$sizes.Count)

# ICONDIRENTRY（16 バイトずつ）。画像の本体は、すべての項目の後ろに続ける。
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $size = $sizes[$i]
    $dimension = if ($size -ge 256) { 0 } else { $size }   # 256 は 0 で表す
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

foreach ($png in $pngs) { $writer.Write($png) }
$writer.Close()

Write-Host "作りました: $output（$($sizes -join ', ')）" -ForegroundColor Green

# ---------------- 確認用の一覧 ----------------
if ($Preview) {
    $width = [int](($sizes | Measure-Object -Sum).Sum + 16 * ($sizes.Count + 1))
    $height = (256 + 32) * 2
    $sheet = New-Object System.Drawing.Bitmap -ArgumentList $width, $height
    $g = [System.Drawing.Graphics]::FromImage($sheet)

    # 明るい背景と暗い背景の両方で見る（タスクバーやスタートメニューの明暗）
    $g.FillRectangle((New-Object System.Drawing.SolidBrush((Color "#F3F3F3"))), 0, 0, $width, 288)
    $g.FillRectangle((New-Object System.Drawing.SolidBrush((Color "#202020"))), 0, 288, $width, 288)

    foreach ($row in 0, 1) {
        $x = 16
        foreach ($size in $sizes) {
            $bitmap = Render $size
            $g.DrawImageUnscaled($bitmap, $x, (16 + $row * 288 + (256 - $size)))
            $bitmap.Dispose()
            $x += $size + 16
        }
    }

    $g.Dispose()
    $sheet.Save($Preview, [System.Drawing.Imaging.ImageFormat]::Png)
    $sheet.Dispose()
    Write-Host "確認用: $Preview" -ForegroundColor Green
}
