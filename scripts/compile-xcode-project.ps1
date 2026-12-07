. $PSScriptRoot/../test/Scripts.Integration.Test/common.ps1

$ProjectName = "Unity-iPhone"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$XcodeArtifactPath = Join-Path $repoRoot "samples/IntegrationTest/Build"
$ArchivePath = "$XcodeArtifactPath/archive"

MakeExecutable "$XcodeArtifactPath/MapFileParser.sh"
MakeExecutable "$XcodeArtifactPath/sentry-darwin-arm64"
MakeExecutable "$XcodeArtifactPath/sentry-darwin-x64"

If (-not $IsMacOS)
{
    Write-Log "This script should only be run on a MacOS." -ForegroundColor Yellow
}

Write-Host "::group::Building iOS project"
try
{
    xcodebuild `
        -project "$XcodeArtifactPath/$ProjectName.xcodeproj" `
        -scheme "Unity-iPhone" `
        -configuration "Release" `
        -sdk "iphonesimulator" `
        -destination "generic/platform=iOS Simulator" `
        -parallel-testing-enabled YES `
        -derivedDataPath "$ArchivePath/$ProjectName" `
    | Write-Host
}
finally
{
    Write-Host "::endgroup::"
}
