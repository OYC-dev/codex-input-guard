# Windows, .NET 10 SDK
[CmdletBinding()]
param([string]$Dotnet = 'dotnet', [string]$OutputDirectory = 'dist')

$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    & $Dotnet run --project tests -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }

    $common = @('publish', 'src', '-c', 'Release',
        '-p:PublishSingleFile=true', '-p:DebugType=None', '-p:DebugSymbols=false',
        '-p:IncludeSourceRevisionInInformationalVersion=false')
    & $Dotnet @common -r win-x64 --self-contained false -o artifacts/lite
    if ($LASTEXITCODE -ne 0) { throw 'Framework-dependent publish failed.' }
    $packages = [ordered]@{ 'CodexInputGuard.exe' = 'artifacts/lite/CodexInputGuard.exe' }
    foreach ($arch in @('x64', 'arm64', 'x86')) {
        & $Dotnet @common -r "win-$arch" --self-contained true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o "artifacts/$arch"
        if ($LASTEXITCODE -ne 0) { throw "Self-contained publish failed for $arch." }
        $packages["CodexInputGuard-standalone-$arch.exe"] = "artifacts/$arch/CodexInputGuard.exe"
    }

    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    $releaseFiles = foreach ($name in $packages.Keys) {
        $file = Join-Path $OutputDirectory $name
        Copy-Item -LiteralPath $packages[$name] -Destination $file
        $file
    }
    $lines = Get-FileHash -LiteralPath $releaseFiles -Algorithm SHA256 | ForEach-Object {
        '{0}  {1}' -f $_.Hash.ToLowerInvariant(), (Split-Path -Leaf $_.Path)
    }
    Set-Content -LiteralPath (Join-Path $OutputDirectory 'SHA256SUMS.txt') -Value $lines -Encoding ascii
    $lines
} finally {
    Pop-Location
}
