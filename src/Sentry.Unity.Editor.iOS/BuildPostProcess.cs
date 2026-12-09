using System;
using System.IO;
using Sentry.Extensibility;
using Sentry.Unity.Editor.ConfigurationWindow;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Callbacks;

namespace Sentry.Unity.Editor.iOS;

public static class BuildPostProcess
{
    [PostProcessBuild(1)]
    public static void OnPostProcessBuild(BuildTarget target, string pathToProject)
    {
        if (target != BuildTarget.iOS)
        {
            return;
        }

        var cliOptions = SentryScriptableObject.LoadCliOptions();
        var options = SentryScriptableObject.LoadOptions(isBuilding: true);
        var logger = options?.DiagnosticLogger ?? new UnityLogger(new SentryUnityOptions());

        AddSentryToXcodeProject(options, cliOptions, logger, pathToProject);
    }

    internal static bool IsNativeSupportEnabled(SentryUnityOptions options, IDiagnosticLogger logger)
    {
        if (!options.IsValid())
        {
            logger.LogWarning("Sentry SDK has been disabled. There will be no iOS native support.");
            return false;
        }

        if (!options.IosNativeSupportEnabled)
        {
            logger.LogInfo("The iOS native support has been disabled through the options.");
            return false;
        }

        return true;
    }

    internal static void AddSentryToXcodeProject(SentryUnityOptions? options,
        SentryCliOptions? cliOptions,
        IDiagnosticLogger logger,
        string pathToProject)
    {
        if (options is null)
        {
            logger.LogWarning("iOS native support disabled because Sentry has not been configured. " +
                              "You can do that through the editor: {0}", SentryWindow.EditorMenuPath);

            // Even with native support disabled the P/Invoke declarations from `SentryCocoaBridgeProxy` must exist.
            SetupNoOpBridge(logger, pathToProject);
            return;
        }

        if (IsNativeSupportEnabled(options, logger))
        {
            SetupSentry(options, logger, pathToProject);
        }
        else
        {
            logger.LogInfo("iOS native support has been disabled through the options. " +
                           "Native support will not be available at runtime.");

            // Even with native support disabled the P/Invoke declarations from `SentryCocoaBridgeProxy` must exist.
            SetupNoOpBridge(logger, pathToProject);
        }

        SetupSentryCli(options, cliOptions, logger, pathToProject);

        // We want to avoid users getting stuck on a cached built output.
        // This can happen if the user appends builds
        //   - and toggles the `IosNativeSupportEnabled` from `true` to `false`
        //   - and toggles the `IosNativeInitializationType` from `BuildTime` to `Runtime` or `External`
        if (options.IosNativeInitializationType is not NativeInitializationType.BuildTime)
        {
            var mainPath = Path.Combine(pathToProject, SentryXcodeProject.MainPath);
            if (File.Exists(mainPath))
            {
                var main = File.ReadAllText(mainPath);
                if (NativeMain.ContainsSentry(main, logger))
                {
                    throw new BuildFailedException(
                        "The iOS native support has been disabled but the exported project has been modified " +
                        "during a previous build. Select 'Replace' when exporting the project to create a clean project.");
                }
            }
        }

        // The app that embeds the game doesn't embed the framework a previous build linked into `UnityFramework`.
        if (options.IosNativeInitializationType is NativeInitializationType.External)
        {
            using var sentryXcodeProject = SentryXcodeProject.Open(pathToProject, logger);
            if (sentryXcodeProject.ContainsSentryFramework())
            {
                throw new BuildFailedException(
                    "The iOS native initialization type is 'External' but a previous build added the Sentry framework " +
                    "to the exported project. Select 'Replace' when exporting the project to create a clean project.");
            }
        }
        else
        {
            // The upload phase a previous build added to `UnityFramework` would keep running with its old settings.
            using var sentryXcodeProject = SentryXcodeProject.Open(pathToProject, logger);
            if (sentryXcodeProject.UnityFrameworkTargetContainsSymbolUploadBuildPhase())
            {
                throw new BuildFailedException(
                    "A previous build with the iOS native initialization type 'External' added the debug symbol upload " +
                    "to 'UnityFramework'. Select 'Replace' when exporting the project to create a clean project.");
            }
        }
    }

    internal static void SetupNoOpBridge(IDiagnosticLogger logger, string pathToProject)
    {
        try
        {
            logger.LogDebug("Copying the NoOp bride to the output project.");

            var nativeBridgePath = Path.GetFullPath(Path.Combine("Packages", SentryPackageInfo.GetName(), "Plugins", "iOS", SentryXcodeProject.NoOpBridgeName));
            CopyFile(nativeBridgePath, Path.Combine(pathToProject, "Libraries", SentryPackageInfo.GetName(), SentryXcodeProject.BridgeName), logger);

            using var sentryXcodeProject = SentryXcodeProject.Open(pathToProject);
            sentryXcodeProject.AddSentryNativeBridge();
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to add the Sentry NoOp bridge to the output project.");
        }
    }

    internal static void SetupSentry(SentryUnityOptions options, IDiagnosticLogger logger, string pathToProject)
    {
        logger.LogInfo("Attempting to add Sentry to the Xcode project.");

        // The app that embeds the game links its own SDK, which the bridge finds at runtime.
        var bundlesSdk = options.IosNativeInitializationType is not NativeInitializationType.External;

        try
        {
            if (bundlesSdk)
            {
                // The SentryObjC.xcframework ends in '~' to hide it from Unity. This prevents Unity from exporting it with the Xcode build.
                // Ideally, we would let Unity copy this over but:
                // - Detection of `.xcframework` as datatype and non-folder happened in Unity 2021
                // - Without a `.meta` file we cannot opt-in embedding the framework
                // - Even if Unity copies it, the framework still requires to be 'linked with binary' for it to work
                var frameworkPath = Path.GetFullPath(Path.Combine("Packages", SentryPackageInfo.GetName(), "Plugins", "iOS", SentryXcodeProject.FrameworkName + "~"));
                CopyFramework(frameworkPath, Path.Combine(pathToProject, "Frameworks", SentryXcodeProject.FrameworkName), logger);
            }

            var bridgeName = bundlesSdk ? SentryXcodeProject.BridgeName : SentryXcodeProject.ExternalBridgeName;
            var nativeBridgePath = Path.GetFullPath(Path.Combine("Packages", SentryPackageInfo.GetName(), "Plugins", "iOS", bridgeName));
            CopyFile(nativeBridgePath, Path.Combine(pathToProject, "Libraries", SentryPackageInfo.GetName(), SentryXcodeProject.BridgeName), logger);

            using var sentryXcodeProject = SentryXcodeProject.Open(pathToProject, logger);
            if (bundlesSdk)
            {
                sentryXcodeProject.AddSentryFramework();
            }
            else
            {
                sentryXcodeProject.SetDebugInformationFormat();
            }
            sentryXcodeProject.AddSentryNativeBridge();

            if (options.IosNativeInitializationType is NativeInitializationType.BuildTime)
            {
                sentryXcodeProject.AddNativeOptions(options, NativeOptions.CreateFile);
                sentryXcodeProject.AddSentryToMain(options);
            }
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to add the Sentry framework to the generated Xcode project");
            return;
        }

        logger.LogInfo("Successfully added Sentry to the Xcode project.");
    }

    internal static void SetupSentryCli(SentryUnityOptions options,
        SentryCliOptions? cliOptions,
        IDiagnosticLogger logger,
        string pathToProject)
    {
        if (cliOptions is null)
        {
            logger.LogWarning("No Sentry CLI options provided. You can create them by opening the Configuration Window at Tools -> Sentry");
            return;
        }

        logger.LogInfo("Setting up Sentry CLI.");

        if (options.Il2CppLineNumberSupportEnabled && !cliOptions.IsValid(logger, EditorUserBuildSettings.development))
        {
            logger.LogWarning("The IL2CPP line number support requires the debug symbol upload to be enabled.");
        }

        SentryCli.CreateSentryProperties(pathToProject, cliOptions, options);

        try
        {
            // Only builds that upload need the CLI
            if (cliOptions.IsValid(null, EditorUserBuildSettings.development))
            {
                SentryCli.SetupSentryCli(cliOptions, logger, pathToProject, SentryCli.SentryCliMacOSArm64);
                SentryCli.SetupSentryCli(cliOptions, logger, pathToProject, SentryCli.SentryCliMacOSX64);
            }
        }
        catch (Exception e)
        {
            logger.Log(cliOptions.IgnoreCliErrors ? SentryLevel.Warning : SentryLevel.Error, "Failed to add the Sentry CLI to the Xcode project.", e);
        }

        try
        {
            using var sentryXcodeProject = SentryXcodeProject.Open(pathToProject, logger);
            // The app that embeds the game builds `UnityFramework`, but not the Unity app target.
            sentryXcodeProject.AddBuildPhaseSymbolUpload(cliOptions,
                isDevelopmentBuild: EditorUserBuildSettings.development,
                uploadFromUnityFramework: options.IosNativeInitializationType is NativeInitializationType.External);
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to add the debug symbol upload build phase.");
        }
    }

    internal static void CopyFramework(string sourcePath, string targetPath, IDiagnosticLogger? logger)
    {
        if (!Directory.Exists(sourcePath))
        {
            throw new DirectoryNotFoundException($"Failed to find '{sourcePath}'");
        }

        if (Directory.Exists(targetPath))
        {
            logger?.LogDebug("'{0}' has already been copied to '{1}'", Path.GetFileName(targetPath), targetPath);
            return;
        }

        if (Directory.Exists(sourcePath))
        {
            logger?.LogDebug("Copying from: '{0}' to '{1}'", sourcePath, targetPath);

            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(targetPath)));
            FileUtil.CopyFileOrDirectory(sourcePath, targetPath);
        }

        if (!Directory.Exists(targetPath))
        {
            throw new DirectoryNotFoundException($"Failed to copy '{sourcePath}' to '{targetPath}'");
        }
    }

    internal static void CopyFile(string sourcePath, string targetPath, IDiagnosticLogger? logger)
    {
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException($"Failed to find '{sourcePath}'");
        }

        // An appended export keeps the bridge of the previous build, which may not match the current options.
        if (File.Exists(targetPath))
        {
            logger?.LogDebug("Replacing '{0}' copied by a previous build.", targetPath);
            File.SetAttributes(targetPath, FileAttributes.Normal);
            File.Delete(targetPath);
        }

        if (File.Exists(sourcePath))
        {
            logger?.LogDebug("Copying from: '{0}' to '{1}'", sourcePath, targetPath);

            Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(targetPath)));
            FileUtil.CopyFileOrDirectory(sourcePath, targetPath);
        }

        if (!File.Exists(targetPath))
        {
            throw new FileNotFoundException($"Failed to copy '{sourcePath}' to '{targetPath}'");
        }
    }
}
