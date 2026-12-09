using System;
using System.Collections.Generic;
using System.IO;
using Sentry.Extensibility;
using Sentry.Unity.Editor.ConfigurationWindow;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using System.Diagnostics;
using System.Linq;
using System.Reflection;

namespace Sentry.Unity.Editor.Native;

internal class BuildPostProcess : IPostprocessBuildWithReport
{
    public int callbackOrder => 1;

    public void OnPostprocessBuild(BuildReport report) =>
        OnPostProcessBuild(report.summary.platform, report.summary.outputPath,
            NamedBuildTargets.FromBuildReport(report));

    private static void OnPostProcessBuild(BuildTarget target, string executablePath, NamedBuildTarget namedBuildTarget)
    {
        var targetGroup = BuildPipeline.GetBuildTargetGroup(target);
        var isSupportedGroup = targetGroup is BuildTargetGroup.Standalone
            or BuildTargetGroup.GameCoreXboxSeries
            or BuildTargetGroup.PS5
            or BuildTargetGroup.Switch
            || targetGroup.IsSwitch2();
        if (!isSupportedGroup)
        {
            return;
        }

        var cliOptions = SentryScriptableObject.LoadCliOptions();
        var options = SentryScriptableObject.LoadOptions(isBuilding: true);
        var logger = options?.DiagnosticLogger ?? new UnityLogger(options ?? new SentryUnityOptions());

        if (options is null)
        {
            logger.LogWarning("Native support disabled because Sentry has not been configured. " +
                              "You can do that through the editor: {0}", SentryWindow.EditorMenuPath);
            return;
        }

        if (!options.IsValid())
        {
            logger.LogDebug("Skipping native post build process.");
            return;
        }

        var isMono = PlayerSettings.GetScriptingBackend(namedBuildTarget) == ScriptingImplementation.Mono2x;

        // The executable path resolves to the following when pointing Unity into a `build/platform/` directory:
        // - Desktop: `./samples/unity-of-bugs/builds/windows/unityofbugs.exe`
        // - Xbox: `./samples/unity-of-bugs/builds/xsx/`
        // - PlayStation: `./samples/unity-of-bugs/builds/ps5/`
        // - Switch: `./samples/unity-of-bugs/builds/switch/unity-of-bugs.nspd_root`
        var buildOutputDir = targetGroup switch
        {
            BuildTargetGroup.Standalone => Path.GetDirectoryName(executablePath),
            BuildTargetGroup.GameCoreXboxSeries => executablePath,
            BuildTargetGroup.PS5 => executablePath,
            BuildTargetGroup.Switch => Path.GetDirectoryName(executablePath),
            _ when targetGroup.IsSwitch2() => Path.GetDirectoryName(executablePath),
            _ => string.Empty
        };

        if (string.IsNullOrEmpty(buildOutputDir))
        {
            logger.LogError("Failed to find build output directory based on the executable path '{0}'." +
                            "\nSkipping adding crash-handler and uploading debug symbols.", executablePath);
            return;
        }

        var executableName = targetGroup switch
        {
            BuildTargetGroup.Standalone => Path.GetFileName(executablePath),
            // For Xbox/PS5, executablePath is the directory itself
            BuildTargetGroup.GameCoreXboxSeries => Path.GetFileName(executablePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            BuildTargetGroup.PS5 => Path.GetFileName(executablePath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            _ => string.Empty
        };

        var linuxArch = target == BuildTarget.StandaloneLinux64 ? GetLinuxArchitecture() : string.Empty;

        UploadDebugSymbols(logger, target, buildOutputDir, executableName, linuxArch, options, cliOptions, isMono);

        if (!IsEnabledForPlatform(target, options))
        {
            logger.LogDebug("Skipping adding the crash-handler. Native support for the current platform is disabled in the configuration.");
            return;
        }

        // Setup the actual plugin and crash handler in the build ouput directory
        try
        {
            if (target == BuildTarget.StandaloneOSX)
            {
                // Since the backend can change between iterative builds we need to clean up after ourselves
                CleanupStaleMacOSArtifacts(logger, executablePath);
            }
            else if (target is BuildTarget.StandaloneWindows or BuildTarget.StandaloneWindows64)
            {
                // Since the backend can change between iterative builds we need to clean up after ourselves
                CleanupStaleWindowsArtifacts(logger, buildOutputDir);
            }
            else if (target == BuildTarget.StandaloneLinux64)
            {
                // Since the backend can change between iterative builds we need to clean up after ourselves
                CleanupStaleLinuxArtifacts(logger, buildOutputDir, linuxArch);
            }

            foreach (var artifact in GetNativePluginArtifact(target, options, executablePath, buildOutputDir, linuxArch))
            {
                _ = Directory.CreateDirectory(Path.GetDirectoryName(artifact.Destination));
                logger.LogDebug("Copying '{0}' to '{1}'", artifact.Source, artifact.Destination);
                File.Copy(artifact.Source, artifact.Destination, overwrite: true);
                if (artifact.MarkExecutable)
                {
                    SentryCli.SetExecutePermission(artifact.Destination);
                }
            }
        }
        catch (Exception e)
        {
            logger.LogError(e, "Failed to copy Sentry runtime artifacts into the built application.");
            throw new BuildFailedException("Sentry Native BuildPostProcess failed");
        }
    }

    private static bool IsEnabledForPlatform(BuildTarget target, SentryUnityOptions options) => target switch
    {
        BuildTarget.StandaloneWindows => options.WindowsNativeSupportEnabled,
        BuildTarget.StandaloneWindows64 => options.WindowsNativeSupportEnabled,
        BuildTarget.StandaloneOSX => options.MacosNativeSupportEnabled,
        BuildTarget.StandaloneLinux64 => options.LinuxNativeSupportEnabled,
        BuildTarget.GameCoreXboxSeries or BuildTarget.GameCoreXboxOne => options.XboxNativeSupportEnabled,
        BuildTarget.PS5 => options.PlayStationNativeSupportEnabled,
        BuildTarget.Switch => options.SwitchNativeSupportEnabled,
        // Switch 2 reuses the Switch native support.
        _ when target.IsSwitch2() => options.SwitchNativeSupportEnabled,
        _ => false,
    };

    // Only needed to clear stale artifacts; the package already ships these names.
    internal const string WindowsLibraryName = "sentry-native.dll";
    internal const string LinuxLibraryName = "libsentry-native.so";
    internal const string MacOSLibraryName = "libsentry-native.dylib";

    // Windows ships both architectures. Unity still builds a 32-bit standalone player and it cannot
    // load the x64 library, so `native-sdks.targets` writes each backend into an `x86`/`x64` subfolder.
    internal static string GetWindowsBackendDir(BuildTarget target, SentryUnityOptions options)
    {
        var backend = options.Experimental.WindowsBackend == WindowsBackend.Native ? "SentryNative~" : "Sentry~";
        var arch = target == BuildTarget.StandaloneWindows ? "x86" : "x64";
        return Path.GetFullPath($"Packages/{SentryPackageInfo.GetName()}/Plugins/Windows/{backend}/{arch}");
    }

    // Linux ships x86_64 and ARM64, each in a subfolder named like the player's plugin folder. Both build for `StandaloneLinux64`,
    // so the architecture comes from the Linux build settings.
    internal static string GetLinuxBackendDir(SentryUnityOptions options, string arch)
    {
        var backend = options.Experimental.LinuxBackend == LinuxBackend.Native ? "SentryNative~" : "Sentry~";
        return Path.GetFullPath($"Packages/{SentryPackageInfo.GetName()}/Plugins/Linux/{backend}/{arch}");
    }

    // Unity's Linux build picks the player from `UnityEditor.LinuxStandalone.UserBuildSettings.architecture`.
    // It lives in the Linux module's assembly and is missing on versions without ARM64 support.
    internal static string GetLinuxArchitecture()
    {
        var architecture = Type.GetType("UnityEditor.LinuxStandalone.UserBuildSettings, UnityEditor.LinuxStandalone.Extensions")
            ?.GetProperty("architecture", BindingFlags.Public | BindingFlags.Static)
            ?.GetValue(null);
        return architecture?.ToString() == "ARM64" ? "ARM64" : "x86_64";
    }

    private readonly struct NativePluginArtifact(string source, string destination, bool isExecutable = false)
    {
        public readonly string Source = source;
        public readonly string Destination = destination;
        public readonly bool MarkExecutable = isExecutable;
    }

    private static IEnumerable<NativePluginArtifact> GetNativePluginArtifact(
        BuildTarget target, SentryUnityOptions options, string executablePath, string buildOutputDir, string linuxArch)
    {
        var pluginsPath = Path.GetFullPath($"Packages/{SentryPackageInfo.GetName()}/Plugins");

        switch (target)
        {
            case BuildTarget.StandaloneWindows:
            case BuildTarget.StandaloneWindows64:
                var windowsBackendSourcePath = GetWindowsBackendDir(target, options);
                if (!Directory.Exists(windowsBackendSourcePath))
                {
                    var buildTarget = options.Experimental.WindowsBackend == WindowsBackend.Native ? "BuildWindowsNativeSDK" : "BuildWindowsSDK";
                    throw new BuildFailedException(
                        $"Sentry Windows plugin directory not found: {windowsBackendSourcePath}\n" +
                        $"Run 'dotnet msbuild /t:{buildTarget} src/Sentry.Unity' (or 'dotnet msbuild /t:DownloadNativeSDKs src/Sentry.Unity') to populate it.");
                }
                // Windows resolves both the library and the crash handler next to the player .exe.
                // PDBs stay in the package for symbol upload.
                foreach (var file in Directory.GetFiles(windowsBackendSourcePath))
                {
                    if (file.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    yield return new NativePluginArtifact(
                        file,
                        Path.Combine(buildOutputDir, Path.GetFileName(file)));
                }
                break;

            case BuildTarget.StandaloneOSX:
                var backendSourcePath = options.Experimental.MacosBackend == MacosBackend.Native
                    ? Path.Combine(pluginsPath, "macOS", "SentryNative~")
                    : Path.Combine(pluginsPath, "macOS", "Sentry~");
                var contents = Path.Combine(executablePath, "Contents");
                foreach (var file in Directory.GetFiles(backendSourcePath))
                {
                    var name = Path.GetFileName(file);
                    var isDylib = name.EndsWith(".dylib", StringComparison.OrdinalIgnoreCase);
                    // Unity loads dylibs from PlugIns; the crash handler has to be next to the executable.
                    var desination = Path.Combine(contents, isDylib ? "PlugIns" : "MacOS", name);
                    yield return new NativePluginArtifact(
                        file,
                        desination,
                        isExecutable: !isDylib);
                }
                break;

            case BuildTarget.StandaloneLinux64:
                var linuxBackendSourcePath = GetLinuxBackendDir(options, linuxArch);
                if (!Directory.Exists(linuxBackendSourcePath))
                {
                    var buildTarget = options.Experimental.LinuxBackend == LinuxBackend.Native ? "BuildLinuxNativeSDK" : "BuildLinuxSDK";
                    throw new BuildFailedException(
                        $"Sentry Linux plugin directory not found: {linuxBackendSourcePath}\n" +
                        $"Run 'dotnet msbuild /t:{buildTarget} src/Sentry.Unity' (or 'dotnet msbuild /t:DownloadNativeSDKs src/Sentry.Unity') to populate it.");
                }
                // The Linux player resolves the P/Invoke from the plugin dir, and sentry-native spawns
                // the crash daemon from next to the executable. Debug sidecars stay in the package.
                var linuxPluginDir = GetLinuxPluginDir(buildOutputDir, linuxArch);
                foreach (var file in Directory.GetFiles(linuxBackendSourcePath))
                {
                    var name = Path.GetFileName(file);
                    if (name.EndsWith(".dbg.so", StringComparison.OrdinalIgnoreCase)
                        || name.EndsWith(".dbg", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    var isSharedObject = name.EndsWith(".so", StringComparison.OrdinalIgnoreCase);
                    yield return new NativePluginArtifact(
                        file,
                        isSharedObject
                            ? Path.Combine(linuxPluginDir, name)
                            : Path.Combine(buildOutputDir, name),
                        isExecutable: !isSharedObject);
                }
                break;
            case BuildTarget.GameCoreXboxSeries:
            case BuildTarget.GameCoreXboxOne:
                // No standalone crash handler for Xbox - comes with Breakpad
                break;
            case BuildTarget.PS5:
                // No standalone crash handler for PlayStation
                break;
            case BuildTarget.Switch:
                // No standalone crash handler for Switch - uses Nintendo's crash reporter
                break;
            default:
                if (target.IsSwitch2())
                {
                    // No standalone crash handler for Switch - uses Nintendo's crash reporter
                    break;
                }
                throw new ArgumentException($"Unsupported build target: {target}");
        }
    }

    // A prior build with the other backend, or an older SDK's pre-rename library, would otherwise
    // leave a second library behind in PlugIns.
    private static void CleanupStaleMacOSArtifacts(IDiagnosticLogger logger, string executablePath)
    {
        var contents = Path.Combine(executablePath, "Contents");
        foreach (var stale in new[]
        {
            Path.Combine(contents, "PlugIns", "Sentry.dylib"),
            Path.Combine(contents, "PlugIns", "libsentry.dylib"),
            Path.Combine(contents, "PlugIns", MacOSLibraryName),
            Path.Combine(contents, "MacOS", "sentry-crash"),
        })
        {
            if (File.Exists(stale))
            {
                logger.LogDebug("Removing stale Sentry artifact from prior build: '{0}'", stale);
                File.Delete(stale);
            }
        }
    }

    // Switching Windows backends between iterative builds leaves the other
    // backend's crash handler next to the player .exe (e.g. crashpad_handler.exe
    // lingers after switching to sentry-native). Wipe known handlers from both
    // backends before copying the current backend's files in.
    private static void CleanupStaleWindowsArtifacts(IDiagnosticLogger logger, string buildOutputDir)
    {
        foreach (var stale in new[]
        {
            Path.Combine(buildOutputDir, "crashpad_handler.exe"),
            Path.Combine(buildOutputDir, "crashpad_wer.dll"),
            Path.Combine(buildOutputDir, "sentry-crash.exe"),
            Path.Combine(buildOutputDir, "sentry-wer.dll"),
            Path.Combine(buildOutputDir, "sentry.dll"),
            Path.Combine(buildOutputDir, WindowsLibraryName),
        })
        {
            if (File.Exists(stale))
            {
                logger.LogDebug("Removing stale Sentry artifact from prior build: '{0}'", stale);
                File.Delete(stale);
            }
        }
    }

    // Unity places Linux native plugins under <PlayerName>_Data/Plugins/<CPU>, using the plugin importer's
    // CPU names (`x86_64`, `ARM64`). We resolve the data dir by globbing (the player name isn't known here).
    private static string GetLinuxPluginDir(string buildOutputDir, string arch)
    {
        var dataDir = Directory.GetDirectories(buildOutputDir, "*_Data").FirstOrDefault();
        if (dataDir is null)
        {
            throw new BuildFailedException(
                $"Could not locate the player '*_Data' directory under '{buildOutputDir}' to place the Sentry native plugin.");
        }

        return Path.Combine(dataDir, "Plugins", arch);
    }

    // Switching Linux backends between iterative builds leaves the other backend's artifacts behind
    // (a stale sentry-crash next to the player, or the other backend's libsentry.so in the plugin dir).
    // Wipe them before copying the current backend's files in.
    private static void CleanupStaleLinuxArtifacts(IDiagnosticLogger logger, string buildOutputDir, string arch)
    {
        var stalePaths = new List<string> { Path.Combine(buildOutputDir, "sentry-crash") };
        var dataDir = Directory.GetDirectories(buildOutputDir, "*_Data").FirstOrDefault();
        if (dataDir is not null)
        {
            stalePaths.Add(Path.Combine(dataDir, "Plugins", arch, "libsentry.so"));
            stalePaths.Add(Path.Combine(dataDir, "Plugins", arch, LinuxLibraryName));
        }

        foreach (var stale in stalePaths)
        {
            if (File.Exists(stale))
            {
                logger.LogDebug("Removing stale Sentry artifact from prior build: '{0}'", stale);
                File.Delete(stale);
            }
        }
    }

    internal static void AddPath(List<string> paths, string path, IDiagnosticLogger logger, bool required = false)
    {
        if (Directory.Exists(path) || File.Exists(path))
        {
            paths.Add(path);
            logger.LogDebug("Adding '{0}' to debug symbol upload", path);
        }
        else if (required)
        {
            logger.LogWarning("Required path not found for debug symbol upload: {0}", path);
        }
        else
        {
            logger.LogDebug("Optional path not found, skipping: {0}", path);
        }
    }

    private static void UploadDebugSymbols(IDiagnosticLogger logger, BuildTarget target, string buildOutputDir,
        string executableName, string linuxArch, SentryUnityOptions options, SentryCliOptions? cliOptions, bool isMono)
    {
        var projectDir = Directory.GetParent(Application.dataPath)?.FullName ?? "";
        if (cliOptions?.IsValid(logger, EditorUserBuildSettings.development) is not true)
        {
            if (options.Il2CppLineNumberSupportEnabled)
            {
                logger.LogWarning("The IL2CPP line number support requires the debug symbol upload to be enabled.");
            }

            return;
        }

        // Warn if build output appears to be inside the Unity project directory
        if (Directory.Exists(Path.Combine(buildOutputDir, "Assets")) ||
            Directory.Exists(Path.Combine(buildOutputDir, "ProjectSettings")) ||
            Directory.Exists(Path.Combine(buildOutputDir, "Library")))
        {
            logger.LogWarning(
                "Build output directory '{0}' appears to be the Unity project directory or contain project folders. " +
                "This may cause issues with debug symbol upload. Consider using a dedicated build output folder outside the project.",
                buildOutputDir);
        }

        logger.LogInfo("Uploading debugging information using sentry-cli in {0}", buildOutputDir);

        var paths = new List<string>();

        switch (target)
        {
            case BuildTarget.StandaloneWindows:
            case BuildTarget.StandaloneWindows64:
                // Core executables and libraries
                AddPath(paths, Path.Combine(buildOutputDir, executableName), logger, required: true);
                AddPath(paths, Path.Combine(buildOutputDir, "UnityPlayer.dll"), logger, required: true);

                // Sentry native SDK symbols from package.
                // Glob *.pdb from whichever backend's source dir is in use, so adding
                // or removing PDBs at build time doesn't require touching this code.
                var windowsPdbDir = GetWindowsBackendDir(target, options);
                if (Directory.Exists(windowsPdbDir))
                {
                    foreach (var pdb in Directory.GetFiles(windowsPdbDir, "*.pdb"))
                    {
                        AddPath(paths, pdb, logger);
                    }
                }

                // Data - native plugins
                foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_Data"))
                {
                    AddPath(paths, dir, logger);
                }

                if (isMono)
                {
                    // Mono runtime
                    AddPath(paths, Path.Combine(buildOutputDir, "MonoBleedingEdge", "EmbedRuntime"), logger);
                    // Add all PDB files in build output root
                    foreach (var pdb in Directory.GetFiles(buildOutputDir, "*.pdb"))
                    {
                        AddPath(paths, pdb, logger);
                    }
                }
                else // IL2CPP
                {
                    AddPath(paths, Path.Combine(buildOutputDir, "GameAssembly.dll"), logger, required: true);
                    // IL2CPP output and Managed
                    foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_BackUpThisFolder_*"))
                    {
                        AddPath(paths, dir, logger);
                    }
                }

                // Burst
                foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_BurstDebugInformation_*"))
                {
                    AddPath(paths, dir, logger);
                }

                break;

            case BuildTarget.StandaloneLinux64:
                // Core executables and libraries
                AddPath(paths, Path.Combine(buildOutputDir, executableName), logger, required: true);
                AddPath(paths, Path.Combine(buildOutputDir, "UnityPlayer.so"), logger, required: true);

                // Sentry native SDK symbols from package.
                // Glob the debug sidecars (libsentry.dbg.so, and sentry-crash.dbg for the native backend)
                // from whichever backend's source dir is in use.
                var linuxSymbolDir = GetLinuxBackendDir(options, linuxArch);
                if (Directory.Exists(linuxSymbolDir))
                {
                    foreach (var file in Directory.GetFiles(linuxSymbolDir))
                    {
                        if (file.EndsWith(".dbg.so", StringComparison.OrdinalIgnoreCase)
                            || file.EndsWith(".dbg", StringComparison.OrdinalIgnoreCase))
                        {
                            AddPath(paths, file, logger);
                        }
                    }
                }

                // Data - native plugins
                foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_Data"))
                {
                    AddPath(paths, dir, logger);
                }

                if (!isMono) // IL2CPP
                {
                    AddPath(paths, Path.Combine(buildOutputDir, "GameAssembly.so"), logger, required: true);
                    // IL2CPP output and Managed
                    foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_BackUpThisFolder_*"))
                    {
                        AddPath(paths, dir, logger);
                    }
                }

                // Burst
                foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_BurstDebugInformation_*"))
                {
                    AddPath(paths, dir, logger);
                }

                break;

            case BuildTarget.StandaloneOSX:
                // App bundle
                AddPath(paths, Path.Combine(buildOutputDir, executableName), logger, required: true);

                // Sentry dSYM from package
                if (options.Experimental.MacosBackend == MacosBackend.Native)
                {
                    var packageMacOSDir = $"Packages/{SentryPackageInfo.GetName()}/Plugins/macOS/SentryNative~";
                    AddPath(paths, Path.GetFullPath($"{packageMacOSDir}/libsentry-native.dylib.dSYM"), logger);
                    AddPath(paths, Path.GetFullPath($"{packageMacOSDir}/sentry-crash.dSYM"), logger);
                }
                else
                {
                    AddPath(paths, Path.GetFullPath($"Packages/{SentryPackageInfo.GetName()}/Plugins/macOS/Sentry~/Sentry.dylib.dSYM"), logger);
                }

                if (!isMono) // IL2CPP
                {
                    // IL2CPP output and Managed
                    foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_BackUpThisFolder_*"))
                    {
                        AddPath(paths, dir, logger);
                    }

                }

                // Burst
                foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_BurstDebugInformation_*"))
                {
                    AddPath(paths, dir, logger);
                }

                break;

            case BuildTarget.GameCoreXboxSeries:
            case BuildTarget.GameCoreXboxOne:
                // Xbox builds go to a dedicated directory, safe to scan entirely
                AddPath(paths, buildOutputDir, logger, required: true);
                // User-provided Sentry plugin
                AddPath(paths, Path.GetFullPath("Assets/Plugins/Sentry/"), logger);
                break;

            case BuildTarget.PS5:
                // PlayStation builds go to a dedicated directory, safe to scan entirely
                AddPath(paths, buildOutputDir, logger, required: true);
                // User-provided Sentry plugin
                AddPath(paths, Path.GetFullPath("Assets/Plugins/Sentry/"), logger);
                break;

            case BuildTarget.Switch:
                AddSwitchPaths();
                break;

            default:
                if (target.IsSwitch2())
                {
                    AddSwitchPaths();
                    break;
                }

                logger.LogError("Symbol upload for '{0}' is currently not supported.", target);
                return;
        }

        void AddSwitchPaths()
        {
            // IL2CPP output, Managed DLLs/PDBs, and Symbols
            foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_BackUpThisFolder_*"))
            {
                AddPath(paths, dir, logger);
            }

            // Burst
            foreach (var dir in Directory.GetDirectories(buildOutputDir, "*_BurstDebugInformation_*"))
            {
                AddPath(paths, dir, logger);
            }

            // When exporting as an NSP the assemblies are bundled inside the package. So we're also checking the
            // build cache. The build program is named after the build target, i.e. `SwitchPlayerBuildProgram`.
            var beePath = Path.Combine(projectDir, "Library", "Bee", "artifacts", $"{target}PlayerBuildProgram");
            AddPath(paths, beePath, logger);

            // User-provided Sentry plugin
            AddPath(paths, Path.GetFullPath("Assets/Plugins/Sentry/"), logger);
        }

        // Possible duplicate but check for the .pdb files that Unity stores for script assemblies in `./Temp/ManagedSymbols/`.
        var managedSymbolsDirectory = Path.Combine(projectDir, "Temp", "ManagedSymbols");
        AddPath(paths, managedSymbolsDirectory, logger);

        if (paths.Count == 0)
        {
            logger.LogWarning("No debug symbol paths found to upload.");
            return;
        }

        string sentryCli;
        try
        {
            sentryCli = SentryCli.SetupSentryCli(cliOptions, logger);
        }
        catch (Exception e)
        {
            logger.Log(cliOptions.IgnoreCliErrors ? SentryLevel.Warning : SentryLevel.Error, "Skipping the debug symbol upload.", e);
            return;
        }

        // Build CLI arguments. On CI, the CLI waits for Sentry to process the files unless told not to.
        var cliArgs = "debug-files upload --no-wait ";
        if (!isMono)
        {
            cliArgs += "--il2cpp-mapping ";
        }
        if (cliOptions.UploadSources)
        {
            cliArgs += "--include-sources ";
        }

        cliArgs = paths.Aggregate(cliArgs, (current, path) => current + $"\"{path}\" ");

        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = sentryCli,
                WorkingDirectory = buildOutputDir,
                Arguments = cliArgs,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        foreach (var variable in SentryCli.GetEnvironment(cliOptions, options))
        {
            process.StartInfo.EnvironmentVariables[variable.Key] = variable.Value;
        }

        logger.LogInfo("Running: \"{0}\" {1}", sentryCli, cliArgs);

        DataReceivedEventHandler logForwarder = (object sender, DataReceivedEventArgs e) =>
        {
            if (!string.IsNullOrEmpty(e.Data))
            {
                var msg = e.Data.Trim();
                var msgLower = msg.ToLowerInvariant().TrimStart('[');
                var level = SentryLevel.Debug;
                if (msgLower.StartsWith("error"))
                {
                    level = SentryLevel.Error;
                }
                else if (msgLower.StartsWith("warn"))
                {
                    level = SentryLevel.Warning;
                }
                else if (msgLower.StartsWith("info"))
                {
                    level = SentryLevel.Info;
                }

                // Remove the level and the logger's tag from the beginning of the message.
                // [info] [dif.upload] Found 3 debug information files
                msg = Regex.Replace(msg, "^\\[[a-z]+\\] +(\\[[^\\]]+\\] +)?", "");
                logger.Log(level, "sentry-cli: {0}", null, msg);
            }
        };

        process.OutputDataReceived += logForwarder;
        process.ErrorDataReceived += logForwarder;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        process.WaitForExit();

        // Sentry CLI v4 has no `--allow-failure`. The build carries on either way, as it did with v3.
        if (process.ExitCode != 0)
        {
            logger.Log(cliOptions.IgnoreCliErrors ? SentryLevel.Warning : SentryLevel.Error,
                "The Sentry CLI failed to upload the debug symbols with exit code {0}.", null, process.ExitCode);
        }
    }
}
