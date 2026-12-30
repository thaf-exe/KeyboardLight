<#
Builds the download for other people: a zip with the app, everything it needs and the installer.
Run by GitHub Actions for each version tag, and usable locally. Prints the path of the zip.
#>
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'artifacts'
$stage = Join-Path $out 'KeyboardLight'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
dotnet publish (Join-Path $root 'src\KeyboardLight.App') -c Release -r win-x64 --self-contained true -o (Join-Path $stage 'app') -v q --nologo
if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
New-Item -ItemType Directory (Join-Path $stage 'tools') | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'Install.ps1') (Join-Path $stage 'tools')
Copy-Item (Join-Path $root 'Install.cmd') $stage
$license = Join-Path $root 'LICENSE'
if (Test-Path $license) { Copy-Item $license $stage }
$zip = Join-Path $out 'KeyboardLight.zip'
Compress-Archive $stage $zip -Force
$zip
