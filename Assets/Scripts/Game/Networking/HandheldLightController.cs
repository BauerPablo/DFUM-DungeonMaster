// Project:         Daggerfall Unity
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Web Site:        http://www.dfworkshop.net
// Description:     First-person Handheld Torch & Lantern controller with quick toggle hotkey (G),
//                  throwable burning torches/lanterns (Shift+G or Alt+G) with physics bounce,
//                  dynamic flickering light, ground pickup (IPlayerActivable), and full multiplayer sync.

using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Mirror;
using DaggerfallConnect;
using DaggerfallConnect.FallExe;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.Serialization;
using DaggerfallWorkshop.Utility;

namespace DaggerfallWorkshop.Game.Networking
{
    /// <summary>
    /// Renders first-person left-hand Torch / Lantern sprites, handles quick toggle (G) and throwing
    /// lit torches/lanterns (Shift+G / Alt+G), and replicates thrown world light sources across Host and Clients.
    /// </summary>
    public class HandheldLightController : MonoBehaviour
    {
        public static HandheldLightController Instance { get; private set; }

        public const KeyCode ToggleLightKey = KeyCode.G;

        // First-person sprite textures loaded from Assets/Resources/HUD/
        private Texture2D handTorchTex;
        private Texture2D handLanternTex;
        private Texture2D glowHaloTex;
        private bool texturesLoaded = false;

        // Smooth raise/lower & bob animation state
        private float raiseProgress = 0f; // 0 = lowered, 1 = raised
        private float bobPhase = 0f;
        private float flickerTime = 0f;
        private byte lastShownLightKind = 0; // 1=Torch, 2=Lantern, 3=Candle
        private int preferredTemplateIndex = (int)UselessItems2.Torch;

        // Eye of the Beholder 3rd-person detection cache
        private int lastEotbCheckFrame = -1;
        private bool cachedInThirdPerson = false;
        private MonoBehaviour cachedEotbMono = null;
        private FieldInfo cachedEotbThirdPersonField = null;
        private PropertyInfo cachedEotbThirdPersonProp = null;
        private bool eotbSearched = false;

        // Active thrown world lights (synced across Host & Clients)
        private readonly Dictionary<Guid, ThrownWorldLightBehaviour> activeThrownLights = new Dictionary<Guid, ThrownWorldLightBehaviour>();
        private readonly Dictionary<Guid, MsgWorldThrownLightSync> serverThrownLightRegistry = new Dictionary<Guid, MsgWorldThrownLightSync>();

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            ClearAllThrownLights();
        }

        #region Network Registration

        public void RegisterNetworkHandlers()
        {
            if (NetworkClient.active)
            {
                NetworkClient.ReplaceHandler<MsgWorldThrownLightSync>(OnClientReceiveThrownLightSync);
                NetworkClient.ReplaceHandler<MsgWorldThrownLightRemove>(OnClientReceiveThrownLightRemove);
            }
            if (NetworkServer.active)
            {
                NetworkServer.ReplaceHandler<MsgWorldThrownLightSync>(OnServerReceiveThrownLightSync);
                NetworkServer.ReplaceHandler<MsgWorldThrownLightRemove>(OnServerReceiveThrownLightRemove);
            }
        }

        public void UnregisterNetworkHandlers()
        {
            if (NetworkClient.active)
            {
                NetworkClient.UnregisterHandler<MsgWorldThrownLightSync>();
                NetworkClient.UnregisterHandler<MsgWorldThrownLightRemove>();
            }
            if (NetworkServer.active)
            {
                NetworkServer.UnregisterHandler<MsgWorldThrownLightSync>();
                NetworkServer.UnregisterHandler<MsgWorldThrownLightRemove>();
            }
            serverThrownLightRegistry.Clear();
            ClearAllThrownLights();
        }

        public void OnClientConnectedToServer(NetworkConnection conn)
        {
            if (conn == null) return;
            foreach (var kv in serverThrownLightRegistry)
                conn.Send(kv.Value);
        }

        #endregion

        #region Light Source Detection

        /// <summary>
        /// Returns local player's active light source type: 0=None, 1=Torch, 2=Lantern, 3=Candle.
        /// </summary>
        public static byte DetectLocalLightSourceKind()
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                return 0;

            DaggerfallUnityItem light = GameManager.Instance.PlayerEntity.LightSource;
            if (light == null || light.currentCondition <= 0)
                return 0;

            if (light.IsOfTemplate(ItemGroups.UselessItems2, (int)UselessItems2.Lantern))
                return 2;
            if (light.IsOfTemplate(ItemGroups.UselessItems2, (int)UselessItems2.Torch))
                return 1;
            return 3; // Candle or other modded light source
        }

        private bool IsLocalInThirdPerson()
        {
            int frame = Time.frameCount;
            if (lastEotbCheckFrame == frame)
                return cachedInThirdPerson;

            lastEotbCheckFrame = frame;
            cachedInThirdPerson = false;

            try
            {
                if (!eotbSearched)
                {
                    eotbSearched = true;
                    foreach (MonoBehaviour mb in FindObjectsOfType<MonoBehaviour>())
                    {
                        if (mb == null) continue;
                        Type t = mb.GetType();
                        if (t.Name == "EyeOfTheBeholder" || t.Name == "EyeOfTheBeholderController")
                        {
                            cachedEotbMono = mb;
                            cachedEotbThirdPersonField = t.GetField("isInThirdPerson", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                                ?? t.GetField("inThirdPerson", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            cachedEotbThirdPersonProp = t.GetProperty("IsInThirdPerson", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                                ?? t.GetProperty("isInThirdPerson", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                            break;
                        }
                    }
                }

                if (cachedEotbMono != null)
                {
                    if (cachedEotbThirdPersonProp != null)
                        cachedInThirdPerson = Convert.ToBoolean(cachedEotbThirdPersonProp.GetValue(cachedEotbMono, null));
                    else if (cachedEotbThirdPersonField != null)
                        cachedInThirdPerson = Convert.ToBoolean(cachedEotbThirdPersonField.GetValue(cachedEotbMono));
                }
            }
            catch { }

            return cachedInThirdPerson;
        }

        #endregion

        #region Update, Hotkeys & Throw

        private void Update()
        {
            if (GameManager.Instance == null || GameManager.Instance.PlayerEntity == null || GameManager.IsGamePaused)
                return;

            byte activeKind = DetectLocalLightSourceKind();
            if (activeKind != 0)
                lastShownLightKind = activeKind;

            // Animate raise/lower smoothly
            bool shouldShowHand = ShouldDrawFirstPersonHand(activeKind);
            float targetRaise = shouldShowHand ? 1f : 0f;
            raiseProgress = Mathf.MoveTowards(raiseProgress, targetRaise, Time.deltaTime * 6.5f);

            // Walk bobbing & idle breathing sway
            flickerTime += Time.deltaTime;
            bool isMoving = GameManager.Instance.PlayerMotor != null && GameManager.Instance.PlayerMotor.MoveDirection.sqrMagnitude > 0.08f;
            bool isRunning = InputManager.Instance != null && InputManager.Instance.HasAction(InputManager.Actions.Run);
            float bobSpeed = isMoving ? (isRunning ? 10.5f : 7.2f) : 1.8f;
            bobPhase += Time.deltaTime * bobSpeed;

            // Hotkey handling (only when no UI window / chat / DM menu is capturing keyboard)
            if (!CanProcessGameplayHotkey())
                return;

            if (Input.GetKeyDown(ToggleLightKey))
            {
                bool throwModifier = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)
                                  || Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

                if (throwModifier)
                    TryThrowActiveLightSource();
                else
                    ToggleLightSource();
            }
        }

        private bool CanProcessGameplayHotkey()
        {
            if (DaggerfallUI.UIManager != null && DaggerfallUI.UIManager.WindowCount > 0)
                return false;
            if (DFUNetworkManager.Instance != null && DFUNetworkManager.Instance.IsAnyGuiOpen)
                return false;
            if (DMChatController.Instance != null && DMChatController.Instance.IsChatOpen)
                return false;
            if (GUIUtility.keyboardControl != 0)
                return false;
            if (GameManager.Instance.PlayerDeath != null && GameManager.Instance.PlayerDeath.DeathInProgress)
                return false;
            if (DFUPlayerLifecycleController.Instance != null && DFUPlayerLifecycleController.Instance.IsDownedOrSpectator)
                return false;
            return true;
        }

        private bool ShouldDrawFirstPersonHand(byte activeKind)
        {
            if (activeKind == 0) return false;
            if (DaggerfallUI.UIManager != null && DaggerfallUI.UIManager.WindowCount > 0) return false;
            if (GameManager.Instance != null && GameManager.Instance.SaveLoadManager != null && GameManager.Instance.SaveLoadManager.LoadInProgress) return false;
            if (IsLocalInThirdPerson()) return false;
            if (DMModAbilitiesController.Instance != null && DMModAbilitiesController.Instance.DetectLocalWildshapeForm() != 0) return false;
            if (DFUPlayerLifecycleController.Instance != null && DFUPlayerLifecycleController.Instance.IsDownedOrSpectator) return false;
            return true;
        }

        public void ToggleLightSource()
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            if (player == null) return;

            if (player.LightSource != null)
            {
                // Extinguish / stow active light source
                preferredTemplateIndex = player.LightSource.TemplateIndex;
                string name = player.LightSource.ItemName;
                player.LightSource = null;
                DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
                DaggerfallUI.AddHUDText($"Apagas tu {name}. (Pulsa G para encender, Shift+G para lanzar)");
                return;
            }

            // Ensure item-based torch is active when toggling with G
            DaggerfallUnityItem chosen = FindBestLightSourceInInventory(player);
            if (chosen == null)
            {
                DaggerfallUI.AddHUDText("No tienes antorchas ni linternas con combustible en tu inventario.");
                return;
            }

            preferredTemplateIndex = chosen.TemplateIndex;
            player.LightSource = chosen;
            DaggerfallUI.Instance?.PlayOneShot(SoundClips.MakeItem);
            DaggerfallUI.AddHUDText($"Enciendes tu {chosen.ItemName}. (G: apagar | Shift+G: lanzar)");
        }

        private DaggerfallUnityItem FindBestLightSourceInInventory(PlayerEntity player)
        {
            if (player == null || player.Items == null)
                return null;

            DaggerfallUnityItem preferred = null;
            DaggerfallUnityItem anyTorch = null;
            DaggerfallUnityItem anyLantern = null;
            DaggerfallUnityItem anyCandle = null;

            for (int i = 0; i < player.Items.Count; i++)
            {
                DaggerfallUnityItem item = player.Items.GetItem(i);
                if (item == null || !item.IsLightSource || item.currentCondition <= 0)
                    continue;

                if (item.TemplateIndex == preferredTemplateIndex && preferred == null)
                    preferred = item;
                if (item.IsOfTemplate(ItemGroups.UselessItems2, (int)UselessItems2.Torch) && anyTorch == null)
                    anyTorch = item;
                else if (item.IsOfTemplate(ItemGroups.UselessItems2, (int)UselessItems2.Lantern) && anyLantern == null)
                    anyLantern = item;
                else if (anyCandle == null)
                    anyCandle = item;
            }

            return preferred ?? anyTorch ?? anyLantern ?? anyCandle;
        }

        public void TryThrowActiveLightSource()
        {
            PlayerEntity player = GameManager.Instance.PlayerEntity;
            Camera cam = GameManager.Instance.MainCamera;
            if (player == null || cam == null)
                return;

            DaggerfallUnityItem lightItem = player.LightSource;
            if (lightItem == null || lightItem.currentCondition <= 0)
            {
                DaggerfallUI.AddHUDText("Enciende primero una antorcha o linterna (tecla G) para poder lanzarla.");
                return;
            }

            byte lightKind = DetectLocalLightSourceKind();
            int remainingCondition = lightItem.currentCondition;
            string itemName = lightItem.ItemName;

            // Remove the thrown light source from player inventory (handle stacked torches cleanly)
            player.LightSource = null;
            if (lightItem.IsAStack())
                player.Items.SplitStack(lightItem, 1);
            else
                player.Items.RemoveItem(lightItem);

            // Launch slightly in front and left of camera with upward ballistic arc
            Vector3 startWorldPos = cam.transform.position + cam.transform.forward * 0.75f - cam.transform.right * 0.28f - Vector3.up * 0.15f;
            Vector3 velocity = cam.transform.forward * 11.5f + Vector3.up * 3.4f;

            PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
            bool isInside = pee != null && pee.IsPlayerInside;
            bool isInsideDungeon = pee != null && pee.IsPlayerInsideDungeon;
            int buildingKey = (pee != null && pee.IsPlayerInsideBuilding) ? pee.BuildingDiscoveryData.buildingKey : 0;

            Guid guid = Guid.NewGuid();
            MsgWorldThrownLightSync msg = new MsgWorldThrownLightSync
            {
                guid = guid,
                lightKind = lightKind,
                condition = remainingCondition,
                position = DFUNetworkManager.ToWirePosition(startWorldPos, isInside || isInsideDungeon),
                velocity = velocity,
                settled = false,
                isInside = isInside,
                isInsideDungeon = isInsideDungeon,
                buildingKey = buildingKey
            };

            SpawnOrUpdateThrownLightLocal(msg);

            // Replicate thrown burning light to all peers
            if (NetworkServer.active)
            {
                serverThrownLightRegistry[guid] = msg;
                foreach (var kv in NetworkServer.connections)
                {
                    if (kv.Value != null && kv.Value.connectionId != 0 && kv.Value.isReady)
                        kv.Value.Send(msg);
                }
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(msg);
            }

            DaggerfallUI.Instance?.PlayOneShot(SoundClips.SwingHighPitch);
            DaggerfallUI.AddHUDText($"Lanzas tu {itemName} encendida.");
        }

        #endregion

        #region Thrown World Light Networking & Behaviour

        private void OnServerReceiveThrownLightSync(NetworkConnection conn, MsgWorldThrownLightSync msg)
        {
            if (conn == null || msg.guid == Guid.Empty) return;
            serverThrownLightRegistry[msg.guid] = msg;
            SpawnOrUpdateThrownLightLocal(msg);

            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(msg);
            }
        }

        private void OnClientReceiveThrownLightSync(MsgWorldThrownLightSync msg)
        {
            if (NetworkSession.IsHost || msg.guid == Guid.Empty) return;
            SpawnOrUpdateThrownLightLocal(msg);
        }

        private void OnServerReceiveThrownLightRemove(NetworkConnection conn, MsgWorldThrownLightRemove msg)
        {
            if (conn == null || msg.guid == Guid.Empty) return;
            serverThrownLightRegistry.Remove(msg.guid);
            RemoveThrownLightLocal(msg.guid);

            foreach (var kv in NetworkServer.connections)
            {
                if (kv.Key != conn.connectionId && kv.Value != null && kv.Value.isReady)
                    kv.Value.Send(msg);
            }
        }

        private void OnClientReceiveThrownLightRemove(MsgWorldThrownLightRemove msg)
        {
            if (NetworkSession.IsHost || msg.guid == Guid.Empty) return;
            RemoveThrownLightLocal(msg.guid);
        }

        internal void NotifyThrownLightSettled(Guid guid, Vector3 worldPos, bool isInside, bool isInsideDungeon, int buildingKey, byte lightKind, int condition)
        {
            if (!NetworkServer.active || guid == Guid.Empty)
                return;

            // Update server registry with final resting floor position for late-joiners
            if (serverThrownLightRegistry.ContainsKey(guid))
            {
                serverThrownLightRegistry[guid] = new MsgWorldThrownLightSync
                {
                    guid = guid,
                    lightKind = lightKind,
                    condition = condition,
                    position = DFUNetworkManager.ToWirePosition(worldPos, isInside || isInsideDungeon),
                    velocity = Vector3.zero,
                    settled = true,
                    isInside = isInside,
                    isInsideDungeon = isInsideDungeon,
                    buildingKey = buildingKey
                };
            }
        }

        internal void BroadcastThrownLightRemoved(Guid guid)
        {
            if (guid == Guid.Empty) return;
            RemoveThrownLightLocal(guid);

            MsgWorldThrownLightRemove rm = new MsgWorldThrownLightRemove { guid = guid };
            if (NetworkServer.active)
            {
                serverThrownLightRegistry.Remove(guid);
                NetworkServer.SendToAll(rm);
            }
            else if (NetworkClient.isConnected)
            {
                NetworkClient.Send(rm);
            }
        }

        private void SpawnOrUpdateThrownLightLocal(MsgWorldThrownLightSync msg)
        {
            if (activeThrownLights.TryGetValue(msg.guid, out ThrownWorldLightBehaviour existing) && existing != null)
                return;

            Vector3 localPos = DFUNetworkManager.FromWirePosition(msg.position, msg.isInside || msg.isInsideDungeon);
            GameObject root = new GameObject($"ThrownLight_{(msg.lightKind == 2 ? "Lantern" : "Torch")}_{msg.guid.ToString().Substring(0, 6)}");
            root.transform.position = localPos;

            // Add classic Daggerfall world billboard sprite for Torch / Lantern / Candle
            int archive = 210;
            int record = 0;
            try
            {
                if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.ItemHelper != null)
                {
                    int tplIdx = msg.lightKind == 2 ? (int)UselessItems2.Lantern : (msg.lightKind == 1 ? (int)UselessItems2.Torch : (int)UselessItems2.Candle);
                    ItemTemplate tpl = DaggerfallUnity.Instance.ItemHelper.GetItemTemplate(tplIdx);
                    if (tpl.worldTextureArchive > 0)
                    {
                        archive = tpl.worldTextureArchive;
                        record = tpl.worldTextureRecord;
                    }
                }
            }
            catch { }

            GameObject spriteGo = new GameObject("LightBillboard");
            spriteGo.transform.SetParent(root.transform, false);
            spriteGo.transform.localPosition = new Vector3(0f, 0.28f, 0f);
            DaggerfallBillboard bb = spriteGo.AddComponent<DaggerfallBillboard>();
            bb.SetMaterial(archive, record);

            // Dynamic warm flickering Point Light
            GameObject lightGo = new GameObject("LightEmitter");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.55f, 0f);
            Light pt = lightGo.AddComponent<Light>();
            pt.type = LightType.Point;
            pt.color = msg.lightKind == 2 ? new Color(1.0f, 0.80f, 0.42f) : new Color(1.0f, 0.62f, 0.22f);
            pt.range = msg.lightKind == 2 ? 18f : 14f;
            pt.intensity = msg.lightKind == 2 ? 1.55f : 1.75f;
            pt.shadows = (DaggerfallUnity.Settings != null && DaggerfallUnity.Settings.EnableSpellShadows) ? LightShadows.Soft : LightShadows.None;

            // Burning flame accent sphere above torch/lantern so it reads unmistakably even at distance
            GameObject flameGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flameGo.name = "FlameCore";
            Destroy(flameGo.GetComponent<Collider>());
            flameGo.transform.SetParent(root.transform, false);
            flameGo.transform.localPosition = new Vector3(0f, msg.lightKind == 2 ? 0.34f : 0.48f, 0f);
            flameGo.transform.localScale = msg.lightKind == 2 ? Vector3.one * 0.14f : new Vector3(0.14f, 0.22f, 0.14f);
            Renderer flameR = flameGo.GetComponent<Renderer>();
            if (flameR != null)
            {
                Shader unlit = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
                Material mat = new Material(unlit);
                mat.color = msg.lightKind == 2 ? new Color(1f, 0.88f, 0.45f, 1f) : new Color(1f, 0.55f, 0.12f, 1f);
                flameR.material = mat;
                flameR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                flameR.receiveShadows = false;
            }

            // Trigger collider so any player can click the thrown torch/lantern to pick it back up!
            SphereCollider pickCol = root.AddComponent<SphereCollider>();
            pickCol.center = new Vector3(0f, 0.30f, 0f);
            pickCol.radius = 0.42f;
            pickCol.isTrigger = true;

            ThrownWorldLightBehaviour beh = root.AddComponent<ThrownWorldLightBehaviour>();
            beh.Initialize(msg, pt, flameGo.transform);

            if (!msg.isInside && !msg.isInsideDungeon && GameManager.Instance != null && GameManager.Instance.StreamingWorld != null)
                GameManager.Instance.StreamingWorld.TrackLooseObject(root, true);

            activeThrownLights[msg.guid] = beh;
        }

        private void RemoveThrownLightLocal(Guid guid)
        {
            if (activeThrownLights.TryGetValue(guid, out ThrownWorldLightBehaviour beh))
            {
                activeThrownLights.Remove(guid);
                if (beh != null && beh.gameObject != null)
                    Destroy(beh.gameObject);
            }
        }

        private void ClearAllThrownLights()
        {
            foreach (var kv in activeThrownLights)
            {
                if (kv.Value != null && kv.Value.gameObject != null)
                    Destroy(kv.Value.gameObject);
            }
            activeThrownLights.Clear();
        }

        /// <summary>
        /// Ballistic physics + flickering point light + clickable pickup (IPlayerActivable) for thrown torches & lanterns.
        /// </summary>
        public sealed class ThrownWorldLightBehaviour : MonoBehaviour, IPlayerActivable
        {
            private Guid lightGuid;
            private byte lightKind;
            private int remainingCondition;
            private Vector3 velocity;
            private bool settled;
            private bool isInside;
            private bool isInsideDungeon;
            private int buildingKey;
            private Light pointLight;
            private Transform flameTransform;
            private float baseIntensity;
            private float fuelTickTimer;
            private float flickerSeed;
            private bool pickedUp;

            public void Initialize(MsgWorldThrownLightSync msg, Light pt, Transform flame)
            {
                lightGuid = msg.guid;
                lightKind = msg.lightKind;
                remainingCondition = Mathf.Max(1, msg.condition);
                velocity = msg.velocity;
                settled = msg.settled;
                isInside = msg.isInside;
                isInsideDungeon = msg.isInsideDungeon;
                buildingKey = msg.buildingKey;
                pointLight = pt;
                flameTransform = flame;
                baseIntensity = pt != null ? pt.intensity : 1.6f;
                flickerSeed = UnityEngine.Random.Range(0f, 100f);

                if (settled)
                    SnapToGround();
            }

            private void Update()
            {
                // Cell visibility matching local player
                if (GameManager.Instance != null && GameManager.Instance.PlayerEnterExit != null)
                {
                    PlayerEnterExit pee = GameManager.Instance.PlayerEnterExit;
                    bool localInside = pee.IsPlayerInside;
                    bool localDungeon = pee.IsPlayerInsideDungeon;
                    int localBldg = pee.IsPlayerInsideBuilding ? pee.BuildingDiscoveryData.buildingKey : 0;
                    bool sameCell = (localInside == isInside) && (localDungeon == isInsideDungeon) && (!localInside || localDungeon || localBldg == buildingKey);

                    if (pointLight != null) pointLight.enabled = sameCell;
                    for (int i = 0; i < transform.childCount; i++)
                    {
                        Transform ch = transform.GetChild(i);
                        if (ch.gameObject.activeSelf != sameCell)
                            ch.gameObject.SetActive(sameCell);
                    }
                    if (!sameCell)
                        return;
                }

                // Ballistic flight with wall/floor bounce
                if (!settled)
                {
                    float dt = Mathf.Min(Time.deltaTime, 0.05f);
                    velocity += Vector3.down * 18.5f * dt;
                    Vector3 step = velocity * dt;
                    float dist = step.magnitude;

                    if (dist > 0.001f)
                    {
                        int playerLayer = LayerMask.NameToLayer("Player");
                        int mask = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;
                        if (Physics.SphereCast(transform.position, 0.14f, step / dist, out RaycastHit hit, dist + 0.08f, mask, QueryTriggerInteraction.Ignore))
                        {
                            transform.position = hit.point + hit.normal * 0.14f;
                            if (hit.normal.y > 0.55f)
                            {
                                // Hit floor: damp bounce and settle quickly
                                velocity = Vector3.Reflect(velocity, hit.normal) * 0.28f;
                                if (velocity.magnitude < 1.8f)
                                {
                                    velocity = Vector3.zero;
                                    settled = true;
                                    transform.position = hit.point + Vector3.up * 0.04f;
                                    DaggerfallUI.Instance?.PlayOneShot(SoundClips.PlayerFootstepWood1);
                                    HandheldLightController.Instance?.NotifyThrownLightSettled(lightGuid, transform.position, isInside, isInsideDungeon, buildingKey, lightKind, remainingCondition);
                                }
                            }
                            else
                            {
                                // Ricochet cleanly off wall
                                velocity = Vector3.Reflect(velocity, hit.normal) * 0.40f;
                                DaggerfallUI.Instance?.PlayOneShot(SoundClips.PlayerFootstepWood1);
                            }
                        }
                        else
                        {
                            transform.position += step;
                        }
                    }
                }

                // Organic warm fire flicker
                float t = Time.time * 7.5f + flickerSeed;
                float flicker = 0.88f + 0.12f * Mathf.Sin(t) + 0.06f * Mathf.Sin(t * 2.3f);
                if (pointLight != null)
                    pointLight.intensity = baseIntensity * flicker;
                if (flameTransform != null)
                {
                    float s = lightKind == 2 ? 0.13f : 0.14f;
                    flameTransform.localScale = new Vector3(s * (0.9f + 0.15f * flicker), s * (lightKind == 2 ? 1.0f : 1.65f) * flicker, s * (0.9f + 0.15f * flicker));
                }

                // Fuel burn (every 60s of real time burns 1 condition unit, matching DFU's EnablePlayerTorch)
                fuelTickTimer += Time.deltaTime;
                if (fuelTickTimer >= 60f)
                {
                    fuelTickTimer = 0f;
                    remainingCondition--;
                    if (remainingCondition <= 0)
                    {
                        if (!NetworkSession.IsActive || NetworkSession.IsHost)
                            HandheldLightController.Instance?.BroadcastThrownLightRemoved(lightGuid);
                        else
                            Destroy(gameObject);
                    }
                }
            }

            private void SnapToGround()
            {
                int playerLayer = LayerMask.NameToLayer("Player");
                int mask = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;
                if (Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 10f, mask, QueryTriggerInteraction.Ignore))
                    transform.position = hit.point + Vector3.up * 0.04f;
            }

            public void Activate(RaycastHit hit)
            {
                if (pickedUp || GameManager.Instance == null || GameManager.Instance.PlayerEntity == null)
                    return;

                pickedUp = true;
                int tpl = lightKind == 2 ? (int)UselessItems2.Lantern : (lightKind == 1 ? (int)UselessItems2.Torch : (int)UselessItems2.Candle);
                DaggerfallUnityItem item = ItemBuilder.CreateItem(ItemGroups.UselessItems2, tpl);
                if (item != null)
                {
                    item.currentCondition = Mathf.Clamp(remainingCondition, 1, Mathf.Max(1, item.maxCondition));
                    GameManager.Instance.PlayerEntity.Items.AddItem(item);
                    DaggerfallUI.Instance?.PlayOneShot(SoundClips.MakeItem);
                    DaggerfallUI.AddHUDText($"Recoges la {item.ItemName}.");
                }

                HandheldLightController.Instance?.BroadcastThrownLightRemoved(lightGuid);
            }
        }

        #endregion

        #region First-Person Left-Hand HUD Rendering

        private void EnsureTexturesLoaded()
        {
            if (texturesLoaded)
                return;
            texturesLoaded = true;

            handTorchTex = Resources.Load<Texture2D>("HUD/fp_hand_torch");
            if (handTorchTex != null) handTorchTex.filterMode = FilterMode.Point;

            handLanternTex = Resources.Load<Texture2D>("HUD/fp_hand_lantern");
            if (handLanternTex != null) handLanternTex.filterMode = FilterMode.Point;

            glowHaloTex = CreateSoftGlowTexture(64);
        }

        private static Texture2D CreateSoftGlowTexture(int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            float half = size * 0.5f;
            Color32[] pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * a;
                    pixels[y * size + x] = new Color32(255, 195, 95, (byte)(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        private void OnGUI()
        {
            if (raiseProgress <= 0.005f)
                return;
            if (Event.current == null || Event.current.type != EventType.Repaint)
                return;
            if (GameManager.Instance == null || GameManager.IsGamePaused)
                return;
            if (DaggerfallUI.UIManager != null && DaggerfallUI.UIManager.WindowCount > 0)
                return;
            if (DFUNetworkManager.Instance != null && DFUNetworkManager.Instance.IsAnyGuiOpen)
                return;

            EnsureTexturesLoaded();

            bool isLantern = (lastShownLightKind == 2);
            Texture2D sprite = isLantern ? (handLanternTex ?? handTorchTex) : (handTorchTex ?? handLanternTex);
            if (sprite == null)
                return;

            GUI.depth = 1;

            Rect screenRect = (DaggerfallUI.Instance != null && DaggerfallUI.Instance.CustomScreenRect != null)
                ? DaggerfallUI.Instance.CustomScreenRect.Value
                : new Rect(0, 0, Screen.width, Screen.height);

            float hudOffsetY = 0f;
            if (DaggerfallUI.Instance != null && DaggerfallUI.Instance.DaggerfallHUD != null &&
                DaggerfallUnity.Settings != null && DaggerfallUnity.Settings.LargeHUD &&
                (DaggerfallUnity.Settings.LargeHUDUndockedOffsetWeapon || DaggerfallUnity.Settings.LargeHUDDocked))
            {
                hudOffsetY = DaggerfallUI.Instance.DaggerfallHUD.LargeHUD.ScreenHeight;
            }

            // Classic retro FP scale (proportional to screen height, anchored cleanly at bottom-left)
            float spriteH = screenRect.height * (isLantern ? 0.56f : 0.62f);
            float aspect = (sprite.height > 0) ? ((float)sprite.width / sprite.height) : 1f;
            float spriteW = spriteH * aspect;

            bool isMoving = GameManager.Instance.PlayerMotor != null && GameManager.Instance.PlayerMotor.MoveDirection.sqrMagnitude > 0.08f;
            float bobAmpX = (isMoving ? 0.012f : 0.003f) * screenRect.width;
            float bobAmpY = (isMoving ? 0.018f : 0.005f) * screenRect.height;
            float bobX = Mathf.Sin(bobPhase) * bobAmpX;
            float bobY = Mathf.Abs(Mathf.Cos(bobPhase)) * bobAmpY;

            // Smooth ease-out slide up from bottom edge
            float eased = 1f - Mathf.Pow(1f - raiseProgress, 3f);
            float slideDownY = (1f - eased) * (spriteH * 0.85f);

            // Lantern bracer exits flush at the bottom-left corner; keep slight negative X bleed so bob never exposes seam
            float baseOffsetX = isLantern ? (-bobAmpX) : (screenRect.width * 0.02f);
            float drawX = screenRect.x + baseOffsetX + bobX;
            float drawY = screenRect.y + screenRect.height - spriteH - hudOffsetY + (spriteH * 0.04f) + bobY + slideDownY;

            // Flickering warm glow halo behind/around flame or lantern glass
            float flicker = 0.82f + 0.18f * Mathf.Sin(flickerTime * 11.5f) + 0.08f * Mathf.Sin(flickerTime * 23.1f);
            if (glowHaloTex != null && eased > 0.25f)
            {
                float haloSize = spriteW * (isLantern ? 0.78f : 0.90f) * (0.94f + 0.08f * flicker);
                float haloCenterX = drawX + spriteW * (isLantern ? 0.72f : 0.50f);
                float haloCenterY = drawY + spriteH * (isLantern ? 0.68f : 0.22f);
                Rect haloRect = new Rect(haloCenterX - haloSize * 0.5f, haloCenterY - haloSize * 0.5f, haloSize, haloSize);

                Color prevCol = GUI.color;
                GUI.color = isLantern
                    ? new Color(1.0f, 0.82f, 0.42f, 0.30f * eased * flicker)
                    : new Color(1.0f, 0.58f, 0.18f, 0.36f * eased * flicker);
                GUI.DrawTexture(haloRect, glowHaloTex);
                GUI.color = prevCol;
            }

            // Draw the retro pixel-art left hand + Torch or Lantern
            Color oldColor = GUI.color;
            float warmTint = 0.94f + 0.06f * flicker;
            GUI.color = new Color(1f, warmTint, warmTint * 0.96f, 1f);
            GUI.DrawTexture(new Rect(drawX, drawY, spriteW, spriteH), sprite, ScaleMode.StretchToFill, true);
            GUI.color = oldColor;
        }

        #endregion
    }
}
