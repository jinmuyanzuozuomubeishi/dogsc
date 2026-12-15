param([switch]$CheckOnly)

$ErrorActionPreference = 'Stop'
$shareRoot = Join-Path $PSScriptRoot 'share'
$packageName = 'DogSC-Windows-MCP-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
$packageRoot = Join-Path $shareRoot $packageName
$zipPath = "$packageRoot.zip"

# Explicit file list excludes recordings, projects, tests and personal settings.
$files = @{
    'bin/DogSC.Mcp.exe' = 'Windows/bin/DogSC.Mcp.exe'
    'MCP-README.md' = 'MCP-README.md'
    'MCP-PARITY-STATUS.md' = 'MCP-PARITY-STATUS.md'
    'MotionTemplates/Title.html' = 'Windows/MotionTemplates/Title.html'
    'bin/Microsoft.Web.WebView2.Core.dll' = 'Windows/bin/Microsoft.Web.WebView2.Core.dll'
    'bin/Microsoft.Web.WebView2.WinForms.dll' = 'Windows/bin/Microsoft.Web.WebView2.WinForms.dll'
    'bin/WebView2Loader.dll' = 'Windows/bin/WebView2Loader.dll'
    'tools/webview2/LICENSE.txt' = 'Windows/tools/webview2/LICENSE.txt'
    'tools/webview2/NOTICE.txt' = 'Windows/tools/webview2/NOTICE.txt'
    'Setup-Whisper.ps1' = 'Windows/Setup-Whisper.ps1'
    'tools/whisper/whisper-cli.exe' = 'Windows/tools/whisper/whisper-cli.exe'
    'tools/whisper/whisper.dll' = 'Windows/tools/whisper/whisper.dll'
    'tools/whisper/ggml.dll' = 'Windows/tools/whisper/ggml.dll'
    'tools/whisper/ggml-base.dll' = 'Windows/tools/whisper/ggml-base.dll'
    'tools/whisper/ggml-cpu.dll' = 'Windows/tools/whisper/ggml-cpu.dll'
    'tools/whisper/LICENSE.txt' = 'Windows/tools/whisper/LICENSE.txt'
    'bin/DogSC.Windows.exe' = 'Windows/bin/DogSC.Windows.exe'
    'bin/DogSC.Windows.exe.config' = 'Windows/bin/DogSC.Windows.exe.config'
    'Editor.xaml' = 'Windows/Editor.xaml'
    'EditorTheme.xaml' = 'Windows/EditorTheme.xaml'
    'version.txt' = 'Windows/version.txt'
    'README.md' = 'Windows/README.md'
    'Trial-README.txt' = 'README.txt'
    'tools/ffmpeg.exe' = 'Windows/tools/ffmpeg.exe'
    'tools/ffprobe.exe' = 'Windows/tools/ffprobe.exe'
    'tools/FFmpeg-LICENSE.txt' = 'Windows/tools/FFmpeg-LICENSE.txt'
    'tools/FFmpeg-README.txt' = 'Windows/tools/FFmpeg-README.txt'
    '../docs/third-party/FFmpeg-SOURCE.txt' = 'Windows/tools/FFmpeg-SOURCE.txt'
    '../THIRD_PARTY_NOTICES.md' = 'THIRD_PARTY_NOTICES.md'
    '../LICENSE' = 'LICENSE'
    '../Resources/Onboarding/SoftLight.png' = 'Resources/Onboarding/SoftLight.png'
    '../Resources/Onboarding/SOURCE.json' = 'Resources/Onboarding/SOURCE.json'
}
foreach ($entry in $files.GetEnumerator()) {
    $source = Join-Path $PSScriptRoot $entry.Key
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "缺少打包文件：$source" }
}
$fontSource = Join-Path $PSScriptRoot '../Resources/Fonts'
$fonts = @(Get-ChildItem -LiteralPath $fontSource -File)
if (-not ($fonts | Where-Object Extension -in '.ttf','.otf') -or
    -not (Test-Path -LiteralPath (Join-Path $fontSource 'LICENSE.txt') -PathType Leaf)) {
    throw '缺少字体或字体许可证。'
}
if ($CheckOnly) {
    Write-Output "PASS: $($files.Count) payload files and $($fonts.Count) font files found. No package was created."
    return
}
if ((Test-Path -LiteralPath $packageRoot) -or (Test-Path -LiteralPath $zipPath)) {
    throw '同名体验包已存在，请稍后重试。'
}
New-Item -ItemType Directory -Path $packageRoot | Out-Null
foreach ($entry in $files.GetEnumerator()) {
    $destination = Join-Path $packageRoot $entry.Value
    New-Item -ItemType Directory -Force -Path (Split-Path $destination) | Out-Null
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $entry.Key) -Destination $destination
}
$fontDestination = Join-Path $packageRoot 'Resources/Fonts'
New-Item -ItemType Directory -Force -Path $fontDestination | Out-Null
$fonts | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination $fontDestination
}
@'
@echo off
start "" "%~dp0Windows\bin\DogSC.Windows.exe"
'@ | Set-Content -LiteralPath (Join-Path $packageRoot 'Start-DogSC.cmd') -Encoding ASCII
Compress-Archive -LiteralPath $packageRoot -DestinationPath $zipPath -CompressionLevel Optimal
$packageRoot | Set-Content -LiteralPath (Join-Path $shareRoot 'latest-package-path.txt') -Encoding UTF8
Write-Output "Package: $zipPath"
