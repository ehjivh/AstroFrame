<#
.SYNOPSIS
    既存の PNG アイコン素材から NSIS・Windows 互換のマルチ解像度 .ico を生成する。
.DESCRIPTION
    NSIS 3 の MUI_ICON / MUI_UNICON は PNG 圧縮された ICO レイヤーでリソースエラーを
    起こすことがあるため、16/24/32/48/64/128/256 px の全レイヤーを非圧縮 32-bit BGRA
    BMP/DIB 形式（BITMAPINFOHEADER + ボトムアップ BGRA + 1-bit AND マスク）で出力する。
#>
param(
    [string]$SourcePng = "",
    [string]$OutputIco = ""
)

$ErrorActionPreference = "Stop"
$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

if ([string]::IsNullOrWhiteSpace($SourcePng)) {
    $candidates = @(
        (Join-Path $RepoRoot "docs\store-assets\icon-1024.png"),
        (Join-Path $RepoRoot "src\AstroFrame.App\Assets\Square150x150Logo.scale-400.png"),
        (Join-Path $RepoRoot "src\AstroFrame.App\Assets\Square44x44Logo.targetsize-256.png")
    )
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            $SourcePng = $candidate
            break
        }
    }
}

if ([string]::IsNullOrWhiteSpace($SourcePng) -or -not (Test-Path -LiteralPath $SourcePng -PathType Leaf)) {
    throw "アイコン原画 PNG が見つかりません。-SourcePng で明示指定してください。"
}

if ([string]::IsNullOrWhiteSpace($OutputIco)) {
    $OutputIco = Join-Path $RepoRoot "dist\windows\AstroFrame.ico"
}

$SourcePng = (Resolve-Path -LiteralPath $SourcePng).Path
$OutputParent = Split-Path -Path $OutputIco -Parent
if (-not [string]::IsNullOrWhiteSpace($OutputParent)) {
    New-Item -ItemType Directory -Force -Path $OutputParent | Out-Null
}

try {
    Add-Type -AssemblyName System.Drawing -ErrorAction Stop
}
catch {
    if ($PSVersionTable.PSEdition -eq "Core") {
        $WinPs = Get-Command powershell.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source
        if ($WinPs) {
            Write-Host "[info] System.Drawing を読み込めないため powershell.exe へ委譲します。"
            & $WinPs -NoProfile -ExecutionPolicy Bypass -File $PSCommandPath -SourcePng $SourcePng -OutputIco $OutputIco
            if ($LASTEXITCODE -ne 0) {
                throw "powershell.exe 経由でのアイコン生成に失敗しました（終了コード: $LASTEXITCODE）"
            }
            return
        }
    }
    throw "System.Drawing アセンブリを読み込めません。Windows PowerShell 5.1 で実行してください。"
}

function Convert-BitmapToDibFrame {
    param(
        [Parameter(Mandatory = $true)][System.Drawing.Bitmap]$Source,
        [Parameter(Mandatory = $true)][int]$Size
    )

    $resized = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($resized)
    $ms = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($ms)
    try {
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
        $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $destRect = New-Object System.Drawing.Rectangle(0, 0, $Size, $Size)
        $g.DrawImage($Source, $destRect)
        $g.Flush()

        $rect = New-Object System.Drawing.Rectangle(0, 0, $Size, $Size)
        $bmpData = $resized.LockBits(
            $rect,
            [System.Drawing.Imaging.ImageLockMode]::ReadOnly,
            [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        try {
            $stride = [Math]::Abs($bmpData.Stride)
            $rawBytes = New-Object byte[] ($stride * $Size)
            [System.Runtime.InteropServices.Marshal]::Copy($bmpData.Scan0, $rawBytes, 0, $rawBytes.Length)
        }
        finally {
            $resized.UnlockBits($bmpData)
        }

        $xorSize = $Size * $Size * 4
        $maskRowBytes = [int](([Math]::Floor(($Size + 31) / 32)) * 4)
        $andSize = $maskRowBytes * $Size

        # BITMAPINFOHEADER (40 bytes)
        $bw.Write([uint32]40)                 # biSize
        $bw.Write([int32]$Size)               # biWidth
        $bw.Write([int32]($Size * 2))         # biHeight (XOR + AND)
        $bw.Write([uint16]1)                  # biPlanes
        $bw.Write([uint16]32)                 # biBitCount (32bpp BGRA)
        $bw.Write([uint32]0)                  # biCompression (BI_RGB)
        $bw.Write([uint32]($xorSize + $andSize)) # biSizeImage
        $bw.Write([int32]0)                   # biXPelsPerMeter
        $bw.Write([int32]0)                   # biYPelsPerMeter
        $bw.Write([uint32]0)                  # biClrUsed
        $bw.Write([uint32]0)                  # biClrImportant

        # XOR マスク（ボトムアップ BGRA）
        $rowBytes = $Size * 4
        for ($y = $Size - 1; $y -ge 0; $y--) {
            $srcOffset = $y * $stride
            $bw.Write($rawBytes, $srcOffset, $rowBytes)
        }

        # AND マスク（ボトムアップ 1-bit、4バイト境界パディング）
        $andMask = New-Object byte[] $andSize
        for ($y = 0; $y -lt $Size; $y++) {
            $srcY = $Size - 1 - $y
            $dstRowOffset = $y * $maskRowBytes
            $srcRowOffset = $srcY * $stride
            for ($x = 0; $x -lt $Size; $x++) {
                $alpha = $rawBytes[$srcRowOffset + ($x * 4) + 3]
                if ($alpha -lt 128) {
                    $byteIndex = $dstRowOffset + [int]([Math]::Floor($x / 8))
                    $bitMask = [byte](0x80 -shr ($x % 8))
                    $andMask[$byteIndex] = [byte]($andMask[$byteIndex] -bor $bitMask)
                }
            }
        }
        $bw.Write($andMask)
        $bw.Flush()

        return ,$ms.ToArray()
    }
    finally {
        $bw.Dispose()
        $ms.Dispose()
        $g.Dispose()
        $resized.Dispose()
    }
}

$sizes = @(16, 24, 32, 48, 64, 128, 256)
$frames = New-Object System.Collections.Generic.List[object]

$sourceBitmap = New-Object System.Drawing.Bitmap($SourcePng)
try {
    foreach ($sz in $sizes) {
        $dib = Convert-BitmapToDibFrame -Source $sourceBitmap -Size $sz
        $frames.Add([PSCustomObject]@{
            Size = $sz
            Data = $dib
        })
    }
}
finally {
    $sourceBitmap.Dispose()
}

$fs = [System.IO.File]::Open($OutputIco, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$writer = New-Object System.IO.BinaryWriter($fs)
try {
    # ICONDIR header (6 bytes)
    $writer.Write([uint16]0)             # idReserved
    $writer.Write([uint16]1)             # idType (1 = icon)
    $writer.Write([uint16]$frames.Count) # idCount

    # ICONDIRENTRY (16 bytes * count)
    $offset = [uint32](6 + (16 * $frames.Count))
    foreach ($frame in $frames) {
        $dimByte = if ($frame.Size -ge 256) { [byte]0 } else { [byte]$frame.Size }
        $dataLen = [uint32]$frame.Data.Length
        $writer.Write($dimByte)    # bWidth
        $writer.Write($dimByte)    # bHeight
        $writer.Write([byte]0)     # bColorCount
        $writer.Write([byte]0)     # bReserved
        $writer.Write([uint16]1)   # wPlanes
        $writer.Write([uint16]32)  # wBitCount
        $writer.Write($dataLen)    # dwBytesInRes
        $writer.Write($offset)     # dwImageOffset
        $offset += $dataLen
    }

    foreach ($frame in $frames) {
        $writer.Write([byte[]]$frame.Data)
    }
    $writer.Flush()
}
finally {
    $writer.Dispose()
    $fs.Dispose()
}

if (-not (Test-Path -LiteralPath $OutputIco -PathType Leaf)) {
    throw "ICO ファイルの生成に失敗しました: $OutputIco"
}
$icoInfo = Get-Item -LiteralPath $OutputIco
if ($icoInfo.Length -le 0) {
    throw "生成された ICO ファイルが空です: $OutputIco"
}

Write-Host "[gen]  $OutputIco ($($sizes -join ', ') px, $($icoInfo.Length) bytes, source: $SourcePng)"
