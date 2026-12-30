# Compares the .NET runtime embedded in a self-contained Clypher.exe with the latest
# release of its channel, read from Microsoft's official release metadata.
# Dot-sourced by publish.ps1, which decides whether a stale runtime fails or only warns.

function Test-EmbeddedRuntime {
    <#
    .SYNOPSIS
    Checks whether a self-contained executable embeds the latest .NET runtime of its channel.
    .OUTPUTS
    [pscustomobject] with Status ('UpToDate', 'Outdated' or 'Unknown'), Embedded, Latest and Message.
    #>
    param([Parameter(Mandatory = $true)][string]$ExePath)

    $unknown = { param($message) [pscustomobject]@{ Status = 'Unknown'; Embedded = $null; Latest = $null; Message = $message } }

    if (-not (Test-Path -LiteralPath $ExePath)) {
        return & $unknown "executable not found: $ExePath"
    }

    # The single-file bundle keeps Clypher.deps.json uncompressed: it names the runtime
    # packs actually embedded, whatever SDK is installed on the machine today.
    # Latin-1 maps every byte to one char, so the binary can be searched as text.
    try {
        $text = [System.Text.Encoding]::GetEncoding(28591).GetString([System.IO.File]::ReadAllBytes($ExePath))
    } catch {
        return & $unknown "executable unreadable: $($_.Exception.Message)"
    }
    $pattern = '"runtimepack\.Microsoft\.(?:NETCore|WindowsDesktop)\.App\.Runtime\.win-x64/(\d+\.\d+\.\d+)"'
    $versions = @([regex]::Matches($text, $pattern) | ForEach-Object { [version]$_.Groups[1].Value })
    if ($versions.Count -eq 0) {
        return & $unknown 'no runtime pack version found in the executable'
    }
    $embedded = ($versions | Sort-Object | Select-Object -First 1)
    $channel = "$($embedded.Major).$($embedded.Minor)"

    $url = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/$channel/releases.json"
    try {
        $metadata = Invoke-RestMethod -Uri $url -UseBasicParsing -TimeoutSec 15
        $latest = [version]$metadata.'latest-release'
    } catch {
        return & $unknown "release metadata unavailable ($url): $($_.Exception.Message)"
    }

    if ($embedded -lt $latest) {
        return [pscustomobject]@{ Status = 'Outdated'; Embedded = $embedded; Latest = $latest; Message = "embedded runtime $embedded, latest $channel release is $latest" }
    }
    return [pscustomobject]@{ Status = 'UpToDate'; Embedded = $embedded; Latest = $latest; Message = "embedded runtime $embedded is the latest $channel release" }
}
