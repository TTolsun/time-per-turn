param([string]$RenderDirectory, [switch]$VerifyScheduler)
$ErrorActionPreference = 'Stop'
$source = Join-Path (Split-Path -Parent $PSScriptRoot) 'windows'
$files = (Get-ChildItem -LiteralPath $source -Filter '*.cs').FullName
$temp = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N')))).FullName
$id = [guid]::NewGuid().ToString('N')
try {
    $test = Join-Path $temp ("$id.exe")
    & "$env:windir\Microsoft.NET\Framework\v4.0.30319\csc.exe" /nologo /main:WindowsTests "/out:$test" "/win32icon:$source\timer.ico" /r:System.Runtime.Serialization.dll $files "$PSScriptRoot\Windows.Tests.cs"
    if ($LASTEXITCODE) { throw 'Test compilation failed.' }
    if ($VerifyScheduler) {
        & $test --verify-scheduler
        if ($LASTEXITCODE) { throw 'Task Scheduler checks failed.' }
    }
    if ($RenderDirectory) {
        & $test ([IO.Directory]::CreateDirectory($RenderDirectory)).FullName
    } else { & $test }
    if ($LASTEXITCODE) { throw 'Windows checks failed.' }
} finally {
    foreach ($name in 'config.json',("$id.exe")) { [IO.File]::Delete((Join-Path $temp $name)) }
    [IO.Directory]::Delete($temp)
}
