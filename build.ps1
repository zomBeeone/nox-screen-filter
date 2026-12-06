# Builds dist\NoxScreenFilter.exe (one file; needs the .NET 10 Desktop Runtime, already on this PC).
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (-not (Test-Path nox.ico)) { & .\make-icon.ps1 }
dotnet publish NoxScreenFilter.csproj -c Release -o dist --nologo
if ($LASTEXITCODE -ne 0) { throw "build failed" }
Write-Host "Built: $(Join-Path $PSScriptRoot 'dist\NoxScreenFilter.exe')"
