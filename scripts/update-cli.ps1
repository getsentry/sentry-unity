# Updates the Sentry CLI that the Editor downloads, for getsentry/github-workflows/updater.
# Actions: get-version, get-repo, set-version <tag>
param(
    [Parameter(Mandatory = $true)][string] $Action,
    [string] $Tag = ''
)

Set-StrictMode -Version latest
$ErrorActionPreference = 'Stop'

$file = "$PSScriptRoot/../src/Sentry.Unity.Editor/SentryCli.cs"
# The CLI shares its repository with other products, so its tags look like cli@4.6.0
$tagPrefix = 'cli@'
$versionPattern = '(?<=internal const string Version = ")[^"]+(?=";)'
$hashPattern = '\["(?<file>sentry-[^"]+\.gz)"\] = "[0-9a-f]{64}"'

function Get-CliVersion
{
    $content = Get-Content $file -Raw
    if ($content -notmatch $versionPattern)
    {
        throw "$file - Failed to find the Sentry CLI version"
    }
    return $Matches[0]
}

switch ($Action)
{
    'get-version'
    {
        "$tagPrefix$(Get-CliVersion)"
    }
    'get-repo'
    {
        'https://github.com/getsentry/toolkit'
    }
    'set-version'
    {
        $version = $Tag -replace "^$tagPrefix", ''
        $specUrl = "https://release-registry.services.sentry.io/apps/sentry/$version"
        Write-Host "Loading $specUrl"
        $spec = Invoke-RestMethod -Uri $specUrl

        $content = Get-Content $file -Raw
        $content = $content -replace $versionPattern, $version
        $content = [regex]::Replace($content, $hashPattern, {
                param($match)
                $archive = $match.Groups['file'].Value
                $hash = $spec.files.$archive.checksums.'sha256-hex'
                if ("$hash" -eq '')
                {
                    throw "$specUrl - Failed to find the SHA-256 hash of $archive"
                }
                "[`"$archive`"] = `"$hash`""
            })
        Set-Content -Path $file -Value $content -NoNewline

        if ((Get-CliVersion) -ne $version)
        {
            throw "$file - Failed to set the Sentry CLI version to $version"
        }
    }
    default
    {
        throw "Unknown action $Action"
    }
}
