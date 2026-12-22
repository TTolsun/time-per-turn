# Launch the standalone Windows application and test the extracted Chrome extension.
param([string]$PackageDirectory = (Join-Path $PSScriptRoot '..\dist'), [switch]$WindowsOnly)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$testRoot = Join-Path ([IO.Path]::GetTempPath()) ('time-per-turn ' + [guid]::NewGuid().ToString('N'))
$windows = Join-Path $testRoot 'Windows'
$extension = Join-Path $testRoot 'Chrome'
$oldExtension = $env:TIMER_EXTENSION_DIR

function Test-ExeLaunch {
    [void][IO.Directory]::CreateDirectory($windows)
    $path = Join-Path $windows 'TimePerTurn.exe'
    Copy-Item -LiteralPath (Join-Path $PackageDirectory 'TimePerTurn.exe') -Destination $path
    $process = Start-Process -FilePath $path -WorkingDirectory $windows -PassThru
    try {
        $deadline = [datetime]::UtcNow.AddSeconds(20)
        do {
            Start-Sleep -Milliseconds 150
            $process.Refresh()
            if ($process.HasExited) { throw 'EXE exited before showing the timer.' }
            if ([datetime]::UtcNow -ge $deadline) { throw "Unexpected window: $($process.MainWindowTitle)" }
        } until ($process.MainWindowTitle.EndsWith(' · Speaker 1 · Time per Turn') -and $process.Responding)
        if (-not $process.CloseMainWindow() -or -not $process.WaitForExit(8000) -or $process.ExitCode) {
            throw 'EXE did not close cleanly.'
        }
    } finally {
        if (-not $process.HasExited) { $process.Kill(); [void]$process.WaitForExit(5000) }
        $process.Dispose()
    }
}
try {
    Test-ExeLaunch
    Write-Host 'Standalone EXE launched and closed.'
    if ($WindowsOnly) { return }
    if (-not $env:CHROME_FOR_TESTING) { throw 'Set CHROME_FOR_TESTING to the Chrome for Testing executable.' }
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $PackageDirectory 'time-per-turn-Chrome.zip'), $extension)
    $manifest = Get-Content -LiteralPath (Join-Path $extension 'manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($manifest.name -cne 'Time per Turn') { throw 'Unexpected extension display name.' }
    $env:TIMER_EXTENSION_DIR = $extension
    & node --test (Join-Path $PSScriptRoot 'chrome-model.test.mjs') (Join-Path $PSScriptRoot 'chrome-ui.test.mjs')
    if ($LASTEXITCODE -ne 0) { throw 'Packaged extension tests failed.' }
} finally {
    $env:TIMER_EXTENSION_DIR = $oldExtension
    if ([IO.Directory]::Exists($testRoot)) {
        $actual = (Resolve-Path -LiteralPath $testRoot).Path
        if ($actual -eq $testRoot -and [IO.Path]::GetDirectoryName($actual) -eq [IO.Path]::GetTempPath().TrimEnd('\')) {
            Remove-Item -LiteralPath $actual -Recurse -Force
        }
    }
}
