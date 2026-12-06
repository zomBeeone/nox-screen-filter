# Builds Nox Screen Filter.
#   .\build.ps1              -> dist\NoxScreenFilter.exe            (small; needs the .NET 10 Desktop Runtime)
#   .\build.ps1 -Standalone  -> also dist\standalone\NoxScreenFilter.exe (about 50 MB; runs on any Windows 10/11 PC)
param([switch]$Standalone)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (-not (Test-Path nox.ico)) { & .\make-icon.ps1 }

dotnet run --project tests\Nox.Tests.csproj
if ($LASTEXITCODE -ne 0) { throw "tests failed" }

dotnet publish NoxScreenFilter.csproj -c Release -o dist --nologo
if ($LASTEXITCODE -ne 0) { throw "build failed" }
Write-Host "Built: $(Join-Path $PSScriptRoot 'dist\NoxScreenFilter.exe')"

if ($Standalone) {
    dotnet publish NoxScreenFilter.csproj -c Release --self-contained true -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true -o dist\standalone --nologo
    if ($LASTEXITCODE -ne 0) { throw "standalone build failed" }
    Write-Host "Built: $(Join-Path $PSScriptRoot 'dist\standalone\NoxScreenFilter.exe')"
}
