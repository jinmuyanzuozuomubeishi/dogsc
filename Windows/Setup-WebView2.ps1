$ErrorActionPreference = 'Stop'
$tools = Join-Path $PSScriptRoot 'tools'
$sdk = Join-Path $tools 'webview2'
New-Item -ItemType Directory -Force $sdk | Out-Null
$archiveFile = Join-Path $tools 'webview2.nupkg'
$hash = '911A472128C82AC8BAA0C486C23342CC9DD6E7DC50D754E676726642CA065C60'
if (-not (Test-Path -LiteralPath $archiveFile) -or (Get-FileHash -LiteralPath $archiveFile).Hash -ne $hash) {
    $pending = "$archiveFile.$([Guid]::NewGuid().ToString('N')).download"
    try {
        $url = 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.3650.58/microsoft.web.webview2.1.0.3650.58.nupkg'
        & curl.exe -fLSs --retry 3 --retry-all-errors --max-time 70 $url -o $pending
        if ($LASTEXITCODE -ne 0 -or (Get-FileHash -LiteralPath $pending).Hash -ne $hash) {
            throw 'WebView2 SDK download or SHA-256 verification failed.'
        }
        Move-Item -LiteralPath $pending -Destination $archiveFile -Force
    } finally {
        if (Test-Path -LiteralPath $pending) { Remove-Item -LiteralPath $pending }
    }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$files = @(
    'lib/net462/Microsoft.Web.WebView2.Core.dll',
    'lib/net462/Microsoft.Web.WebView2.WinForms.dll',
    'build/native/x64/WebView2Loader.dll',
    'LICENSE.txt',
    'NOTICE.txt'
)
$zip = [IO.Compression.ZipFile]::OpenRead($archiveFile)
try {
    foreach ($entry in $files) {
        $file = $zip.GetEntry($entry)
        if (-not $file) { throw "WebView2 file missing: $entry" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($file, (Join-Path $sdk $file.Name), $true)
    }
} finally { $zip.Dispose() }
Write-Output 'WebView2 SDK prepared.'
