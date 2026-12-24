# Draws the window off screen into docs/*.png. It never touches the mouse or the user's settings.
# Usage: powershell -STA -ExecutionPolicy Bypass -File tools/screenshots.ps1 [-OutDir docs]
param([string]$OutDir = "$PSScriptRoot/../docs")
$ErrorActionPreference = 'Stop'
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
    $scale = 2
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap ([int]($window.ActualWidth * $scale)), ([int]($window.ActualHeight * $scale)), (96 * $scale), (96 * $scale), ([Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($window)
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $name = "$language-$(if ($light) { 'light' } else { 'dark' }).png"
    $stream = [IO.File]::Create((Join-Path $OutDir $name))
    $encoder.Save($stream); $stream.Close()
    $window.Close()
    Remove-Item $file -ErrorAction SilentlyContinue
    $name
}
