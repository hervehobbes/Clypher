# Publish Clypher as a self-contained single-file executable.
# Usage: .\publish.ps1 [-Destination <folder>]  (copies Clypher.exe there after a successful publish)
# Source of truth for the publish flags — the README documents the why, not the how.
#
# Two constraints are load-bearing and must not be "simplified away":
#  - IncludeNativeLibrariesForSelfExtract is mandatory: without it the SQLCipher
#    native libraries are not extracted and the app dies on first database open.
#  - PublishTrimmed is forbidden: incompatible with WPF and Jint's reflection.
#
# PowerShell 5.1 trap: dotnet writes its progress to stderr; with
# $ErrorActionPreference = 'Stop' every such line would become a fatal error and
# kill the script mid-publish for something that is not a failure. We stay on
# 'Continue' — dotnet's EXIT CODE is the only source of truth.
[CmdletBinding()]
param(
    # Folder that receives a copy of the published Clypher.exe; it must already exist.
    [string]$Destination
)

$ErrorActionPreference = "Continue"

$project = Join-Path $PSScriptRoot "Clypher\Clypher.csproj"
$exe = Join-Path $PSScriptRoot "Clypher\bin\Release\net10.0-windows\win-x64\publish\Clypher.exe"
. (Join-Path $PSScriptRoot "outils\Verifier-Runtime.ps1")

if ($Destination -and -not (Test-Path -LiteralPath $Destination -PathType Container)) {
    Write-Host "Destination folder not found: $Destination" -ForegroundColor Red
    exit 1
}

Write-Host "Publishing Clypher (self-contained single file)..."
dotnet publish $project -c Release `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true

if ($LASTEXITCODE -ne 0) {
    Write-Host "dotnet publish FAILED with exit code $LASTEXITCODE - nothing usable was published." -ForegroundColor Red
    exit $LASTEXITCODE
}

if (-not (Test-Path $exe)) {
    Write-Host "dotnet publish reported success but the executable is missing: $exe" -ForegroundColor Red
    exit 1
}

$bytes = (Get-Item $exe).Length
Write-Host ""
Write-Host "Published: $exe"
Write-Host "Size: $bytes bytes ($([math]::Round($bytes / 1MB, 1)) MB)"

# A self-contained executable carries the runtime of the SDK that published it: a runtime
# security update on the machine does not reach it until it is published again.
$runtime = Test-EmbeddedRuntime -ExePath $exe
switch ($runtime.Status) {
    'UpToDate' { Write-Host "Runtime: $($runtime.Message)." -ForegroundColor Green }
    'Outdated' {
        Write-Host "Runtime: OUTDATED - $($runtime.Message)." -ForegroundColor Red
        Write-Host "Install the latest .NET SDK, then run publish.ps1 again." -ForegroundColor Red
        exit 1
    }
    default { Write-Host "Runtime: not verified - $($runtime.Message)." -ForegroundColor Yellow }
}

if ($Destination) {
    $target = Join-Path $Destination "Clypher.exe"
    try {
        Copy-Item -LiteralPath $exe -Destination $target -Force -ErrorAction Stop
    } catch {
        Write-Host "Copy to $target FAILED: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host "Quit the Clypher instance running from $Destination, then run publish.ps1 again." -ForegroundColor Red
        exit 1
    }
    Write-Host "Copied: $target" -ForegroundColor Green
}
