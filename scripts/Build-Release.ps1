param([string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'dist'))

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$destination = [IO.Directory]::CreateDirectory($OutputDirectory).FullName

function Write-Package([string]$name, [string]$root, [string[]]$files) {
    $path = Join-Path $destination $name
    $temp = Join-Path $destination ([guid]::NewGuid().ToString() + '.tmp')
    try {
        $archive = [IO.Compression.ZipFile]::Open($temp, 'Create')
        try {
            foreach ($file in $files) {
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
                    $archive, (Join-Path $root $file), $file, 'Optimal')
            }
        } finally { $archive.Dispose() }
        Move-Item -LiteralPath $temp -Destination $path -Force
        Get-Item -LiteralPath $path
    } finally { if ([IO.File]::Exists($temp)) { [IO.File]::Delete($temp) } }
}

$repo = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$windows = Join-Path $repo 'windows'
$files = (Get-ChildItem -LiteralPath $windows -Filter '*.cs').FullName
$exe = Join-Path $destination 'TimePerTurn.exe'
& $compiler /nologo /target:winexe /optimize+ /platform:anycpu "/win32icon:$windows\timer.ico" "/out:$exe" /r:System.Runtime.Serialization.dll $files
if ($LASTEXITCODE) { throw 'Windows compilation failed.' }
Get-Item -LiteralPath $exe
$extensionRoot = Join-Path $repo 'chrome-extension'
$files = @(Get-ChildItem -LiteralPath $extensionRoot -File -Recurse | ForEach-Object {
    $_.FullName.Substring($extensionRoot.Length + 1).Replace('\', '/')
})
Write-Package 'time-per-turn-Chrome.zip' $extensionRoot $files
