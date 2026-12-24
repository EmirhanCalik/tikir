# Draws the window and the point editor off screen into docs/*.png. It never touches the mouse or the user's settings.
# Usage: powershell -STA -ExecutionPolicy Bypass -File tools/screenshots.ps1 [-OutDir docs] [-AllThemes]
param([string]$OutDir = "$PSScriptRoot/../docs", [switch]$AllThemes)
$ErrorActionPreference = 'Stop'
$hidden = [Reflection.BindingFlags]'Instance, NonPublic, Public'
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path "$PSScriptRoot/../src/Tikir/bin/Release/net48/Tikir.exe"))
$OutDir = (New-Item -ItemType Directory -Force $OutDir).FullName
$app = New-Object Windows.Application
$app.ShutdownMode = 'OnExplicitShutdown'
foreach ($name in 'Dark', 'Controls') {
    # LoadComponent, because PowerShell would store ".Source = ..." as a dictionary entry.
    $uri = [Uri]::new("/Tikir;component/Themes/$name.xaml", [UriKind]::Relative)
    $app.Resources.MergedDictionaries.Add([Windows.Application]::LoadComponent($uri))
}

function Wait-Dispatcher([int]$Milliseconds) {
    $frame = New-Object Windows.Threading.DispatcherFrame
    $timer = New-Object Windows.Threading.DispatcherTimer
    $timer.Interval = [TimeSpan]::FromMilliseconds($Milliseconds)
    $timer.add_Tick({ $timer.Stop(); $frame.Continue = $false }.GetNewClosure())
    $timer.Start()
    [Windows.Threading.Dispatcher]::PushFrame($frame)
}

function Save-Png($Visual, [double]$Width, [double]$Height, [double]$Scale, [string]$Name) {
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap ([int]($Width * $Scale)), ([int]($Height * $Scale)), (96 * $Scale), (96 * $Scale), ([Windows.Media.PixelFormats]::Pbgra32)
    foreach ($layer in $Visual) { $bitmap.Render($layer) }
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = [IO.File]::Create((Join-Path $OutDir $Name))
    $encoder.Save($stream); $stream.Close()
    $Name
}

# A made-up program behind the point editor, so no real desktop ends up in the picture.
function New-Backdrop([double]$Width, [double]$Height) {
    $visual = New-Object Windows.Media.DrawingVisual
    $draw = $visual.RenderOpen()
    $brush = { param($hex) New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($hex)) }
    $box = { param($hex, $x, $y, $w, $h, $r) $draw.DrawRoundedRectangle((& $brush $hex), $null, [Windows.Rect]::new($x, $y, $w, $h), $r, $r) }
    & $box '#5E7C93' 0 0 $Width $Height 0
    & $box '#F4F6F8' 110 90 740 400 10
    & $box '#DDE3E8' 110 90 740 38 10
    foreach ($row in 0..2) { foreach ($column in 0..3) { & $box '#C3CED7' (140 + 175 * $column) (150 + 108 * $row) 155 88 8 } }
    $draw.Close()
    $visual
}

$culture = [Globalization.CultureInfo]
foreach ($shot in @(@('tr', $false), @('tr', $true), @('en', $false), @('en', $true))) {
    $language, $light = $shot
    $file = Join-Path ([IO.Path]::GetTempPath()) "tikir-shot-$PID.json"
    $settings = [Tikir.Core.AppSettings]::CreateDefault($culture::GetCultureInfo($language), $light)
    $window = New-Object Tikir.MainWindow $settings, $file
    $window.WindowStartupLocation = 'Manual'
    $window.Left = -5000; $window.Top = -5000
    $window.ShowActivated = $false; $window.ShowInTaskbar = $false
    $window.Show()
    Wait-Dispatcher 600
    $theme = if ($light) { 'light' } else { 'dark' }
    Save-Png $window $window.ActualWidth $window.ActualHeight 2 "$language-$theme.png"

    if (-not $light -or $AllThemes) {
        $dpi = [Windows.Media.VisualTreeHelper]::GetDpi($window).DpiScaleX
        $area = [Windows.Int32Rect]::new(-20000, -20000, [int](960 * $dpi), [int](540 * $dpi))
        $window.GetType().GetProperty('OverlayArea', $hidden).SetValue($window, $area)
        $window.FindName('PointsOption').IsChecked = $true
        $overlay = $window.GetType().GetProperty('Overlay', $hidden).GetValue($window)
        foreach ($place in @(218, 194), @(393, 302), @(568, 194)) {
            $point = New-Object Tikir.Core.ScreenPoint ([int](-20000 + $place[0] * $dpi)), ([int](-20000 + $place[1] * $dpi))
            [void]$overlay.GetType().GetMethod('AddPoint', $hidden).Invoke($overlay, @($point))
        }
        Wait-Dispatcher 600
        Save-Png @((New-Backdrop 960 540), $overlay) 960 540 1.5 "points-$language$(if ($light) { '-light' }).png"
        $overlay.Close()
        if ($AllThemes) { Wait-Dispatcher 400; Save-Png $window $window.ActualWidth $window.ActualHeight 2 "mode-$language-$theme.png" }
    }
    $window.Close()
    Remove-Item $file -ErrorAction SilentlyContinue
}
