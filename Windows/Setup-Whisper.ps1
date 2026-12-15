param([switch]$RuntimeOnly, [string]$ModelFile)
$ErrorActionPreference = 'Stop'
$toolsDir = Join-Path $PSScriptRoot 'tools'
$runtimeDir = Join-Path $toolsDir 'whisper'
New-Item -ItemType Directory -Force -Path $runtimeDir | Out-Null

function Get-VerifiedFile([string]$Url, [string]$Path, [string]$Hash) {
    if ((Test-Path -LiteralPath $Path) -and (Get-FileHash -LiteralPath $Path).Hash -eq $Hash) { return }
    $pending = "$Path.$([Guid]::NewGuid().ToString('N')).download"
    try {
        & curl.exe -fLSs --retry 3 --retry-all-errors --max-time 600 $Url -o $pending
        if ($LASTEXITCODE -ne 0) { throw 'Download failed.' }
        if ((Get-FileHash -LiteralPath $pending).Hash -ne $Hash) { throw 'SHA-256 mismatch.' }
        Move-Item -LiteralPath $pending -Destination $Path -Force
    } finally {
        if (Test-Path -LiteralPath $pending) { Remove-Item -LiteralPath $pending }
    }
}

if ($RuntimeOnly -or -not (Test-Path -LiteralPath (Join-Path $runtimeDir 'whisper-cli.exe'))) {
    $zip = Join-Path $toolsDir 'whisper-bin-x64.zip'
    Get-VerifiedFile 'https://github.com/ggml-org/whisper.cpp/releases/download/v1.8.4/whisper-bin-x64.zip' $zip '74f973345cb52ef5ba3ec9e7e7af8e48cc8c71722d1528603b80588a11f82e3e'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::OpenRead($zip)
    try {
        foreach ($name in @('whisper-cli.exe', 'whisper.dll', 'ggml.dll', 'ggml-base.dll', 'ggml-cpu.dll')) {
            $entry = $archive.GetEntry("Release/$name")
            if (-not $entry) { throw "Missing runtime file $name." }
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $runtimeDir $name), $true)
        }
    } finally { $archive.Dispose() }
    $license = Join-Path $runtimeDir 'LICENSE.txt'
    & curl.exe -fLSs --retry 3 --retry-all-errors --max-time 60 'https://raw.githubusercontent.com/ggml-org/whisper.cpp/v1.8.4/LICENSE' -o $license
    if ($LASTEXITCODE -ne 0) { throw 'Could not retrieve the upstream runtime license.' }
}
if (-not $RuntimeOnly) {
    $model = Join-Path $toolsDir 'ggml-small.bin'
    $hash = '1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b'
    if ($ModelFile) {
        $source = (Resolve-Path -LiteralPath $ModelFile).Path
        if ($source -eq $model) {
            if ((Get-FileHash -LiteralPath $source).Hash -ne $hash) { throw 'Model SHA-256 mismatch.' }
        } else {
            $pending = "$model.$([Guid]::NewGuid().ToString('N')).copy"
            try {
                Copy-Item -LiteralPath $source -Destination $pending
                if ((Get-FileHash -LiteralPath $pending).Hash -ne $hash) { throw 'Copied model SHA-256 mismatch.' }
                if (Test-Path -LiteralPath $model) {
                    [IO.File]::Replace($pending, $model, [NullString]::Value)
                } else {
                    [IO.File]::Move($pending, $model)
                }
            } finally {
                if (Test-Path -LiteralPath $pending) { Remove-Item -LiteralPath $pending }
            }
        }
    } else {
        Write-Output 'Checking or downloading the multilingual Whisper small model (488 MB).'
        Get-VerifiedFile 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small.bin?download=true' $model $hash
    }
}
Write-Output 'Whisper setup complete.'

