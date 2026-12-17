# Builds the solution and runs every test. Requires the .NET 10 SDK on Windows x64.
param([string]$Configuration = 'Release', [switch]$SkipIntegration)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Run { & dotnet @args; if ($LASTEXITCODE -ne 0) { throw "dotnet $args failed" } }

Run build GameClear.sln -c $Configuration
Run run --project tests/GameClear.UnitTests -c $Configuration --no-build
if (-not $SkipIntegration) { Run run --project tests/GameClear.IntegrationTests -c $Configuration --no-build }
