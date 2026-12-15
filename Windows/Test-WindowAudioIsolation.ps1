$ErrorActionPreference = 'Stop'
$wave = Join-Path ([IO.Path]::GetTempPath()) ('dogsc-isolation-' + [Guid]::NewGuid().ToString('N') + '.wav')
$player = $null
try {
    & (Join-Path $PSScriptRoot 'tools/ffmpeg.exe') -v error -n -f lavfi -i 'sine=frequency=997:sample_rate=44100:duration=1' -af 'volume=0.24' -c:a pcm_s16le $wave
    if ($LASTEXITCODE -ne 0) { throw 'Could not create the independent test signal.' }
    $player = Start-Job -ArgumentList $wave -ScriptBlock {
        param($path)
        $tone = [System.Media.SoundPlayer]::new($path)
        $tone.Load()
        $tone.PlayLooping()
        'playing'
        Start-Sleep -Seconds 120
        $tone.Dispose()
    }
    $ready = $false
    for ($attempt = 0; $attempt -lt 25 -and !$ready; $attempt++) {
        Start-Sleep -Milliseconds 200
        $ready = (Receive-Job $player) -eq 'playing'
    }
    if (!$ready) { throw 'The independent audio process did not start.' }
    foreach ($mode in 'system', 'window') {
        $process = Start-Process (Join-Path $PSScriptRoot 'bin/DogSC.Windows.exe') -WindowStyle Hidden -ArgumentList "--$mode-audio-recording-test", '--verify-audio-isolation' -Wait -PassThru
        Get-Content (Join-Path $PSScriptRoot "bin/$mode-audio-recording-results.txt")
        if ($process.ExitCode -ne 0) { throw "Audio isolation test failed for scope $mode." }
    }
} finally {
    if ($player) {
        Stop-Job $player
        Remove-Job $player
    }
    if (Test-Path -LiteralPath $wave) { Remove-Item -LiteralPath $wave }
}
