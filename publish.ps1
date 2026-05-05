<#
.SYNOPSIS
    Publishes Recordiner as a single self-contained .exe ready to share.
.EXAMPLE
    .\publish.ps1                # default: publish\Recordiner-win-x64\Recordiner.exe
    .\publish.ps1 -OpenFolder    # also opens the publish folder in Explorer
#>
[CmdletBinding()]
param(
    [string]$OutDir = "publish\Recordiner-win-x64",
    [switch]$OpenFolder
)

$ErrorActionPreference = "Stop"
Set-Location -Path $PSScriptRoot

if (Test-Path $OutDir) {
    Remove-Item $OutDir -Recurse -Force
}

dotnet publish Recordiner.csproj `
    -c Release `
    -r win-x64 `
    -o $OutDir `
    --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

$exe = Join-Path $OutDir "Recordiner.exe"
if (-not (Test-Path $exe)) { throw "Expected $exe to exist." }

$size = [math]::Round((Get-Item $exe).Length / 1MB, 2)
Write-Host ""
Write-Host "Done. Single-file EXE: $exe ($size MB)" -ForegroundColor Green
Write-Host "Friends only need this one file. No .NET install required." -ForegroundColor DarkGray

if ($OpenFolder) {
    Start-Process explorer.exe -ArgumentList ('/select,"{0}"' -f (Resolve-Path $exe).Path)
}
