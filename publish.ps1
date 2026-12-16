# Windows x64, .NET 10 SDK
[CmdletBinding()]
param([string]$Dotnet = 'dotnet')

$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    & $Dotnet run --project tests -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

    $common = @('publish', 'src', '-c', 'Release', '-r', 'win-x64',
        '-p:PublishSingleFile=true', '-p:DebugType=None', '-p:DebugSymbols=false',
        '-p:IncludeSourceRevisionInInformationalVersion=false')
    & $Dotnet @common --self-contained false -o artifacts/lite
    if ($LASTEXITCODE -ne 0) { throw 'Framework-dependent publish failed.' }
    & $Dotnet @common --self-contained true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o artifacts/full
    if ($LASTEXITCODE -ne 0) { throw 'Self-contained publish failed.' }

    New-Item -ItemType Directory -Path dist -Force | Out-Null
    Copy-Item -LiteralPath artifacts/lite/CodexInputGuard.exe -Destination dist/CodexInputGuard.exe
    Copy-Item -LiteralPath artifacts/full/CodexInputGuard.exe -Destination dist/CodexInputGuard-standalone-x64.exe
    $releaseFiles = @('dist/CodexInputGuard.exe', 'dist/CodexInputGuard-standalone-x64.exe')
    $lines = Get-FileHash -LiteralPath $releaseFiles -Algorithm SHA256 | ForEach-Object {
        '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path -Leaf $_.Path)
    }
    Set-Content -LiteralPath dist/SHA256SUMS.txt -Value $lines -Encoding ascii
    $lines
} finally {
    Pop-Location
}
