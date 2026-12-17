# Produces the two x64 release variants and their SHA-256 checksums in artifacts/.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$out = Join-Path $PSScriptRoot 'artifacts'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item $out -ItemType Directory | Out-Null

function Publish($name, [string[]]$extra) {
    $dir = Join-Path $out "build-$name"
    & dotnet publish src/GameClear.App -c Release -r win-x64 -o $dir -p:PublishSingleFile=true -p:DebugType=none @extra
    if ($LASTEXITCODE -ne 0) { throw "publish $name failed" }
    Copy-Item (Join-Path $dir 'GameClear.exe') (Join-Path $out "GameClear-$name.exe")
    Remove-Item $dir -Recurse -Force
}

Publish 'portable-win-x64' @('--self-contained', 'true', '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true')
Publish 'framework-dependent-win-x64' @('--self-contained', 'false')

Get-ChildItem $out -Filter *.exe | ForEach-Object {
    "{0}  {1}" -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLower(), $_.Name
} | Set-Content (Join-Path $out 'SHA256SUMS.txt')
Get-ChildItem $out | Format-Table Name, Length
