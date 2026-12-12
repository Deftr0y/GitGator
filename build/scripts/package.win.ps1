# Publishes GitGator for Windows and zips it.
#
#   ./build/scripts/package.win.ps1                    # win-x64, version from VERSION
#   ./build/scripts/package.win.ps1 -Runtime win-arm64
#
# The result is build\GitGator\ (run GitGator.exe) and build\gitgator_<version>.<runtime>.zip.
# Creating an empty "data" folder next to GitGator.exe makes it a portable install that keeps
# its settings there instead of in %APPDATA%\GitGator.

param(
    [string]$Runtime = $(if ($env:RUNTIME) { $env:RUNTIME } else { "win-x64" }),
    [string]$Version = $env:VERSION,
    [switch]$Aot
)

$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
if (-not $Version) { $Version = (Get-Content (Join-Path $root "VERSION") -Raw).Trim() }

$out = Join-Path $root "build\GitGator"
if (Test-Path -LiteralPath (Join-Path $out "data")) {
    throw "Portable data found in $out. Move the portable installation before packaging."
}
if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out -Recurse -Force }

$publishArgs = @(
    "publish", (Join-Path $root "src\GitGator.csproj"),
    "-c", "Release",
    "-r", $Runtime,
    "--self-contained", "true",
    "-o", $out
)
if (-not $Aot) { $publishArgs += "-p:DisableAOT=true" }

dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

Remove-Item -Path (Join-Path $out "*.pdb") -Force -ErrorAction SilentlyContinue

$zip = Join-Path $root "build\gitgator_$Version.$Runtime.zip"
Compress-Archive -Path $out -DestinationPath $zip -Force
Write-Host "Packaged $zip"
