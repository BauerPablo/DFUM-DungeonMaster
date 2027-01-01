// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity

using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace DaggerfallWorkshop
{
    /// <summary>
    /// Helper for automating standalone Windows Player production builds with Native Multiplayer.
    /// Automatically builds Addressables Localization bundles before Player builds to prevent
    /// SelectedLocale null exceptions on standalone clients.
    /// </summary>
    [InitializeOnLoad]
    public class StandaloneBuildHelper : IPreprocessBuildWithReport
    {
        static StandaloneBuildHelper()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    EnsureAddressablesBuilt();
                }
            };
        }

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            EnsureAddressablesBuilt();
        }

        [MenuItem("Daggerfall Tools/Multiplayer/Build Addressables Content")]
        public static void EnsureAddressablesBuilt()
        {
            string projectRoot = Directory.GetCurrentDirectory();
            string aaPath = Path.Combine(projectRoot, "Library", "com.unity.addressables", "aa", "Windows");
            string settingsJson = Path.Combine(aaPath, "settings.json");

            bool needsBuild = !Directory.Exists(aaPath)
                || !File.Exists(settingsJson)
                || !File.ReadAllText(settingsJson).Contains("\"1.21.1\"");

            if (needsBuild)
            {
                Debug.Log("[DFU Build] Building Addressables Player Content (v1.21.1 Localization String Tables)...");
                AddressableAssetSettings.BuildPlayerContent();
            }

            SyncAddressablesToTestingBuild(aaPath, projectRoot);
        }

        private static void SyncAddressablesToTestingBuild(string aaWindowsPath, string projectRoot, bool forceOverwrite = false)
        {
            try
            {
                string sourceAaRoot = Path.Combine(projectRoot, "Library", "com.unity.addressables", "aa");
                string targetStreamingAssets = Path.Combine(projectRoot, "z_Testing_compilation", "Daggerfall Unity_Data", "StreamingAssets");
                if (!Directory.Exists(sourceAaRoot) || !Directory.Exists(targetStreamingAssets))
                    return;

                string sourceSettings = Path.Combine(aaWindowsPath, "settings.json");
                if (!File.Exists(sourceSettings) || !File.ReadAllText(sourceSettings).Contains("\"1.21.1\""))
                    return;

                string targetAaRoot = Path.Combine(targetStreamingAssets, "aa");
                string targetSettings = Path.Combine(targetAaRoot, "Windows", "settings.json");
                if (!forceOverwrite && File.Exists(targetSettings) && File.ReadAllText(targetSettings).Contains("\"1.21.1\""))
                    return;

                foreach (string dirPath in Directory.GetDirectories(sourceAaRoot, "*", SearchOption.AllDirectories))
                {
                    Directory.CreateDirectory(dirPath.Replace(sourceAaRoot, targetAaRoot));
                }
                foreach (string filePath in Directory.GetFiles(sourceAaRoot, "*.*", SearchOption.AllDirectories))
                {
                    File.Copy(filePath, filePath.Replace(sourceAaRoot, targetAaRoot), true);
                }
                Debug.Log("[DFU Build] Synchronized v1.21.1 Addressables bundles to z_Testing_compilation.");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[DFU Build] Could not sync Addressables to z_Testing_compilation: {ex.Message}");
            }
        }

        private static void SyncTestingBinariesToSiblingClone(string projectRoot, string sourceBuildDir, string siblingCloneDirName)
        {
            try
            {
                string srcRoot = Path.Combine(projectRoot, sourceBuildDir);
                string dstRoot = Path.Combine(projectRoot, siblingCloneDirName);
                if (!Directory.Exists(srcRoot) || !Directory.Exists(dstRoot))
                    return;

                foreach (string rootFile in Directory.GetFiles(srcRoot, "*.*", SearchOption.TopDirectoryOnly))
                {
                    File.Copy(rootFile, Path.Combine(dstRoot, Path.GetFileName(rootFile)), true);
                }

                string srcData = Path.Combine(srcRoot, "Daggerfall Unity_Data");
                string dstData = Path.Combine(dstRoot, "Daggerfall Unity_Data");
                if (Directory.Exists(srcData) && Directory.Exists(dstData))
                {
                    foreach (string dataFile in Directory.GetFiles(srcData, "*.*", SearchOption.TopDirectoryOnly))
                    {
                        File.Copy(dataFile, Path.Combine(dstData, Path.GetFileName(dataFile)), true);
                    }

                    string srcManaged = Path.Combine(srcData, "Managed");
                    string dstManaged = Path.Combine(dstData, "Managed");
                    if (Directory.Exists(srcManaged))
                    {
                        Directory.CreateDirectory(dstManaged);
                        foreach (string dllFile in Directory.GetFiles(srcManaged, "*.*", SearchOption.TopDirectoryOnly))
                        {
                            File.Copy(dllFile, Path.Combine(dstManaged, Path.GetFileName(dllFile)), true);
                        }
                    }

                    string srcAa = Path.Combine(srcData, "StreamingAssets", "aa");
                    string dstAa = Path.Combine(dstData, "StreamingAssets", "aa");
                    if (Directory.Exists(srcAa))
                    {
                        foreach (string dirPath in Directory.GetDirectories(srcAa, "*", SearchOption.AllDirectories))
                        {
                            Directory.CreateDirectory(dirPath.Replace(srcAa, dstAa));
                        }
                        foreach (string filePath in Directory.GetFiles(srcAa, "*.*", SearchOption.AllDirectories))
                        {
                            File.Copy(filePath, filePath.Replace(srcAa, dstAa), true);
                        }
                    }

                    // Keep Tier 1/3 mods, mod-shipped Books, QuestPacks, and custom pose Textures synchronized in Player 2 clone
                    string[] extraSyncSubdirs = new[] { Path.Combine("Mods", "Tier1_Windows"), Path.Combine("Mods", "Tier3_Windows"), "Books", "QuestPacks", "Textures" };
                    foreach (string relSub in extraSyncSubdirs)
                    {
                        string srcSub = Path.Combine(srcData, "StreamingAssets", relSub);
                        string dstSub = Path.Combine(dstData, "StreamingAssets", relSub);
                        if (!Directory.Exists(srcSub))
                            continue;
                        Directory.CreateDirectory(dstSub);
                        foreach (string dirPath in Directory.GetDirectories(srcSub, "*", SearchOption.AllDirectories))
                            Directory.CreateDirectory(dirPath.Replace(srcSub, dstSub));
                        foreach (string filePath in Directory.GetFiles(srcSub, "*.*", SearchOption.AllDirectories))
                            File.Copy(filePath, filePath.Replace(srcSub, dstSub), true);
                    }
                }

                Debug.Log($"[DFU Build] Synchronized fresh binaries, Managed DLLs, and Addressables to {siblingCloneDirName}.");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[DFU Build] Could not sync binaries to {siblingCloneDirName}: {ex.Message}");
            }
        }

        [MenuItem("Daggerfall Tools/Build Standalone Windows Player (x64)")]
        public static void BuildWindowsPlayer()
        {
            EnsureAddressablesBuilt();

            string[] scenes = new string[]
            {
                "Assets/Scenes/DaggerfallUnityStartup.unity",
                "Assets/Scenes/DaggerfallUnityGame.unity"
            };

            string buildDir = "Builds/StandaloneWindows64";
            string buildPath = System.IO.Path.Combine(buildDir, "DaggerfallUnity.exe");

            if (!System.IO.Directory.Exists(buildDir))
            {
                System.IO.Directory.CreateDirectory(buildDir);
            }

            BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = buildPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            Debug.Log($"[DFU Build] Starting Standalone Windows64 Player build to: {buildPath}");
            BuildReport report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[DFU Build] Build succeeded! Total time: {summary.totalTime.TotalSeconds:F1}s, Size: {summary.totalSize / (1024 * 1024)} MB");
            }
            else if (summary.result == BuildResult.Failed)
            {
                Debug.LogError($"[DFU Build] Build failed with {summary.totalErrors} errors!");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }
            }
        }

        [MenuItem("Daggerfall Tools/Build Testing Standalone Player (z_Testing_compilation)")]
        public static void BuildTestingPlayer()
        {
            EnsureAddressablesBuilt();

            string[] scenes = new string[]
            {
                "Assets/Scenes/DaggerfallUnityStartup.unity",
                "Assets/Scenes/DaggerfallUnityGame.unity"
            };

            string buildDir = "z_Testing_compilation";
            string buildPath = Path.Combine(buildDir, "Daggerfall Unity.exe");

            if (!Directory.Exists(buildDir))
            {
                Directory.CreateDirectory(buildDir);
            }

            BuildPlayerOptions buildPlayerOptions = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = buildPath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            Debug.Log($"[DFU Build] Starting Testing Standalone Windows64 Player build to: {buildPath}");
            BuildReport report = BuildPipeline.BuildPlayer(buildPlayerOptions);
            BuildSummary summary = report.summary;

            if (summary.result == BuildResult.Succeeded)
            {
                string projectRoot = Directory.GetCurrentDirectory();
                string aaPath = Path.Combine(projectRoot, "Library", "com.unity.addressables", "aa", "Windows");
                SyncAddressablesToTestingBuild(aaPath, projectRoot, true);
                SyncTestingBinariesToSiblingClone(projectRoot, buildDir, "z_Testing_compilation_player_2");
                Debug.Log($"[DFU Build] Testing Player build succeeded! Total time: {summary.totalTime.TotalSeconds:F1}s, Size: {summary.totalSize / (1024 * 1024)} MB");
            }
            else
            {
                Debug.LogError($"[DFU Build] Testing Player build failed ({summary.result}) with {summary.totalErrors} errors!");
                if (Application.isBatchMode)
                {
                    EditorApplication.Exit(1);
                }
            }
        }
    }
}
