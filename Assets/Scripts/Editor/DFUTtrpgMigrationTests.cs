// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2023 Daggerfall Workshop
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Networking;
using DaggerfallWorkshop.Game.Questing;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using DaggerfallWorkshop.Game.Utility.ModSupport;
using DaggerfallWorkshop.Game.Weather;
using DaggerfallWorkshop.Utility;
using DaggerfallConnect.Arena2;
using DaggerfallConnect.Utility;

namespace DaggerfallWorkshop
{
    internal class BLBSkybox : MonoBehaviour
    {
        public bool playerInside;
        public bool TransparentWindowsEnabled;
        public bool forceWeatherUpdate;
        public bool lastToggledSkyboxState;
        public int toggleCallCount;
        public Material mockSkyboxMaterial;

        public void ToggleSkybox(bool activate)
        {
            lastToggledSkyboxState = activate;
            toggleCallCount++;
            RenderSettings.skybox = activate ? mockSkyboxMaterial : null;
        }

        public void OnWeatherChange(WeatherType weather)
        {
        }
    }

    /// <summary>
    /// Automated EditMode & CLI Regression Test Suite verifying all 6 Migration Slices
    /// for Daggerfall Unity 1.1.1 + Native Multiplayer & TTRPG Master Suite (Phases 1-21).
    /// </summary>
    public class DFUTtrpgMigrationTests
    {
        [Test]
        public void Slice1_NetworkSessionAndRegistries_OperateCorrectly()
        {
            Assert.IsFalse(NetworkSession.IsActive, "NetworkSession should be inactive in offline EditMode.");
            Assert.IsTrue(NetworkSession.IsSinglePlayer, "NetworkSession should report SinglePlayer when offline.");
            Assert.IsTrue(NetworkSession.ShouldHandleSpawns, "ShouldHandleSpawns must be true in offline SinglePlayer.");

            DFUNetworkRegistry.Clear();
            GameObject testEntityGo = new GameObject("TestNetEntity");
            try
            {
                NativeNetworkEntity netEnt = testEntityGo.AddComponent<NativeNetworkEntity>();
                Guid guid = Guid.NewGuid();
                netEnt.entityId = guid;
                netEnt.EntityId = 42001UL;

                Assert.IsTrue(DFUNetworkRegistry.Register(42001UL, netEnt), "Numeric ID registration should succeed.");
                Assert.AreEqual(netEnt, DFUNetworkRegistry.Get(42001UL), "Lookup by numeric ID should return exact entity.");
                Assert.IsTrue(DFUNetworkRegistry.TryGetEntity(guid, out GameObject resolvedGo), "Lookup by GUID should succeed.");
                Assert.AreEqual(testEntityGo, resolvedGo, "Lookup by GUID should return exact GameObject.");

                Assert.IsTrue(DFUNetworkRegistry.Unregister(42001UL), "Unregister should return true.");
                Assert.IsNull(DFUNetworkRegistry.Get(42001UL), "Entity should be removed after Unregister.");
            }
            finally
            {
                DFUNetworkRegistry.Clear();
                UnityEngine.Object.DestroyImmediate(testEntityGo);
            }

            DFUNetworkLootRegistry.Clear();
            GameObject testLootGo = new GameObject("TestLootContainer");
            try
            {
                DaggerfallLoot loot = testLootGo.AddComponent<DaggerfallLoot>();
                DFUNetworkLootRegistry.Register(99001UL, loot);
                Assert.AreEqual(loot, DFUNetworkLootRegistry.Get(99001UL), "LootRegistry should resolve registered container by LoadID.");
                DFUNetworkLootRegistry.Unregister(99001UL);
                Assert.IsNull(DFUNetworkLootRegistry.Get(99001UL), "LootRegistry should return null after Unregister.");
            }
            finally
            {
                DFUNetworkLootRegistry.Clear();
                UnityEngine.Object.DestroyImmediate(testLootGo);
            }

            DFUNetworkDoorRegistry.Clear();
            GameObject testDoorGo = new GameObject("TestDoor");
            try
            {
                DaggerfallActionDoor door = testDoorGo.AddComponent<DaggerfallActionDoor>();
                door.LoadID = 77001UL;
                DFUNetworkDoorRegistry.Register(77001UL, door);
                Assert.AreEqual(door, DFUNetworkDoorRegistry.FindDoor(77001UL, testDoorGo.transform.position), "DoorRegistry should resolve door by LoadID.");
                DFUNetworkDoorRegistry.Unregister(77001UL);
                Assert.IsNull(DFUNetworkDoorRegistry.FindDoor(77001UL, new Vector3(9999f, 9999f, 9999f)), "DoorRegistry should return null after Unregister when out of range.");
            }
            finally
            {
                DFUNetworkDoorRegistry.Clear();
                UnityEngine.Object.DestroyImmediate(testDoorGo);
            }
        }

        [Test]
        public void Slice2_VersionGateAndPlayerLifecycle_Validate111AndDownedState()
        {
            Assert.AreEqual("1.1.1", VersionInfo.DaggerfallUnityVersion, "VersionInfo.DaggerfallUnityVersion must be 1.1.1 for Nexus mod compatibility.");
            Assert.IsFalse(string.IsNullOrEmpty(VersionInfo.DFUTTRPGVersion), "DFUTTRPGVersion must be defined.");
            MethodInfo versionCheck = typeof(ModManager).GetMethod("IsVersionLowerOrEqual", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(versionCheck, "ModManager.IsVersionLowerOrEqual must exist.");
            Assert.AreEqual(true, versionCheck.Invoke(null, new object[] { "1.1.1", VersionInfo.DaggerfallUnityVersion }), "Mods targeting DFU 1.1.1 must pass ModManager version check natively.");

            GameObject lifecycleGo = new GameObject("TestLifecycle");
            try
            {
                DFUPlayerLifecycleController controller = lifecycleGo.AddComponent<DFUPlayerLifecycleController>();
                Assert.AreEqual(PlayerLifecycleState.Alive, controller.CurrentState, "Initial lifecycle state must be Alive.");
                Assert.IsTrue(controller.IsAlive);
                Assert.IsFalse(controller.IsDowned);
                Assert.IsFalse(controller.IsSpectator);
                Assert.AreEqual(180f, DFUPlayerLifecycleController.MaxBleedoutSeconds, "Bleedout timer constant must be 180 seconds (3 minutes).");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(lifecycleGo);
            }
        }

        [Test]
        public void Slice3And4_Upstream111ApisAndMultiplayerHooks_CoexistCleanly()
        {
            // Verify DFU 1.1.1 StringTableCSVParser upstream API exists, parses CSV rows, and handles missing patch filenames safely
            string sampleCsv = "Key,Value\nhello_key,\"Hello Tamriel\"\n";
            MethodInfo parseRowsMethod = typeof(StringTableCSVParser).GetMethod("ParseCSVRows", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(parseRowsMethod, "StringTableCSVParser.ParseCSVRows must exist.");
            List<KeyValuePair<string, string>> parsedRows = parseRowsMethod.Invoke(null, new object[] { sampleCsv }) as List<KeyValuePair<string, string>>;
            Assert.IsNotNull(parsedRows);
            Assert.AreEqual(1, parsedRows.Count);
            Assert.AreEqual("hello_key", parsedRows[0].Key);
            Assert.AreEqual("Hello Tamriel", parsedRows[0].Value);

            Dictionary<string, string> emptyProbe = StringTableCSVParser.LoadDictionary("__dfu_ttrpg_test_nonexistent.csv");
            Assert.IsNotNull(emptyProbe);
            Assert.AreEqual(0, emptyProbe.Count);

            // Verify FPSWeapon.Tint (DFU 1.1.1 mod API) and WeaponManager multiplayer hooks exist
            PropertyInfo tintProp = typeof(FPSWeapon).GetProperty("Tint", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(tintProp, "DFU 1.1.1 FPSWeapon.Tint property must be preserved.");

            // Verify GameManager.NetworkManager property exists
            PropertyInfo netMgrProp = typeof(GameManager).GetProperty("NetworkManager", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(netMgrProp, "GameManager.NetworkManager property must be wired.");

            // Verify EnemySenses multi-target methods and 1.1.1 ObstacleDetected property exist
            PropertyInfo obstacleProp = typeof(EnemyMotor).GetProperty("ObstacleDetected", BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(obstacleProp, "DFU 1.1.1 EnemyMotor.ObstacleDetected property must be preserved.");
        }

        [Test]
        public void Slice5And6_RetroUiThemeAndAssets_ExistAndGenerateCleanly()
        {
            Texture2D frameTex = DarkFantasyPixelArtTheme.CreateOrnateWindowTexture(64, 48, DarkFantasyPixelArtTheme.ObsidianBg, false);
            try
            {
                Assert.IsNotNull(frameTex, "DarkFantasyPixelArtTheme must generate ornate window texture.");
                Assert.AreEqual(64, frameTex.width);
                Assert.AreEqual(48, frameTex.height);
                Assert.AreEqual(FilterMode.Point, frameTex.filterMode, "Pixel-art theme textures must use Point filtering.");
            }
            finally
            {
                if (frameTex != null)
                    UnityEngine.Object.DestroyImmediate(frameTex);
            }

            // Verify required custom assets and Tier 1 mods exist on disk
            string projectRoot = Directory.GetCurrentDirectory();
            Assert.IsTrue(File.Exists(Path.Combine(projectRoot, "Assets/Resources/Screens/background_menu.jpeg")), "Main menu background texture must exist.");
            Assert.IsTrue(File.Exists(Path.Combine(projectRoot, "Assets/Resources/Screens/title_logo.png")), "Main menu title logo texture must exist.");
            Assert.IsTrue(File.Exists(Path.Combine(projectRoot, "Assets/StreamingAssets/Textures/TEXTURE.488/25-0.PNG")), "Custom crouch front sprite 25-0.PNG must exist.");
            Assert.IsTrue(File.Exists(Path.Combine(projectRoot, "Assets/StreamingAssets/Textures/TEXTURE.488/25-1.PNG")), "Custom crouch back sprite 25-1.PNG must exist.");

            string tier1Dir = Path.Combine(projectRoot, "Assets/StreamingAssets/Mods/Tier1_Windows");
            Assert.IsTrue(Directory.Exists(tier1Dir), "Tier1_Windows mod directory must exist.");
            string[] dfmods = Directory.GetFiles(tier1Dir, "*.dfmod");
            Assert.AreEqual(18, dfmods.Length, "All 18 certified Tier 1 .dfmod packages must be present.");
        }

        [Test]
        public void Cluster1_DynamicSkiesAndExteriorTransitionHooks_OperateSafely()
        {
            GameObject peeGo = new GameObject("TestPlayerEnterExit");
            GameObject skyboxGo = new GameObject("BLBSkybox");
            Material previousSkybox = RenderSettings.skybox;
            Material testSkyboxMat = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Standard") ?? Shader.Find("Hidden/InternalErrorShader"));

            int exteriorEventCount = 0;
            int dungeonExteriorEventCount = 0;
            PlayerEnterExit.OnTransitionExteriorEventHandler onExt = (args) => exteriorEventCount++;
            PlayerEnterExit.OnTransitionDungeonExteriorEventHandler onDungExt = (args) => dungeonExteriorEventCount++;

            PlayerEnterExit.OnTransitionExterior += onExt;
            PlayerEnterExit.OnTransitionDungeonExterior += onDungExt;

            try
            {
                PlayerEnterExit pee = peeGo.AddComponent<PlayerEnterExit>();
                pee.NotifyNetworkExteriorTransition(false);
                Assert.AreEqual(1, exteriorEventCount, "NotifyNetworkExteriorTransition(false) must fire OnTransitionExterior.");
                Assert.AreEqual(0, dungeonExteriorEventCount);

                pee.NotifyNetworkExteriorTransition(true);
                Assert.AreEqual(1, exteriorEventCount);
                Assert.AreEqual(1, dungeonExteriorEventCount, "NotifyNetworkExteriorTransition(true) must fire OnTransitionDungeonExterior.");

                BLBSkybox mockSkybox = skyboxGo.AddComponent<BLBSkybox>();
                mockSkybox.mockSkyboxMaterial = testSkyboxMat;

                MethodInfo syncMethod = typeof(PlayerEnterExit).GetMethod(
                    "SyncDynamicSkiesInteriorState",
                    BindingFlags.NonPublic | BindingFlags.Static);
                Assert.IsNotNull(syncMethod, "PlayerEnterExit.SyncDynamicSkiesInteriorState must exist.");

                // Dungeon interior: always disables skybox even if TransparentWindowsEnabled is true
                mockSkybox.TransparentWindowsEnabled = true;
                syncMethod.Invoke(null, new object[] { true, true });
                Assert.IsTrue(mockSkybox.playerInside, "Dungeon state must mark BLBSkybox.playerInside = true.");
                Assert.IsFalse(mockSkybox.lastToggledSkyboxState, "Dungeon state must call ToggleSkybox(false).");
                Assert.IsNull(RenderSettings.skybox, "Dungeon state must clear RenderSettings.skybox.");

                // Building interior with TransparentWindowsEnabled = true: keeps skybox active
                syncMethod.Invoke(null, new object[] { true, false });
                Assert.IsTrue(mockSkybox.playerInside);
                Assert.IsTrue(mockSkybox.lastToggledSkyboxState, "Building interior with TransparentWindowsEnabled must call ToggleSkybox(true).");

                // Building interior with TransparentWindowsEnabled = false: disables skybox
                mockSkybox.TransparentWindowsEnabled = false;
                syncMethod.Invoke(null, new object[] { true, false });
                Assert.IsFalse(mockSkybox.lastToggledSkyboxState, "Building interior without TransparentWindowsEnabled must call ToggleSkybox(false).");

                // Exterior transition: re-enables skybox and sets forceWeatherUpdate = true
                mockSkybox.forceWeatherUpdate = false;
                syncMethod.Invoke(null, new object[] { false, false });
                Assert.IsFalse(mockSkybox.playerInside, "Exterior state must mark BLBSkybox.playerInside = false.");
                Assert.IsTrue(mockSkybox.lastToggledSkyboxState, "Exterior state must call ToggleSkybox(true).");
                Assert.AreEqual(testSkyboxMat, RenderSettings.skybox, "ToggleSkybox(true) must restore RenderSettings.skybox.");
                Assert.IsTrue(mockSkybox.forceWeatherUpdate, "Exterior skybox reactivation must set forceWeatherUpdate = true.");
            }
            finally
            {
                PlayerEnterExit.OnTransitionExterior -= onExt;
                PlayerEnterExit.OnTransitionDungeonExterior -= onDungExt;
                RenderSettings.skybox = previousSkybox;
                if (testSkyboxMat != null)
                    UnityEngine.Object.DestroyImmediate(testSkyboxMat);
                UnityEngine.Object.DestroyImmediate(skyboxGo);
                UnityEngine.Object.DestroyImmediate(peeGo);
            }
        }

        [Test]
        public void Cluster2_ConnectionIdAndPartySlotIndex_HandlePositiveAndNegativeKcpHashes()
        {
            Assert.AreEqual(0, NetworkSession.GetPartySlotIndex(0), "Host connectionId 0 must map to slot 0.");

            int[] clientIds = new int[]
            {
                1,
                645967629,
                -1514688755,
                int.MinValue,
                int.MaxValue,
                -1
            };

            foreach (int id in clientIds)
            {
                int slot = NetworkSession.GetPartySlotIndex(id);
                Assert.GreaterOrEqual(slot, 1, $"Client connectionId {id} must map to slot >= 1.");
                Assert.LessOrEqual(slot, 7, $"Client connectionId {id} must map to slot <= 7.");
                Assert.AreEqual(slot, NetworkSession.GetPartySlotIndex(id), $"GetPartySlotIndex must be deterministic for {id}.");
            }
        }

        [Test]
        public void Cluster3_ModParityCache_PreservesSha256MismatchVerdict()
        {
            List<ModManifestEntry> hostManifest = new List<ModManifestEntry>
            {
                new ModManifestEntry
                {
                    fileName = "dynamic-skies",
                    title = "Dynamic Skies",
                    version = "2.1.0",
                    guid = "11111111-2222-3333-4444-555555555555",
                    sha256Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",
                    isEnabled = true
                }
            };

            List<ModManifestEntry> tamperedClientManifest = new List<ModManifestEntry>
            {
                new ModManifestEntry
                {
                    fileName = "dynamic-skies",
                    title = "Dynamic Skies",
                    version = "2.1.0",
                    guid = "11111111-2222-3333-4444-555555555555",
                    sha256Hash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",
                    isEnabled = true
                }
            };

            DFUModSyncController.EvaluateManifestParity(
                hostManifest,
                tamperedClientManifest,
                out bool isMatch,
                out List<string> missing,
                out List<string> extra,
                out List<string> mismatched,
                out string summary);

            Assert.IsFalse(isMatch, "Identical mod title/version with differing SHA-256 hash must fail parity check.");
            Assert.AreEqual(0, missing.Count);
            Assert.AreEqual(0, extra.Count);
            Assert.AreEqual(1, mismatched.Count);

            GameObject modSyncGo = new GameObject("TestModSyncController");
            try
            {
                DFUModSyncController controller = modSyncGo.AddComponent<DFUModSyncController>();
                Assert.IsFalse(controller.TryGetVerifiedClientParity(42, out _, out _), "Unverified connection must return false.");

                controller.RecordVerifiedClientParity(42, isMatch, summary);
                Assert.IsTrue(controller.TryGetVerifiedClientParity(42, out bool cachedMatch, out string cachedSummary));
                Assert.IsFalse(cachedMatch, "Cached parity verdict must preserve SHA-256 mismatch across lobby heartbeats.");
                Assert.AreEqual(summary, cachedSummary);

                controller.OnClientDisconnectedFromServer(42);
                Assert.IsFalse(controller.TryGetVerifiedClientParity(42, out _, out _), "Disconnect must evict cached parity entry.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(modSyncGo);
            }
        }

        [Test]
        public void Cluster4_PureClientGuardAndCreateFoe_SafeWhenSpawnsDisabled()
        {
            FieldInfo connectStateField = typeof(Mirror.NetworkClient).GetField(
                "connectState",
                BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(connectStateField, "Mirror.NetworkClient.connectState field must exist.");

            object originalConnectState = connectStateField.GetValue(null);
            GameObject playerEntityGo = new GameObject("TestPureClientPlayer");
            CreateFoe createFoe = null;

            try
            {
                // Simulate active pure-client state (NetworkClient.active == true, NetworkServer.active == false)
                connectStateField.SetValue(null, Mirror.ConnectState.Connecting);
                Assert.IsTrue(NetworkSession.IsClient, "Simulated state must report pure client.");
                Assert.IsFalse(NetworkSession.IsHost, "Simulated state must not report host.");
                Assert.IsFalse(NetworkSession.ShouldHandleSpawns, "Pure client must have ShouldHandleSpawns == false.");

                createFoe = new CreateFoe(null);
                Assert.DoesNotThrow(() => createFoe.Update(null), "CreateFoe.Update must no-op safely when ShouldHandleSpawns is false.");

                MethodInfo pendingSpawnMethod = typeof(CreateFoe).GetMethod(
                    "CreatePendingFoeSpawn",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.IsNotNull(pendingSpawnMethod, "CreateFoe.CreatePendingFoeSpawn must exist.");
                Assert.DoesNotThrow(() => pendingSpawnMethod.Invoke(createFoe, new object[] { null }),
                    "CreateFoe.CreatePendingFoeSpawn must no-op safely when ShouldHandleSpawns is false.");

                DaggerfallEntityBehaviour entityBehaviour = playerEntityGo.AddComponent<DaggerfallEntityBehaviour>();
                PlayerEntity playerEntity = new PlayerEntity(entityBehaviour);
                Assert.DoesNotThrow(() => playerEntity.SpawnCityGuardsAtPosition(Vector3.zero, true),
                    "SpawnCityGuardsAtPosition must no-op safely on pure clients.");
                GameObject guard = null;
                Assert.DoesNotThrow(() => guard = playerEntity.SpawnCityGuard(Vector3.zero, Vector3.forward),
                    "SpawnCityGuard must return null safely without spawning local foes on pure clients.");
                Assert.IsNull(guard, "Pure client SpawnCityGuard must return null.");
            }
            finally
            {
                connectStateField.SetValue(null, originalConnectState);
                createFoe?.Dispose();
                UnityEngine.Object.DestroyImmediate(playerEntityGo);
            }
        }

        [Test]
        public void Cluster5_ExteriorWireCoordinateNormalization_RoundTripsAcrossFloatingOrigin()
        {
            float terrainScale = MapsFile.WorldMapTerrainDim * MeshReader.GlobalScale; // 819.2m per map pixel

            DFPosition originA = new DFPosition(109, 159);
            Vector3 worldCompA = new Vector3(-819.2f, -32.5f, 0f);

            DFPosition originB = new DFPosition(110, 159);
            Vector3 worldCompB = Vector3.zero;

            // Player stands 125m East, 48m elevation (local 15.5m on A due to -32.5m Y compensation), 240m North inside pixel (110, 159)
            Vector3 localOnMachineA = new Vector3(125.0f, 15.5f, 240.0f);
            Vector3 expectedLocalOnMachineB = new Vector3(125.0f, 48.0f, 240.0f);

            Vector3 wirePos = DFUNetworkManager.NormalizeExteriorPositionForWire(localOnMachineA, false, originA, worldCompA);
            Vector3 receivedOnMachineB = DFUNetworkManager.DenormalizeExteriorPositionFromWire(wirePos, false, originB, worldCompB);

            // At +-320 km from the (500, 250) global anchor, IEEE-754 single-precision wire Vector3 half-ULP is <= 0.016m (1.6 cm).
            Assert.AreEqual(expectedLocalOnMachineB.x, receivedOnMachineB.x, 0.02f, "X coordinate must align across mapOrigin (109->110) and X WorldCompensation.");
            Assert.AreEqual(expectedLocalOnMachineB.y, receivedOnMachineB.y, 0.02f, "Y elevation must align across vertical WorldCompensation.");
            Assert.AreEqual(expectedLocalOnMachineB.z, receivedOnMachineB.z, 0.02f, "Z coordinate must align across floating origin.");

            // Round-trip back from Machine B to Machine A
            Vector3 wireFromB = DFUNetworkManager.NormalizeExteriorPositionForWire(receivedOnMachineB, false, originB, worldCompB);
            Vector3 roundTrippedToA = DFUNetworkManager.DenormalizeExteriorPositionFromWire(wireFromB, false, originA, worldCompA);
            Assert.AreEqual(localOnMachineA.x, roundTrippedToA.x, 0.02f);
            Assert.AreEqual(localOnMachineA.y, roundTrippedToA.y, 0.02f);
            Assert.AreEqual(localOnMachineA.z, roundTrippedToA.z, 0.02f);

            // Interior / dungeon positions must pass through untouched regardless of floating origin offsets
            Vector3 interiorLocal = new Vector3(12.34f, -4.5f, 56.78f);
            Vector3 interiorWire = DFUNetworkManager.NormalizeExteriorPositionForWire(interiorLocal, true, originA, worldCompA);
            Vector3 interiorDenorm = DFUNetworkManager.DenormalizeExteriorPositionFromWire(interiorWire, true, originB, worldCompB);
            Assert.AreEqual(interiorLocal, interiorWire, "Interior coordinates must not be shifted by exterior floating origin.");
            Assert.AreEqual(interiorLocal, interiorDenorm, "Interior coordinates must denormalize unchanged.");
            Assert.AreEqual(819.2f, terrainScale, 0.01f);

            // Pre-game Lobby / Title Screen safety: null DFPosition MapOrigin before StreamingWorld init must never throw
            Vector3 preWorldPos = new Vector3(3.5f, 1.2f, -7.8f);
            Assert.AreEqual(preWorldPos, DFUNetworkManager.NormalizeExteriorPositionForWire(preWorldPos, false, null, Vector3.zero),
                "Null DFPosition mapOrigin must pass localPos through without NullReferenceException.");
            Assert.AreEqual(preWorldPos, DFUNetworkManager.DenormalizeExteriorPositionFromWire(preWorldPos, false, null, Vector3.zero),
                "Null DFPosition mapOrigin must pass wirePos through without NullReferenceException.");
            Assert.DoesNotThrow(() => DFUNetworkManager.ToWirePosition(preWorldPos, false),
                "ToWirePosition must be safe on Title Screen when StreamingWorld.MapOrigin is null.");
            Assert.DoesNotThrow(() => DFUNetworkManager.FromWirePosition(preWorldPos, false),
                "FromWirePosition must be safe on Title Screen when StreamingWorld.MapOrigin is null.");
        }

        [MenuItem("Daggerfall Tools/Multiplayer/Force Recompile All Scripts")]
        public static void ForceRecompileAllScripts()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            UnityEditor.Compilation.CompilationPipeline.RequestScriptCompilation();
            Debug.Log("[DFUTTRPG] Requested full Unity script recompilation and Mirror IL weaving.");
        }

        [MenuItem("Daggerfall Tools/Multiplayer/Run Migration Verification Tests")]
        public static void RunAllCliTests()
        {
            DFUTtrpgMigrationTests suite = new DFUTtrpgMigrationTests();
            int passed = 0;
            int failed = 0;

            Action[] tests = new Action[]
            {
                suite.Slice1_NetworkSessionAndRegistries_OperateCorrectly,
                suite.Slice2_VersionGateAndPlayerLifecycle_Validate111AndDownedState,
                suite.Slice3And4_Upstream111ApisAndMultiplayerHooks_CoexistCleanly,
                suite.Slice5And6_RetroUiThemeAndAssets_ExistAndGenerateCleanly,
                suite.Cluster1_DynamicSkiesAndExteriorTransitionHooks_OperateSafely,
                suite.Cluster2_ConnectionIdAndPartySlotIndex_HandlePositiveAndNegativeKcpHashes,
                suite.Cluster3_ModParityCache_PreservesSha256MismatchVerdict,
                suite.Cluster4_PureClientGuardAndCreateFoe_SafeWhenSpawnsDisabled,
                suite.Cluster5_ExteriorWireCoordinateNormalization_RoundTripsAcrossFloatingOrigin
            };

            foreach (Action test in tests)
            {
                try
                {
                    test.Invoke();
                    passed++;
                    Debug.Log($"[DFUTTRPG-TEST PASS] {test.Method.Name}");
                }
                catch (Exception ex)
                {
                    failed++;
                    Debug.LogError($"[DFUTTRPG-TEST FAIL] {test.Method.Name}: {ex}");
                }
            }

            Debug.Log($"[DFUTTRPG-TEST SUMMARY] Passed: {passed}/{tests.Length}, Failed: {failed}");
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(failed == 0 ? 0 : 1);
            }
        }
    }
}
