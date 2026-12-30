param(
    [string]$SourceIcon = (Join-Path $PSScriptRoot '..\assets\icon.png'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\store\Assets')
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sourcePath = (Resolve-Path $SourceIcon).Path
$outputPath = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $outputPath -Force | Out-Null

$source = [System.Drawing.Image]::FromFile($sourcePath)
try {
    function New-Canvas {
        param([int]$Width, [int]$Height, [System.Drawing.Color]$Background)
        $bitmap = New-Object System.Drawing.Bitmap $Width, $Height, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $graphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $graphics.Clear($Background)
        return @($bitmap, $graphics)
    }

    function Save-Canvas {
        param($Bitmap, $Graphics, [string]$Name)
        $Graphics.Dispose()
        $Bitmap.Save((Join-Path $outputPath $Name), [System.Drawing.Imaging.ImageFormat]::Png)
        $Bitmap.Dispose()
    }

    function Draw-CenteredIcon {
        param($Graphics, [int]$CanvasWidth, [int]$CanvasHeight, [double]$Scale)
        $size = [int]([Math]::Min($CanvasWidth, $CanvasHeight) * $Scale)
        $x = [int](($CanvasWidth - $size) / 2)
        $y = [int](($CanvasHeight - $size) / 2)
        $Graphics.DrawImage($source, $x, $y, $size, $size)
    }

    $transparent = [System.Drawing.Color]::Transparent
    $background = [System.Drawing.Color]::FromArgb(255, 11, 18, 32)

    foreach ($item in @(
        @{ Name = 'StoreLogo.png'; Width = 50; Height = 50; Scale = 0.78; Background = $transparent },
        @{ Name = 'StoreLogo-300x300.png'; Width = 300; Height = 300; Scale = 0.78; Background = $transparent },
        @{ Name = 'Square44x44Logo.png'; Width = 44; Height = 44; Scale = 0.78; Background = $transparent },
        @{ Name = 'Square150x150Logo.png'; Width = 150; Height = 150; Scale = 0.78; Background = $transparent },
        @{ Name = 'Square310x310Logo.png'; Width = 310; Height = 310; Scale = 0.78; Background = $transparent },
        @{ Name = 'Wide310x150Logo.png'; Width = 310; Height = 150; Scale = 0.72; Background = $background },
        @{ Name = 'SplashScreen.png'; Width = 620; Height = 300; Scale = 0.62; Background = $background }
    )) {
        $canvas = New-Canvas -Width $item.Width -Height $item.Height -Background $item.Background
        Draw-CenteredIcon -Graphics $canvas[1] -CanvasWidth $item.Width -CanvasHeight $item.Height -Scale $item.Scale
        Save-Canvas -Bitmap $canvas[0] -Graphics $canvas[1] -Name $item.Name
    }
}
finally {
    $source.Dispose()
}

Get-ChildItem $outputPath | Select-Object Name, Length
