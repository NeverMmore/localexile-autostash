# Builds the client half and packs dist\<id>-<version>.zip, the file a release needs.
param([string]$LocalExileDir = $env:LOCALEXILE_DIR)
$ErrorActionPreference = 'Stop'
if (-not $LocalExileDir) { throw 'Give -LocalExileDir, a LocalExile folder with the LECE client extender installed.' }
$root = $PSScriptRoot
$mod = Get-Content (Join-Path $root 'mod.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$dist = Join-Path $root 'dist'
$dir = $LocalExileDir.TrimEnd('\', '/')
dotnet build (Join-Path $root 'Client\autostash.Client.csproj') -c Release --nologo -v q "-p:LocalExileDir=$dir"
if ($LASTEXITCODE -ne 0) { throw 'The client half did not build.' }
New-Item -ItemType Directory -Force $dist | Out-Null
$zip = Join-Path $dist "$($mod.id)-$($mod.version).zip"
if (Test-Path $zip) { Remove-Item $zip }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($file in 'mod.json', 'settings.json', 'Server\AutoStashMod.cs', 'Client\bin\Release\net10.0\autostash.Client.dll', 'README.md', 'LICENSE') {
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, (Join-Path $root $file), (Split-Path $file -Leaf))
    }
}
finally { $archive.Dispose() }
"$zip  SHA-256 $((Get-FileHash $zip -Algorithm SHA256).Hash.ToLower())"
