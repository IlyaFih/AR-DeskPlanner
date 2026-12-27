# Rebuild the monitor's UI text atlas on Windows. The wallpaper is a separate, unmodified asset.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$file = Join-Path (Split-Path -Parent $PSScriptRoot) 'Assets/DeskPlanner/Resources/DesktopLabels.png'
$atlas = [Drawing.Bitmap]::new(1024,1024)
$canvas = [Drawing.Graphics]::FromImage($atlas)
$accent = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255,185,69))
$layout = [Drawing.StringFormat]::GenericTypographic
$canvas.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit

function Write-DesktopLine([string]$text, $brush, $size, $x, $y) {
    $font = [Drawing.Font]::new('Segoe UI',$size,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
    try {
        $canvas.DrawString($text,$font,$brush,[Drawing.PointF]::new($x,$y),$layout)
    } finally { $font.Dispose() }
}

try {
    # Top half = Pi 5. Bottom half = Mini-ITX. Leave padding for mipmaps.
    foreach ($y in 0,512) {
        Write-DesktopLine 'Repka OS' ([Drawing.Brushes]::White) 32 794 ($y+88)
        Write-DesktopLine 'ARM64' $accent 24 795 ($y+130)
    }
    Write-DesktopLine 'Repka' ([Drawing.Brushes]::White) 122 45 321
    Write-DesktopLine 'Pi 5' $accent 122 434 321
    Write-DesktopLine 'Repka 5' ([Drawing.Brushes]::White) 107 45 846
    Write-DesktopLine 'Mini-ITX' $accent 107 477 846
    $atlas.Save($file,[Drawing.Imaging.ImageFormat]::Png)
} finally {
    $layout.Dispose()
    $accent.Dispose()
    $canvas.Dispose()
    $atlas.Dispose()
}
