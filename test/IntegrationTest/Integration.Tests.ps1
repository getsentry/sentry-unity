#!/usr/bin/env pwsh
#
# Integration tests for Sentry Unity SDK
#
# Environment variables:
#   SENTRY_TEST_PLATFORM: target platform (Android, Desktop, iOS, WebGL, Xbox)
#   SENTRY_DSN: test DSN
#   SENTRY_AUTH_TOKEN: authentication token for Sentry API
#
#   SENTRY_TEST_APP: path to the test app (APK, executable, .app bundle, WebGL build directory,
#                    or Xbox packaged build directory containing a .xvc)
#   SENTRY_TEST_SCRIPTING_BACKEND: set to "mono" for a Mono player; empty means IL2CPP
#   SENTRY_TEST_INIT_TYPE: set to "buildtime" for a build that initializes the native SDK from options
#                          written at build time; empty means runtime initialization
#
# Platform-specific environment variables:
#   iOS:     SENTRY_IOS_VERSION - iOS simulator version (e.g. "18.5" or "latest")
#   Xbox:    XBCONNECT_TARGET - Xbox devkit IP address

Set-StrictMode -Version latest
$ErrorActionPreference = "Stop"

# Import app-runner modules
. $PSScriptRoot/../../modules/app-runner/import-modules.ps1

# Import shared test cases and utility functions
. $PSScriptRoot/CommonTestCases.ps1

BeforeAll {
    # Build app arguments for a given test action
    function Get-AppArguments {
        param([string]$Action)

        switch ($script:Platform) {
            "Android" { return @("-e", "test", $Action) }
            "Desktop" { return @("--test", $Action, "-logFile", "-") }
            "iOS"     { return @("--test", $Action) }
            "Xbox"    { return @("--test", $Action) }
        }
    }

    # Retrieve the integration test log file from Xbox and attach it to the run result.
    # The Unity app writes to D:\Logs\UnityIntegrationTest.log on Xbox (UNITY_GAMECORE).
    function Get-XboxLogOutput {
        param(
            [Parameter(Mandatory=$true)]
            $RunResult,

            [Parameter(Mandatory=$true)]
            [string]$Action
        )

        $logFileName = "UnityIntegrationTest.log"
        $logLocalDir = "$PSScriptRoot/results/xbox-logs/$Action"
        New-Item -ItemType Directory -Path $logLocalDir -Force | Out-Null

        try {
            Copy-DeviceItem -DevicePath "D:\Logs\$logFileName" -Destination $logLocalDir
        } catch {
            throw "Failed to retrieve Xbox log file (D:\Logs\$logFileName): $_"
        }

        $localFile = Join-Path $logLocalDir $logFileName
        $logContent = Get-Content $localFile -ErrorAction SilentlyContinue
        if (-not $logContent -or $logContent.Count -eq 0) {
            $localFiles = Get-ChildItem -Path $logLocalDir -ErrorAction SilentlyContinue
            $localContents = if ($localFiles) { ($localFiles | ForEach-Object { $_.Name }) -join ", " } else { "(empty — D:\Logs\ likely did not exist on device)" }
            throw "Xbox log file was empty or missing (D:\Logs\$logFileName). Copied directory contains: $localContents"
        }

        Write-Host "Retrieved log file from Xbox ($($logContent.Count) lines)" -ForegroundColor Green

        $RunResult.Output = $logContent
        return $RunResult
    }

    # Run a WebGL test action via headless Chrome
    function Invoke-WebGLTestAction {
        param (
            [Parameter(Mandatory=$true)]
            [string]$Action
        )

        $serverScript = Join-Path $PSScriptRoot "webgl-server.py"
        $buildPath = $env:SENTRY_TEST_APP
        $timeoutSeconds = 120

        $process = Start-Process -FilePath "python3" `
            -ArgumentList @($serverScript, $buildPath, $Action, $timeoutSeconds) `
            -NoNewWindow -PassThru -RedirectStandardOutput "$PSScriptRoot/results/${Action}-stdout.txt" `
            -RedirectStandardError "$PSScriptRoot/results/${Action}-stderr.txt"

        $process | Wait-Process -Timeout ($timeoutSeconds + 30) -ErrorAction SilentlyContinue

        $exitCode = $process.ExitCode
        $stdoutContent = Get-Content "$PSScriptRoot/results/${Action}-stdout.txt" -Raw -ErrorAction SilentlyContinue
        $stderrContent = Get-Content "$PSScriptRoot/results/${Action}-stderr.txt" -Raw -ErrorAction SilentlyContinue

        # Parse the JSON array of console lines from stdout
        $output = @()
        if ($stdoutContent) {
            try {
                $output = $stdoutContent | ConvertFrom-Json
            }
            catch {
                Write-Host "Failed to parse webgl-server.py output as JSON: $_"
                Write-Host "Raw stdout: $stdoutContent"
                $output = @($stdoutContent)
            }
        }

        if ($stderrContent) {
            Write-Host "::group::Server stderr ($Action)"
            Write-Host $stderrContent
            Write-Host "::endgroup::"
        }

        $runResult = [PSCustomObject]@{
            Output = $output
            ExitCode = $exitCode
        }

        # Save result to JSON file
        $runResult | ConvertTo-Json -Depth 5 | Out-File -FilePath (Get-OutputFilePath "${Action}-result.json")

        # Print app output so it's visible in CI logs
        Write-Host "::group::Browser console output ($Action)"
        $runResult.Output | ForEach-Object { Write-Host $_ }
        Write-Host "::endgroup::"

        if ($exitCode -ne 0) {
            Write-Warning "WebGL test action '$Action' did not complete (exit code: $exitCode)"
        }

        return $runResult
    }

    # Read a property that may be missing from the fetched event. StrictMode turns a missing property
    # into a terminating error, which is the last thing we want while diagnosing a failure.
    function Get-EventProperty {
        param($Object, [string]$Name)

        if ($null -eq $Object) {
            return $null
        }

        $property = $Object.PSObject.Properties[$Name]
        if ($null -eq $property) {
            return $null
        }

        return $property.Value
    }

    # Same, for properties holding a list. Going through @() directly would turn an absent list into a
    # single-element array holding $null, making a missing stack trace look like one blank frame.
    function Get-EventList {
        param($Object, [string]$Name)

        $value = Get-EventProperty $Object $Name
        if ($null -eq $value) {
            return @()
        }

        return @($value)
    }

    # Dumps what is needed to tell a symbolication problem apart from a capture problem: the frames as
    # Sentry stored them, and any SDK warning the app logged on the way. Written as a collapsed group so
    # it stays out of the way until a test actually fails.
    function Write-EventDiagnostics {
        param($SentryEvent, $RunResult, [string]$Action)

        Write-Host "::group::Event diagnostics ($Action)"
        try {
            if ($null -eq $SentryEvent) {
                Write-Host "No event was fetched from Sentry."
            }
            else {
                $eventId = Get-EventProperty $SentryEvent 'id'
                Write-Host "Event $eventId - full JSON in the test results artifact under results/event-$eventId.json"

                $exception = @(Get-EventList (Get-EventProperty $SentryEvent 'exception') 'values') | Select-Object -First 1
                $frames = @(Get-EventList (Get-EventProperty $exception 'stacktrace') 'frames')

                if ($frames.Count -eq 0) {
                    Write-Host "The event carries no exception stack trace frames."
                }
                else {
                    Write-Host "Stack trace frames ($($frames.Count), caller first). An empty Line/AbsPath with an empty"
                    Write-Host "InstrAddr means the SDK never attached native addresses; with one it means symbolication failed."
                    $frames | ForEach-Object {
                        [PSCustomObject]@{
                            Module       = Get-EventProperty $_ 'module'
                            Function     = Get-EventProperty $_ 'function'
                            Line         = Get-EventProperty $_ 'lineNo'
                            AbsPath      = Get-EventProperty $_ 'absPath'
                            InstrAddr    = Get-EventProperty $_ 'instructionAddr'
                            Symbolicator = Get-EventProperty $_ 'symbolicatorStatus'
                        }
                    } | Format-Table -AutoSize | Out-String -Width 400 | Write-Host

                    $images = @(Get-EventList (Get-EventProperty $SentryEvent 'debugmeta') 'images')
                    Write-Host "Debug images attached to the event: $($images.Count)"
                }
            }

            $output = if ($null -eq $RunResult) { @() } else { @($RunResult.Output) }
            $sdkDiagnostics = @($output | Where-Object { $_ -match 'Sentry \((Warning|Error)\)' })
            if ($sdkDiagnostics.Count -eq 0) {
                Write-Host "The app logged no SDK warnings or errors."
            }
            else {
                Write-Host "SDK warnings and errors the app logged ($($sdkDiagnostics.Count)):"
                $sdkDiagnostics | ForEach-Object { Write-Host "  $_" }
            }
        }
        finally {
            Write-Host "::endgroup::"
        }
    }

    # A launch that hangs before the Unity engine starts logs no Unity line, and app-runner force-stops it
    # after the run timeout. Relaunch once per run. After a second such launch, stop launching: each one
    # costs the full run timeout and the job would time out instead of reporting the failure.
    function Invoke-App {
        param([string]$Action)

        if ($script:AndroidUninitialisedLaunches -ge 2) {
            throw "Not launching ${Action}: the Android app already failed to initialise twice."
        }

        $runResult = Invoke-DeviceApp -ExecutablePath $script:ExecutablePath -Arguments (Get-AppArguments -Action $Action)

        if ($script:Platform -eq "Android" -and -not (Test-AndroidAppInitialised $runResult)) {
            $script:AndroidUninitialisedLaunches++
            Write-Host "::group::App output ($Action, never initialised)"
            $runResult.Output | ForEach-Object { Write-Host $_ }
            Write-Host "::endgroup::"

            if ($script:AndroidUninitialisedLaunches -eq 1) {
                Write-Host "::warning::Android app never initialised on ${Action}, relaunching (1/1)"
                return Invoke-App -Action $Action
            }
        }

        return $runResult
    }

    function Test-AndroidAppInitialised {
        param($RunResult)

        return [bool]($RunResult.Output | Where-Object { $_ -match 'EVENT_CAPTURED:|\s[VDIWEF] Unity\s*:' })
    }

    # Run integration test action
    function Invoke-TestAction {
        param (
            [Parameter(Mandatory=$true)]
            [string]$Action
        )

        Write-Host "Running $Action..."

        if ($script:Platform -eq "WebGL") {
            return Invoke-WebGLTestAction -Action $Action
        }

        $runResult = Invoke-App -Action $Action

        # On Xbox, console output is not available in non-development builds.
        # Retrieve the log file the app writes directly to disk.
        if ($script:Platform -eq "Xbox") {
            $runResult = Get-XboxLogOutput -RunResult $runResult -Action $Action
        }

        # Save result to JSON file
        $runResult | ConvertTo-Json -Depth 5 | Out-File -FilePath (Get-OutputFilePath "${Action}-result.json")

        # Launch app again to ensure crash report is sent
        if ($Action -eq "crash-capture") {
            Write-Host "Running crash-send to ensure crash report is sent..."

            $sendResult = Invoke-App -Action "crash-send"

            if ($script:Platform -eq "Xbox") {
                $sendResult = Get-XboxLogOutput -RunResult $sendResult -Action "crash-send"
            }

            # Save crash-send result to JSON for debugging
            $sendResult | ConvertTo-Json -Depth 5 | Out-File -FilePath (Get-OutputFilePath "crash-send-result.json")

            # Print crash-send output
            Write-Host "::group::App output (crash-send)"
            $sendResult.Output | ForEach-Object { Write-Host $_ }
            Write-Host "::endgroup::"

            # Attach to runResult for test access
            $runResult | Add-Member -NotePropertyName "CrashSendOutput" -NotePropertyValue $sendResult.Output
        }

        # A shutdown flush that times out leaves the event in the offline cache until the next launch.
        # Relaunch once per job; a second timeout points at the SDK rather than a slow first request.
        if ($Action -ne "crash-capture" -and ($runResult.Output -match "Timeout when trying to flush queue")) {
            if ($script:FlushTimeoutRelaunched) {
                Write-Host "::warning::$Action quit before the SDK flushed its queue again (signature: shutdown-flush-timeout). Not relaunching a second time, its event may stay in the offline cache."
            }
            else {
                $script:FlushTimeoutRelaunched = $true
                Write-Host "::warning::$Action quit before the SDK flushed its queue (signature: shutdown-flush-timeout). Relaunching with crash-send to send the cached envelopes."

                # crash-send starts the SDK, which sends the cached envelopes, and flushes before quitting.
                # This launch doesn't count against the Android relaunch-once limit of the test's own launches.
                $uninitialisedLaunches = $script:AndroidUninitialisedLaunches
                try {
                    $resendResult = Invoke-App -Action "crash-send"
                }
                finally {
                    $script:AndroidUninitialisedLaunches = $uninitialisedLaunches
                }
                if ($script:Platform -eq "Xbox") {
                    $resendResult = Get-XboxLogOutput -RunResult $resendResult -Action "crash-send"
                }

                $resendResult | ConvertTo-Json -Depth 5 | Out-File -FilePath (Get-OutputFilePath "crash-send-after-$Action-result.json")
                Write-Host "::group::App output (crash-send after $Action)"
                $resendResult.Output | ForEach-Object { Write-Host $_ }
                Write-Host "::endgroup::"
            }
        }

        # Print app output so it's visible in CI logs
        Write-Host "::group::App output ($Action)"
        $runResult.Output | ForEach-Object { Write-Host $_ }
        Write-Host "::endgroup::"

        # sentry-cocoa sends the crash report on crash-send and deletes the envelope if sentry.io answers with a 5xx. Rerun once per job.
        $ingest5xx = $Action -eq "crash-capture" -and [bool]($sendResult.Output -match "Received response status code: 5\d\d")
        if ($ingest5xx -and $script:Ingest5xxRetried) {
            Write-Host "::warning::sentry.io answered the crash report with a 5xx again (signature: ingest-5xx). Not running $Action a third time."
        }
        elseif ($ingest5xx) {
            $script:Ingest5xxRetried = $true
            Write-Host "::warning::sentry.io answered the crash report with a 5xx and the SDK dropped it (signature: ingest-5xx). Running $Action again."
            return Invoke-TestAction -Action $Action
        }

        return $runResult
    }

    $script:Ingest5xxRetried = $false
    $script:FlushTimeoutRelaunched = $false
    $script:AndroidUninitialisedLaunches = 0

    $script:Platform = $env:SENTRY_TEST_PLATFORM
    if ([string]::IsNullOrEmpty($script:Platform)) {
        throw "SENTRY_TEST_PLATFORM environment variable is not set. Expected: Android, Desktop, iOS, WebGL, or Xbox"
    }

    # Validate common environment
    if ([string]::IsNullOrEmpty($env:SENTRY_DSN)) {
        throw "SENTRY_DSN environment variable is not set."
    }
    if ([string]::IsNullOrEmpty($env:SENTRY_AUTH_TOKEN)) {
        throw "SENTRY_AUTH_TOKEN environment variable is not set."
    }
    if ([string]::IsNullOrEmpty($env:SENTRY_TEST_APP)) {
        throw "SENTRY_TEST_APP environment variable is not set."
    }
    if (-not (Test-Path $env:SENTRY_TEST_APP)) {
        throw "App not found at: $env:SENTRY_TEST_APP"
    }

    # Platform-specific device setup
    switch ($script:Platform) {
        "Android" {
            $script:PackageName = "io.sentry.unity.integrationtest"

            Connect-Device -Platform "Adb"
            Install-DeviceApp -Path $env:SENTRY_TEST_APP

            # Detect the launcher activity from the installed package
            $dumpOutput = & adb shell dumpsys package $script:PackageName 2>&1 | Out-String
            if ($dumpOutput -match "com.unity3d.player.UnityPlayerGameActivity") {
                $script:ExecutablePath = "$($script:PackageName)/com.unity3d.player.UnityPlayerGameActivity"
            } else {
                $script:ExecutablePath = "$($script:PackageName)/com.unity3d.player.UnityPlayerActivity"
            }
            Write-Host "Detected activity: $($script:ExecutablePath)"
        }
        "Desktop" {
            $script:ExecutablePath = $env:SENTRY_TEST_APP
            Connect-Device -Platform "Local"
        }
        "iOS" {
            if ([string]::IsNullOrEmpty($env:SENTRY_IOS_VERSION)) {
                throw "SENTRY_IOS_VERSION environment variable is not set."
            }

            $script:ExecutablePath = "com.DefaultCompany.IntegrationTest"

            $target = $env:SENTRY_IOS_VERSION
            # Convert bare version numbers (e.g. "18.5") to "iOS 18.5" format expected by iOSSimulatorProvider
            if ($target -match '^\d+\.\d+$') {
                $target = "iOS $target"
            }
            Connect-Device -Platform "iOSSimulator" -Target $target
            Install-DeviceApp -Path $env:SENTRY_TEST_APP
        }
        "Xbox" {
            if ([string]::IsNullOrEmpty($env:XBCONNECT_TARGET)) {
                throw "XBCONNECT_TARGET environment variable is not set."
            }

            Connect-Device -Platform "Xbox" -Target $env:XBCONNECT_TARGET

            $xvcFile = Get-ChildItem -Path $env:SENTRY_TEST_APP -Filter "*.xvc" | Select-Object -First 1
            if (-not $xvcFile) {
                throw "No .xvc found in SENTRY_TEST_APP: $env:SENTRY_TEST_APP"
            }
            Install-DeviceApp -Path $xvcFile.FullName
            $script:ExecutablePath = Get-PackageAumid -PackagePath $env:SENTRY_TEST_APP
            Write-Host "Using AUMID: $($script:ExecutablePath)"
        }
        "WebGL" {
        }
        default {
            throw "Unknown platform: $($script:Platform). Expected: Android, Desktop, iOS, WebGL, or Xbox"
        }
    }

    # Create directory for the test results
    New-Item -ItemType Directory -Path "$PSScriptRoot/results/" -ErrorAction Continue 2>&1 | Out-Null
    Set-OutputDir -Path "$PSScriptRoot/results/"

    # Initialize test parameters
    $script:TestSetup = [PSCustomObject]@{
        Platform = $script:Platform
        UnityVersion = $env:SENTRY_TEST_UNITY_VERSION
        Dsn = $env:SENTRY_DSN
        AuthToken = $env:SENTRY_AUTH_TOKEN
    }

    Connect-SentryApi `
        -ApiToken $script:TestSetup.AuthToken `
        -DSN $script:TestSetup.Dsn
}


AfterAll {
    Disconnect-SentryApi
    if ($script:Platform -ne "WebGL") {
        Disconnect-Device
    }
}


Describe "Unity $($env:SENTRY_TEST_PLATFORM) Integration Tests" {

    Context "Message Capture" {
        BeforeAll {
            $script:runEvent = $null
            $script:runResult = Invoke-TestAction -Action "message-capture"

            $eventId = Get-EventIds -AppOutput $script:runResult.Output -ExpectedCount 1
            if ($eventId) {
                Write-Host "::group::Getting event content"
                $script:runEvent = Get-SentryTestEvent -EventId "$eventId"
                Write-Host "::endgroup::"
            }

            Write-EventDiagnostics -SentryEvent $script:runEvent -RunResult $script:runResult -Action "message-capture"
        }

        It "<Name>" -ForEach $CommonTestCases {
            & $testBlock -SentryEvent $runEvent -TestType "message-capture" -RunResult $runResult -TestSetup $script:TestSetup
        }

        It "Has message level info" {
            ($runEvent.tags | Where-Object { $_.key -eq "level" }).value | Should -Be "info"
        }

        It "Has message content" {
            $runEvent.title | Should -Not -BeNullOrEmpty
        }
    }

    Context "Exception Capture" {
        BeforeAll {
            $script:runEvent = $null
            $script:runResult = Invoke-TestAction -Action "exception-capture"

            $eventId = Get-EventIds -AppOutput $script:runResult.Output -ExpectedCount 1
            if ($eventId) {
                Write-Host "::group::Getting event content"
                $script:runEvent = Get-SentryTestEvent -EventId "$eventId"
                Write-Host "::endgroup::"
            }

            Write-EventDiagnostics -SentryEvent $script:runEvent -RunResult $script:runResult -Action "exception-capture"
        }

        It "<Name>" -ForEach $CommonTestCases {
            & $testBlock -SentryEvent $runEvent -TestType "exception-capture" -RunResult $runResult -TestSetup $script:TestSetup
        }

        It "Has exception information" {
            $runEvent.exception | Should -Not -BeNullOrEmpty
            $runEvent.exception.values | Should -Not -BeNullOrEmpty
        }

        It "Has exception with stacktrace" {
            $exception = $runEvent.exception.values[0]
            $exception | Should -Not -BeNullOrEmpty
            $exception.type | Should -Not -BeNullOrEmpty
            $exception.stacktrace | Should -Not -BeNullOrEmpty
        }

        It "Resolves the throw frame to its source line" {
            if ($script:Platform -in "WebGL") {
                Set-ItResult -Skipped -Because "Source-line assertions are unsupported on $script:Platform"
                return
            }
            if ($env:SENTRY_TEST_SCRIPTING_BACKEND -eq "mono") {
                Set-ItResult -Skipped -Because "line numbers come from the IL2CPP mappings, which a Mono player does not produce"
                return
            }

            $frame = $runEvent.exception.values[0].stacktrace.frames |
                Where-Object { $_.module -eq "IntegrationTester" -and $_.function -eq "ThrowException" } |
                Select-Object -First 1

            $frame | Should -Not -BeNullOrEmpty -Because "the managed stack trace must contain the throwing frame - see the 'Event diagnostics (exception-capture)' group for the frames Sentry stored"
            $frame.absPath | Should -Match "[\\/]Assets[\\/]Scripts[\\/]IntegrationTester\.cs$" -Because "IL2CPP line number support must resolve the frame back to its source file. An empty instructionAddr in the diagnostics group means the SDK never attached native addresses (check the SDK warnings), otherwise symbol upload or symbolication is at fault"
            # Which line exactly gets reported differs between Unity versions, so we only assert that we resolved one.
            $frame.lineNo | Should -BeGreaterThan 0 -Because "the frame resolved to a source file, so it must carry a line number too"
            $frame.symbolicatorStatus | Should -Be "symbolicated" -Because "Sentry must have symbolicated the frame using the uploaded IL2CPP line mappings"
        }

        It "Has error level" {
            ($runEvent.tags | Where-Object { $_.key -eq "level" }).value | Should -Be "error"
        }
    }
}

if ($env:SENTRY_TEST_PLATFORM -ne "WebGL") {
    Describe "Unity $($env:SENTRY_TEST_PLATFORM) Crash Tests" {

        Context "Crash Capture" {
            BeforeAll {
                $script:runEvent = $null
                $script:runResult = Invoke-TestAction -Action "crash-capture"

                # Validate crash-send completed before polling Sentry (avoids a 300s blind wait)
                $flushLine = $runResult.CrashSendOutput | Where-Object { $_ -match "Flush complete" }
                if (-not $flushLine) {
                    $crashSendOutput = ($runResult.CrashSendOutput | Out-String)
                    throw "crash-send did not complete flush. The crash envelope was likely not sent. Output:`n$crashSendOutput"
                }

                $eventId = Get-EventIds -AppOutput $script:runResult.Output -ExpectedCount 1
                if ($eventId) {
                    Write-Host "::group::Getting event content"
                    $script:runEvent = Get-SentryTestEvent -TagName "test.crash_id" -TagValue "$eventId" -TimeoutSeconds 300
                    Write-Host "::endgroup::"
                }

                Write-EventDiagnostics -SentryEvent $script:runEvent -RunResult $script:runResult -Action "crash-capture"
            }

            It "<Name>" -ForEach $CommonTestCases {
                & $testBlock -SentryEvent $runEvent -TestType "crash-capture" -RunResult $runResult -TestSetup $script:TestSetup
            }

            It "Has fatal level" {
                ($runEvent.tags | Where-Object { $_.key -eq "level" }).value | Should -Be "fatal"
            }

            It "Has exception with stacktrace" {
                $runEvent.exception | Should -Not -BeNullOrEmpty
                $runEvent.exception.values | Should -Not -BeNullOrEmpty
                $exception = $runEvent.exception.values[0]
                $exception | Should -Not -BeNullOrEmpty
                $exception.stacktrace | Should -Not -BeNullOrEmpty
            }

            It "Reports crashedLastRun as Crashed on relaunch" {
                $crashedLastRunLine = $runResult.CrashSendOutput | Where-Object {
                    $_ -match "crashedLastRun=Crashed"
                }
                $crashedLastRunLine | Should -Not -BeNullOrEmpty -Because "Native SDK should report crashedLastRun=Crashed after a native crash"
            }

            It "Crash-send completes flush successfully" {
                $flushLine = $runResult.CrashSendOutput | Where-Object {
                    $_ -match "Flush complete"
                }
                $flushLine | Should -Not -BeNullOrEmpty -Because "crash-send should complete its flush before quitting"
            }
        }
    }
}

# In-proc app-hang detection is driven by the C# heartbeat coroutine that pings sentry-native, so it
# is active for the desktop sentry-native configurations and Android with NDK integration. The exception
# is macOS with the Cocoa backend: there the SDK uses sentry-cocoa, which has its own app-hang path
# and never starts the in-proc heartbeat, so skip that one configuration.
# The app turns app hang tracking on only for this test. Build-time initialization writes the options
# in the Editor, where no test runs, so those builds have it off and skip this test.
$isCocoaBackend = $env:SENTRY_TEST_BACKEND -eq "cocoa"
$isBuildTimeInit = $env:SENTRY_TEST_INIT_TYPE -eq "buildtime"
if ($env:SENTRY_TEST_PLATFORM -in "Desktop", "Android" -and -not $isCocoaBackend -and -not $isBuildTimeInit) {
    Describe "Unity $($env:SENTRY_TEST_PLATFORM) App Hang Tests" {

        Context "App Hang Capture" {
            BeforeAll {
                $script:runEvent = $null
                $script:runResult = Invoke-TestAction -Action "app-hang-capture"

                # The native app-hang event is captured in-proc (same run, no relaunch). Its event ID
                # is generated natively, so look it up by the unique scope tag the app sets instead.
                $hangId = Get-EventIds -AppOutput $script:runResult.Output -ExpectedCount 1
                if ($hangId) {
                    Write-Host "::group::Getting event content"
                    $script:runEvent = Get-SentryTestEvent -TagName "test.app_hang_id" -TagValue "$hangId" -TimeoutSeconds 300
                    Write-Host "::endgroup::"
                }

                Write-EventDiagnostics -SentryEvent $script:runEvent -RunResult $script:runResult -Action "app-hang-capture"
            }

            It "<Name>" -ForEach $CommonTestCases {
                & $testBlock -SentryEvent $runEvent -TestType "app-hang-capture" -RunResult $runResult -TestSetup $script:TestSetup
            }

            It "Has error level" {
                ($runEvent.tags | Where-Object { $_.key -eq "level" }).value | Should -Be "error"
            }

            It "Has AppHang exception with stacktrace" {
                $runEvent.exception | Should -Not -BeNullOrEmpty
                $runEvent.exception.values | Should -Not -BeNullOrEmpty
                $exception = $runEvent.exception.values[0]
                $exception | Should -Not -BeNullOrEmpty
                $exception.type | Should -Be "AppHang"
                $exception.value | Should -Match "App hung for at least"
                $exception.stacktrace | Should -Not -BeNullOrEmpty
            }

            It "Has AppHang mechanism" {
                $mechanism = $runEvent.exception.values[0].mechanism
                $mechanism | Should -Not -BeNullOrEmpty
                $mechanism.type | Should -Be "AppHang"
                $mechanism.handled | Should -Be $true
                $mechanism.synthetic | Should -Be $true
            }
        }
    }
}
