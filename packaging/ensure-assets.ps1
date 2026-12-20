<#
.SYNOPSIS
    不足している MSIX ロゴ PNG（および任意で app.ico）をプレースホルダ画像として生成する。
    すでに正式アイコンが置かれている場合は上書きしない。
#>
param(
    [string]$AssetsDir = (Join-Path $PSScriptRoot "..\src\AstroFrame.App\Assets")
)

$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force -Path $AssetsDir | Out-Null

Add-Type -AssemblyName System.Drawing

function New-PlaceholderPng {
    param(
        [string]$Path,
        [int]$Width,
        [int]$Height
    )
    if (Test-Path $Path) {
        Write-Host "[skip] $Path はすでに存在します"
        return
    }
    $bmp = New-Object System.Drawing.Bitmap($Width, $Height)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    try {
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $bg = [System.Drawing.Color]::FromArgb(255, 13, 17, 23)
        $g.Clear($bg)

        # 星空をイメージしたシンプルな星と月のプレースホルダ
        $accentBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 245, 236, 198))
        $starBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 140, 190, 255))
        $minDim = [Math]::Min($Width, $Height)
        $moonSize = [Math]::Max(6, [int]($minDim * 0.42))
        $mx = [int](($Width - $moonSize) / 2)
        $my = [int](($Height - $moonSize) / 2)
        $g.FillEllipse($accentBrush, $mx, $my, $moonSize, $moonSize)

        $cutBrush = New-Object System.Drawing.SolidBrush($bg)
        $offset = [int]($moonSize * 0.24)
        $g.FillEllipse($cutBrush, $mx + $offset, $my - [int]($offset * 0.5), $moonSize, $moonSize)

        if ($minDim -ge 44) {
            $dot = [Math]::Max(2, [int]($minDim * 0.06))
            $g.FillEllipse($starBrush, [int]($Width * 0.22), [int]($Height * 0.26), $dot, $dot)
            $g.FillEllipse($starBrush, [int]($Width * 0.76), [int]($Height * 0.22), $dot, $dot)
            $g.FillEllipse($starBrush, [int]($Width * 0.72), [int]($Height * 0.72), $dot, $dot)
        }

        $bmp.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
        Write-Host "[gen]  $Path (${Width}x${Height})"
    }
    finally {
        $g.Dispose()
        $bmp.Dispose()
    }
}

$targets = @(
    @{ Name = "StoreLogo.png"; W = 50; H = 50 },
    @{ Name = "LockScreenLogo.scale-200.png"; W = 48; H = 48 },
    @{ Name = "Square44x44Logo.scale-200.png"; W = 88; H = 88 },
    @{ Name = "Square44x44Logo.targetsize-24_altform-unplated.png"; W = 24; H = 24 },
    @{ Name = "Square150x150Logo.scale-200.png"; W = 300; H = 300 },
    @{ Name = "Wide310x150Logo.scale-200.png"; W = 620; H = 300 },
    @{ Name = "SplashScreen.scale-200.png"; W = 1240; H = 600 }
)

foreach ($t in $targets) {
    New-PlaceholderPng -Path (Join-Path $AssetsDir $t.Name) -Width $t.W -Height $t.H
}
