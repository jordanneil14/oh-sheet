# Frames phone screenshots as Play Store images (1080x1920), in the same layout as Pocket Gaffer's store images:
# a bold headline, a short gold bar, a subtitle, then the app in a rounded phone frame that runs off the bottom.
# Colours are Oh Sheet!'s felt green and gold.
# Sources: <SrcDir>\src-1-home.png ... src-4-your-turn.png, raw 1080x2340 phone captures (adb exec-out screencap -p).
param(
    [string]$SrcDir = (Join-Path $PSScriptRoot 'captures'),
    [string]$OutDir = (Join-Path $PSScriptRoot 'phone'),
    [double]$HeadSize = 74, [double]$SubSize = 38.7, [int]$HeadTop = 140, [int]$SubTop = 285
)
Add-Type -AssemblyName System.Drawing

$items = @(
    @('screenshot-1-home',    'src-1-home',      'Last one holding loses', 'The family friendly card game'),
    @('screenshot-2-players', 'src-2-new-game',  'Pick your players',      'Play 1 to 4 bots, any time, offline'),
    @('screenshot-3-face-up', 'src-3-face-up',   'Choose your table',      '3 face up, 3 face down, 3 in hand'),
    @('screenshot-4-power',   'src-4-your-turn', 'Power cards rule',       'Use power cards to beat your opponents')
)

$bg       = [System.Drawing.ColorTranslator]::FromHtml('#0B1A16')   # deep felt, darker than the table
$glowTint = [System.Drawing.ColorTranslator]::FromHtml('#16402F')   # felt glow behind the top of the phone
$headInk  = [System.Drawing.ColorTranslator]::FromHtml('#ECF4EE')
$subInk   = [System.Drawing.ColorTranslator]::FromHtml('#9DB3A8')
$gold     = [System.Drawing.ColorTranslator]::FromHtml('#EFBD4A')
$frameInk = [System.Drawing.ColorTranslator]::FromHtml('#2B5446')

function Rounded([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); $p
}

# Draws text horizontally centred with its ink box starting at $top.
function CentredText($g, [string]$text, [string]$font, [System.Drawing.FontStyle]$style, [double]$size, [int]$top, [System.Drawing.Color]$color) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddString($text, (New-Object System.Drawing.FontFamily $font), [int]$style, [float]$size, (New-Object System.Drawing.PointF 0, 0), [System.Drawing.StringFormat]::GenericTypographic)
    $bb = $path.GetBounds()
    $m = New-Object System.Drawing.Drawing2D.Matrix
    $m.Translate([float](540 - $bb.X - $bb.Width / 2), [float]($top - $bb.Y))
    $path.Transform($m)
    $g.FillPath((New-Object System.Drawing.SolidBrush $color), $path)
    $path.GetBounds()
}

New-Item -ItemType Directory -Force $OutDir | Out-Null
foreach ($it in $items) {
    $bmp = New-Object System.Drawing.Bitmap 1080, 1920
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'; $g.PixelOffsetMode = 'HighQuality'; $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear($bg)

    # Soft felt glow behind the top of the phone.
    $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glow.AddEllipse(-260, -30, 1600, 840)
    $pg = New-Object System.Drawing.Drawing2D.PathGradientBrush $glow
    $pg.CenterPoint = New-Object System.Drawing.PointF 540, 390
    $pg.CenterColor = $glowTint
    $pg.SurroundColors = @($bg)
    $g.FillPath($pg, $glow)

    $hb = CentredText $g $it[2] 'Arial Black' ([System.Drawing.FontStyle]::Regular) $HeadSize $HeadTop $headInk
    $bar = Rounded 503 244 75 8 4
    $g.FillPath((New-Object System.Drawing.SolidBrush $gold), $bar)
    $sb = CentredText $g $it[3] 'Segoe UI' ([System.Drawing.FontStyle]::Regular) $SubSize $SubTop $subInk

    # Phone panel: 6px border, screenshot from just below the status bar, scaled to 780 wide.
    $outer = Rounded 144 395 792 1600 48
    $g.FillPath((New-Object System.Drawing.SolidBrush $frameInk), $outer)
    $inner = Rounded 150 401 780 1600 42
    $shot = [System.Drawing.Image]::FromFile((Join-Path $SrcDir "$($it[1]).png"))
    $g.SetClip($inner)
    $srcH = [int]((1920 - 401) * 1080 / 780)
    $g.DrawImage($shot, (New-Object System.Drawing.Rectangle 150, 401, 780, 1519), (New-Object System.Drawing.Rectangle 0, 100, 1080, $srcH), [System.Drawing.GraphicsUnit]::Pixel)
    $g.ResetClip()
    $shot.Dispose()

    $bmp.Save((Join-Path $OutDir "$($it[0]).png"), [System.Drawing.Imaging.ImageFormat]::Png)
    "{0}: head x{1:N0}..{2:N0} y{3:N0}..{4:N0}  sub x{5:N0}..{6:N0} y{7:N0}..{8:N0}" -f $it[0], $hb.X, ($hb.X + $hb.Width), $hb.Y, ($hb.Y + $hb.Height), $sb.X, ($sb.X + $sb.Width), $sb.Y, ($sb.Y + $sb.Height)
    $g.Dispose(); $bmp.Dispose()
}
