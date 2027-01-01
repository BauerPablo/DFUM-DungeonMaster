// Project:         Daggerfall Unity
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Web Site:        http://www.dfworkshop.net
// Author:          Antigravity / DFU-Multiplayer Team
// Description:     Tactical RTS Spawner & Ghost Placement Preview Controller for DM (Phase 16).

using System;
using System.Collections.Generic;
using UnityEngine;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.UserInterfaceWindows;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Utility;

namespace DaggerfallWorkshop.Game.Networking
{
    /// <summary>
    /// Provides the Dungeon Master with real-time RTS-style placement of monsters, NPCs, and creatures.
    /// Manages a purely local ghost preview with collision & slope validation, mouse-wheel rotation,
    /// and authoritative host spawn confirmation. Zero network traffic while previewing.
    /// </summary>
    public class DMRtsPlacementController : MonoBehaviour
    {
        public static DMRtsPlacementController Instance { get; private set; }

        private bool isPlacing = false;
        public bool IsPlacing => isPlacing;

        private enum RtsPlacementMode
        {
            Enemy = 0,
            WaterBoat = 1,
            Airship = 2
        }

        private RtsPlacementMode placementMode = RtsPlacementMode.Enemy;
        private MobileTypes activeEnemyType = MobileTypes.SkeletalWarrior;
        private float activeHpMultiplier = 1.0f;
        private int activeBoatVariant = 0;
        private int activeBoatTargetConnId = 0;
        private int activeAirshipSize = 1;
        private float activeAirshipHeightOffset = 10f;
        private float currentFacingAngle = 0f;

        private GameObject ghostRoot = null;
        private GameObject placementRing = null;
        private GameObject directionPointer = null;
        private Material ringMaterial = null;
        private Material pointerMaterial = null;
        private Material boatGhostMaterial = null;
        private MeshRenderer ghostBillboardRenderer = null;

        private bool isPositionValid = false;
        private Vector3 currentHitPoint = Vector3.zero;
        private Vector3 currentHitNormal = Vector3.up;

        private readonly Color validColor = new Color(0.15f, 0.95f, 0.25f, 0.6f);
        private readonly Color invalidColor = new Color(0.95f, 0.15f, 0.15f, 0.65f);
        private readonly Color validGhostColor = new Color(0.7f, 1f, 0.7f, 0.75f);
        private readonly Color invalidGhostColor = new Color(1f, 0.35f, 0.35f, 0.75f);

        private const float MaxRaycastDistance = 150f;
        private const float MaxWalkableSlopeAngle = 50f;
        private const float RotationStepDegrees = 15f;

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
            CancelPlacement();
            if (Instance == this)
                Instance = null;
        }

        private void OnApplicationQuit()
        {
            CancelPlacement();
        }

        /// <summary>
        /// Initiates RTS tactical placement mode for the specified enemy and HP scale.
        /// </summary>
        public void StartPlacement(MobileTypes enemyType, float hpMultiplier = 1.0f)
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                DaggerfallUI.AddHUDText("[RTS Spawner] Solo el Host/Servidor (DM) puede colocar entidades tácticas.");
                return;
            }

            if (isPlacing)
            {
                CancelPlacement();
            }

            placementMode = RtsPlacementMode.Enemy;
            activeEnemyType = enemyType;
            activeHpMultiplier = Mathf.Clamp(hpMultiplier, 0.5f, 10.0f);

            Camera cam = GetActiveCamera();
            currentFacingAngle = cam != null ? cam.transform.eulerAngles.y : 0f;

            if (!CreateLocalGhostPreview(enemyType))
            {
                DaggerfallUI.AddHUDText("[RTS Spawner] Error al instanciar vista previa del monstruo.");
                return;
            }

            isPlacing = true;
            DaggerfallUI.AddHUDText($"[RTS Spawner] Colocación Táctica: {DFUNetworkManager.GetEnemyDisplayName(enemyType)}. Rueda/Q-E=Rotar | Click Izq=Colocar (Shift=Múltiple) | Click Der/Esc=Cancelar.");
            DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
        }

        /// <summary>
        /// Initiates RTS tactical ghost placement mode for a Come Sail Away water boat.
        /// </summary>
        public void StartBoatPlacement(int boatVariant = 0, int targetConnId = 0)
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                DaggerfallUI.AddHUDText("[RTS Barco] Solo el Host/Servidor (DM) puede colocar barcos en modo RTS.");
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
            {
                DaggerfallUI.AddHUDText("[RTS Barco] Debes estar en exteriores para colocar un barco en el agua.");
                return;
            }

            if (isPlacing)
            {
                CancelPlacement();
            }

            placementMode = RtsPlacementMode.WaterBoat;
            activeBoatVariant = Mathf.Clamp(boatVariant, 0, 6);
            activeBoatTargetConnId = targetConnId;

            Camera cam = GetActiveCamera();
            currentFacingAngle = cam != null ? cam.transform.eulerAngles.y : 0f;

            CreateBoatGhostPreview();

            isPlacing = true;
            DaggerfallUI.AddHUDText($"[RTS Barco] Colocación Táctica de Bote (Variante {activeBoatVariant}). Rueda/Q-E=Rotar | Click Izq=Colocar en agua | Click Der/Esc=Cancelar.");
            DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
        }

        /// <summary>
        /// Initiates RTS tactical ghost placement mode for an Airships floating airship.
        /// </summary>
        public void StartAirshipPlacement(int shipSize = 1)
        {
            if (!NetworkSession.ShouldHandleSpawns)
            {
                DaggerfallUI.AddHUDText("[RTS Aeronave] Solo el Host/Servidor (DM) puede colocar barcos flotantes.");
                return;
            }

            if (GameManager.Instance != null && GameManager.Instance.PlayerEnterExit != null && GameManager.Instance.PlayerEnterExit.IsPlayerInside)
            {
                DaggerfallUI.AddHUDText("[RTS Aeronave] Debes estar en exteriores para colocar un barco flotante.");
                return;
            }

            if (isPlacing)
                CancelPlacement();

            placementMode = RtsPlacementMode.Airship;
            activeAirshipSize = Mathf.Clamp(shipSize, 1, 3);
            activeAirshipHeightOffset = activeAirshipSize == 1 ? 8f : (activeAirshipSize == 2 ? 14f : 22f);

            Camera cam = GetActiveCamera();
            currentFacingAngle = cam != null ? cam.transform.eulerAngles.y : 0f;

            CreateAirshipGhostPreview(activeAirshipSize);

            isPlacing = true;
            string sizeLabel = activeAirshipSize == 1 ? "Pequeña" : (activeAirshipSize == 2 ? "Mediana" : "Grande");
            DaggerfallUI.AddHUDText($"[RTS Aeronave] Barco Flotante ({sizeLabel}). Rueda/Q-E=Rotar | R/F=Altura | Click Izq=Colocar | Click Der/Esc=Cancelar.");
            DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
        }

        /// <summary>
        /// Cancels active placement and destroys all local preview objects without network footprint.
        /// </summary>
        public void CancelPlacement()
        {
            isPlacing = false;
            isPositionValid = false;

            if (ghostRoot != null)
            {
                Destroy(ghostRoot);
                ghostRoot = null;
            }
            if (placementRing != null)
            {
                Destroy(placementRing);
                placementRing = null;
            }
            if (ringMaterial != null)
            {
                Destroy(ringMaterial);
                ringMaterial = null;
            }
            if (pointerMaterial != null)
            {
                Destroy(pointerMaterial);
                pointerMaterial = null;
            }
            if (boatGhostMaterial != null)
            {
                Destroy(boatGhostMaterial);
                boatGhostMaterial = null;
            }
            ghostBillboardRenderer = null;
        }

        private void Update()
        {
            if (!isPlacing)
                return;

            // Cancellation inputs
            if (Input.GetMouseButtonDown(1) || Input.GetKeyDown(KeyCode.Escape))
            {
                CancelPlacement();
                DaggerfallUI.AddHUDText("[RTS Spawner] Colocación cancelada.");
                DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
                return;
            }

            Camera cam = GetActiveCamera();
            if (cam == null)
                return;

            // Raycast surface hit from mouse cursor or center of screen
            Ray ray;
            if (Cursor.lockState != CursorLockMode.Locked)
                ray = cam.ScreenPointToRay(Input.mousePosition);
            else
                ray = new Ray(cam.transform.position, cam.transform.forward);

            bool hitSomething = Physics.Raycast(ray, out RaycastHit hit, MaxRaycastDistance, ~0, QueryTriggerInteraction.Ignore);

            // In WaterBoat mode, also intersect the horizontal water plane so open ocean can be aimed directly
            Vector3 placementPoint = Vector3.zero;
            Vector3 placementNormal = Vector3.up;
            bool hasPlacementTarget = false;

            if (placementMode == RtsPlacementMode.WaterBoat)
            {
                float waterLevel = DMModAbilitiesController.Instance != null
                    ? DMModAbilitiesController.Instance.GetComeSailAwayWaterLevel()
                    : 0f;

                if (hitSomething)
                {
                    placementPoint = new Vector3(hit.point.x, waterLevel, hit.point.z);
                    placementNormal = Vector3.up;
                    hasPlacementTarget = true;
                }
                else
                {
                    Plane waterPlane = new Plane(Vector3.up, new Vector3(0f, waterLevel, 0f));
                    if (waterPlane.Raycast(ray, out float enterDist) && enterDist > 1f && enterDist <= MaxRaycastDistance)
                    {
                        placementPoint = ray.GetPoint(enterDist);
                        placementPoint.y = waterLevel;
                        placementNormal = Vector3.up;
                        hasPlacementTarget = true;
                    }
                }
            }
            else if (placementMode == RtsPlacementMode.Airship)
            {
                if (Input.GetKey(KeyCode.R))
                    activeAirshipHeightOffset = Mathf.Clamp(activeAirshipHeightOffset + 12f * Time.unscaledDeltaTime, 2f, 80f);
                if (Input.GetKey(KeyCode.F))
                    activeAirshipHeightOffset = Mathf.Clamp(activeAirshipHeightOffset - 12f * Time.unscaledDeltaTime, 2f, 80f);

                if (hitSomething)
                {
                    placementPoint = hit.point + Vector3.up * activeAirshipHeightOffset;
                    placementNormal = Vector3.up;
                    hasPlacementTarget = true;
                }
                else
                {
                    placementPoint = cam.transform.position + cam.transform.forward * 35f;
                    placementNormal = Vector3.up;
                    hasPlacementTarget = true;
                }
            }
            else if (hitSomething)
            {
                placementPoint = hit.point;
                placementNormal = hit.normal;
                hasPlacementTarget = true;
            }

            if (hasPlacementTarget)
            {
                if (ghostRoot != null) ghostRoot.SetActive(true);
                if (placementRing != null) placementRing.SetActive(true);

                currentHitPoint = placementPoint;
                currentHitNormal = placementNormal;

                // Rotation adjustment via mouse wheel or Q / E
                float scroll = Input.mouseScrollDelta.y;
                if (Mathf.Abs(scroll) > 0.05f)
                {
                    currentFacingAngle = (currentFacingAngle + scroll * RotationStepDegrees) % 360f;
                    if (currentFacingAngle < 0f) currentFacingAngle += 360f;
                }
                if (Input.GetKey(KeyCode.Q))
                {
                    currentFacingAngle = (currentFacingAngle - 90f * Time.unscaledDeltaTime) % 360f;
                    if (currentFacingAngle < 0f) currentFacingAngle += 360f;
                }
                if (Input.GetKey(KeyCode.E))
                {
                    currentFacingAngle = (currentFacingAngle + 90f * Time.unscaledDeltaTime) % 360f;
                    if (currentFacingAngle < 0f) currentFacingAngle += 360f;
                }

                Quaternion rot = Quaternion.Euler(0f, currentFacingAngle, 0f);

                // Position ghost upright on ground/water
                if (ghostRoot != null)
                {
                    ghostRoot.transform.position = placementPoint + Vector3.up * 0.05f;
                    ghostRoot.transform.rotation = rot;
                }

                // Position placement indicator ring
                if (placementRing != null)
                {
                    placementRing.transform.position = placementPoint + Vector3.up * 0.02f;
                    placementRing.transform.rotation = rot;
                }

                if (placementMode == RtsPlacementMode.WaterBoat || placementMode == RtsPlacementMode.Airship)
                {
                    isPositionValid = true;
                }
                else
                {
                    // Placement Validation for Enemies/NPCs
                    float slopeAngle = Vector3.Angle(placementNormal, Vector3.up);
                    bool slopeOk = slopeAngle <= MaxWalkableSlopeAngle;

                    // Overlap test
                    Vector3 capBottom = placementPoint + Vector3.up * 0.25f;
                    Vector3 capTop = placementPoint + Vector3.up * 1.6f;
                    Collider[] overlaps = Physics.OverlapCapsule(capBottom, capTop, 0.45f, ~0, QueryTriggerInteraction.Ignore);

                    bool isBlocked = false;
                    foreach (var col in overlaps)
                    {
                        if (col == null) continue;
                        if (ghostRoot != null && col.transform.IsChildOf(ghostRoot.transform)) continue;
                        if (placementRing != null && col.transform.IsChildOf(placementRing.transform)) continue;
                        if (hitSomething && col.gameObject == hit.collider.gameObject) continue; // Surface being placed upon

                        // Block if intersecting character controllers or physical solids
                        if (col is CharacterController || col is BoxCollider || col is CapsuleCollider || col is SphereCollider)
                        {
                            isBlocked = true;
                            break;
                        }
                    }

                    isPositionValid = slopeOk && !isBlocked;
                }

                // Update visual feedback
                Color ringCol = isPositionValid ? validColor : invalidColor;
                if (ringMaterial != null) ringMaterial.color = ringCol;

                Color ghostCol = isPositionValid ? validGhostColor : invalidGhostColor;
                if (ghostBillboardRenderer != null && ghostBillboardRenderer.material != null)
                {
                    ghostBillboardRenderer.material.color = ghostCol;
                }
                if (boatGhostMaterial != null)
                {
                    boatGhostMaterial.color = new Color(ghostCol.r, ghostCol.g, ghostCol.b, 0.45f);
                }

                // Confirm placement on Left Click
                if (Input.GetMouseButtonDown(0))
                {
                    if (isPositionValid)
                    {
                        ConfirmPlacement();
                    }
                    else
                    {
                        DaggerfallUI.AddHUDText("[RTS Spawner] Ubicación inválida u obstruida.");
                        DaggerfallUI.Instance?.PlayOneShot(SoundClips.ButtonClick);
                    }
                }
            }
            else
            {
                // Aiming at sky or out of range
                isPositionValid = false;
                if (ghostRoot != null) ghostRoot.SetActive(false);
                if (placementRing != null) placementRing.SetActive(false);
            }
        }

        private void ConfirmPlacement()
        {
            Quaternion spawnRot = Quaternion.Euler(0f, currentFacingAngle, 0f);

            if (placementMode == RtsPlacementMode.WaterBoat)
            {
                Vector3 forwardDir = spawnRot * Vector3.forward;
                if (DMModAbilitiesController.Instance != null)
                {
                    DMModAbilitiesController.Instance.SpawnAndSyncBoatAtWorldPosition(currentHitPoint, forwardDir, activeBoatVariant);
                    DaggerfallUI.Instance?.PlayOneShot(SoundClips.MakeItem);
                }

                bool boatShiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (!boatShiftHeld)
                    CancelPlacement();
                else
                    DaggerfallUI.AddHUDText($"[RTS Barco] Bote colocado (Variante {activeBoatVariant}). Modo continuo activo (Shift).");
                return;
            }

            if (placementMode == RtsPlacementMode.Airship)
            {
                if (DMModAbilitiesController.Instance != null)
                {
                    DMModAbilitiesController.Instance.SpawnAndSyncAirshipAtWorldPosition(currentHitPoint, spawnRot, activeAirshipSize);
                    DaggerfallUI.Instance?.PlayOneShot(SoundClips.MakeItem);
                }
                CancelPlacement();
                return;
            }

            Vector3 spawnPos = currentHitPoint + Vector3.up * 0.15f;
            MobileTypes toSpawn = activeEnemyType;
            float hpMult = activeHpMultiplier;

            // Authoritatively spawn on Host
            if (DFUNetworkManager.Instance != null)
            {
                DFUNetworkManager.Instance.SpawnEnemyAtPlacement(toSpawn, spawnPos, spawnRot, hpMult);
                DaggerfallUI.Instance?.PlayOneShot(SoundClips.MakeItem);
            }

            // If holding Shift, keep placing additional units (RTS queue placement)
            bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!shiftHeld)
            {
                CancelPlacement();
            }
            else
            {
                DaggerfallUI.AddHUDText($"[RTS Spawner] Invocado {DFUNetworkManager.GetEnemyDisplayName(toSpawn)}. Modo continuo activo (Shift).");
            }
        }

        private void CreateBoatGhostPreview()
        {
            ghostRoot = new GameObject("LocalGhost_WaterBoat");

            Shader ghostShader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            boatGhostMaterial = new Material(ghostShader);
            boatGhostMaterial.color = new Color(0.35f, 0.95f, 0.55f, 0.45f);

            // Hull body
            GameObject hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(hull.GetComponent<Collider>());
            hull.transform.SetParent(ghostRoot.transform, false);
            hull.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            hull.transform.localScale = new Vector3(2.2f, 0.85f, 5.2f);
            hull.GetComponent<MeshRenderer>().material = boatGhostMaterial;

            // Pointed bow prow
            GameObject bow = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(bow.GetComponent<Collider>());
            bow.transform.SetParent(ghostRoot.transform, false);
            bow.transform.localPosition = new Vector3(0f, 0.55f, 2.95f);
            bow.transform.localRotation = Quaternion.Euler(0f, 45f, 0f);
            bow.transform.localScale = new Vector3(1.55f, 0.8f, 1.55f);
            bow.GetComponent<MeshRenderer>().material = boatGhostMaterial;

            // Mast
            GameObject mast = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(mast.GetComponent<Collider>());
            mast.transform.SetParent(ghostRoot.transform, false);
            mast.transform.localPosition = new Vector3(0f, 2.6f, 0.4f);
            mast.transform.localScale = new Vector3(0.18f, 2.4f, 0.18f);
            mast.GetComponent<MeshRenderer>().material = boatGhostMaterial;

            // Sail preview
            GameObject sail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(sail.GetComponent<Collider>());
            sail.transform.SetParent(ghostRoot.transform, false);
            sail.transform.localPosition = new Vector3(0f, 3.0f, 0.55f);
            sail.transform.localScale = new Vector3(2.6f, 2.2f, 0.08f);
            sail.GetComponent<MeshRenderer>().material = boatGhostMaterial;

            // Large placement ring around boat footprint
            placementRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(placementRing.GetComponent<Collider>());
            placementRing.name = "RTS_BoatPlacementRing";
            placementRing.transform.localScale = new Vector3(4.5f, 0.02f, 4.5f);

            Shader unlitShader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            ringMaterial = new Material(unlitShader) { color = validColor };
            placementRing.GetComponent<MeshRenderer>().material = ringMaterial;

            // Bow direction pointer
            directionPointer = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(directionPointer.GetComponent<Collider>());
            directionPointer.name = "RTS_BoatDirectionPointer";
            directionPointer.transform.SetParent(placementRing.transform);
            directionPointer.transform.localPosition = new Vector3(0f, 0.6f, 0.55f);
            directionPointer.transform.localScale = new Vector3(0.12f, 0.4f, 0.35f);
            directionPointer.transform.localRotation = Quaternion.identity;

            pointerMaterial = new Material(unlitShader) { color = new Color(1f, 0.85f, 0.2f, 0.85f) };
            directionPointer.GetComponent<MeshRenderer>().material = pointerMaterial;
        }

        private void CreateAirshipGhostPreview(int shipSize)
        {
            ghostRoot = new GameObject("LocalGhost_Airship");
            float scale = shipSize == 1 ? 1.0f : (shipSize == 2 ? 1.8f : 2.6f);

            Shader ghostShader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            boatGhostMaterial = new Material(ghostShader);
            boatGhostMaterial.color = new Color(0.45f, 0.85f, 1.0f, 0.45f);

            // Airship hull
            GameObject hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(hull.GetComponent<Collider>());
            hull.transform.SetParent(ghostRoot.transform, false);
            hull.transform.localPosition = new Vector3(0f, 1.0f * scale, 0f);
            hull.transform.localScale = new Vector3(3.4f * scale, 1.6f * scale, 8.5f * scale);
            hull.GetComponent<MeshRenderer>().material = boatGhostMaterial;

            // Dirigible balloon/envelope above deck
            GameObject balloon = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            Destroy(balloon.GetComponent<Collider>());
            balloon.transform.SetParent(ghostRoot.transform, false);
            balloon.transform.localPosition = new Vector3(0f, 5.2f * scale, 0f);
            balloon.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            balloon.transform.localScale = new Vector3(4.2f * scale, 6.0f * scale, 4.2f * scale);
            balloon.GetComponent<MeshRenderer>().material = boatGhostMaterial;

            // Placement ring projected beneath the airship
            placementRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(placementRing.GetComponent<Collider>());
            placementRing.name = "RTS_AirshipPlacementRing";
            placementRing.transform.localScale = new Vector3(7.5f * scale, 0.03f, 7.5f * scale);

            Shader unlitShader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            ringMaterial = new Material(unlitShader) { color = validColor };
            placementRing.GetComponent<MeshRenderer>().material = ringMaterial;

            directionPointer = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(directionPointer.GetComponent<Collider>());
            directionPointer.name = "RTS_AirshipDirectionPointer";
            directionPointer.transform.SetParent(placementRing.transform);
            directionPointer.transform.localPosition = new Vector3(0f, 0.6f, 0.55f);
            directionPointer.transform.localScale = new Vector3(0.10f, 0.4f, 0.35f);
            directionPointer.transform.localRotation = Quaternion.identity;

            pointerMaterial = new Material(unlitShader) { color = new Color(1f, 0.85f, 0.2f, 0.85f) };
            directionPointer.GetComponent<MeshRenderer>().material = pointerMaterial;
        }

        private bool CreateLocalGhostPreview(MobileTypes enemyType)
        {
            if (DaggerfallUnity.Instance == null || DaggerfallUnity.Instance.Option_EnemyPrefab == null)
                return false;

            // Purely local preview GameObject
            ghostRoot = GameObjectHelper.InstantiatePrefab(
                DaggerfallUnity.Instance.Option_EnemyPrefab.gameObject,
                $"LocalGhost_{enemyType}",
                null,
                Vector3.zero
            );

            if (ghostRoot == null)
                return false;

            // Strip/Disable AI and physics components so it behaves strictly as a silent visual preview
            EnemyMotor motor = ghostRoot.GetComponent<EnemyMotor>();
            if (motor != null) motor.enabled = false;

            EnemyAttack attack = ghostRoot.GetComponent<EnemyAttack>();
            if (attack != null) attack.enabled = false;

            EnemySenses senses = ghostRoot.GetComponent<EnemySenses>();
            if (senses != null) senses.enabled = false;

            EnemySounds sounds = ghostRoot.GetComponent<EnemySounds>();
            if (sounds != null) sounds.enabled = false;

            CharacterController cc = ghostRoot.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            foreach (var col in ghostRoot.GetComponentsInChildren<Collider>())
            {
                col.enabled = false;
            }

            // Apply enemy visual billboard
            SetupDemoEnemy setup = ghostRoot.GetComponent<SetupDemoEnemy>();
            if (setup != null)
            {
                setup.ApplyEnemySettings(enemyType, MobileReactions.Passive, MobileGender.Unspecified);
                MobileUnit mobileUnit = setup.GetMobileBillboardChild();
                if (mobileUnit != null)
                {
                    ghostBillboardRenderer = mobileUnit.GetComponent<MeshRenderer>();
                    if (ghostBillboardRenderer != null && ghostBillboardRenderer.material != null)
                    {
                        Shader ghostShader = Shader.Find(MaterialReader._DaggerfallGhostShaderName) ?? Shader.Find("Daggerfall/Billboard");
                        if (ghostShader != null)
                            ghostBillboardRenderer.material.shader = ghostShader;
                        ghostBillboardRenderer.material.color = validGhostColor;
                    }
                }
            }

            // Create circular placement ring on the ground
            placementRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(placementRing.GetComponent<Collider>());
            placementRing.name = "RTS_PlacementRing";
            placementRing.transform.localScale = new Vector3(1.3f, 0.015f, 1.3f);

            Shader unlitShader = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            ringMaterial = new Material(unlitShader) { color = validColor };
            placementRing.GetComponent<MeshRenderer>().material = ringMaterial;

            // Create forward orientation indicator arrow
            directionPointer = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(directionPointer.GetComponent<Collider>());
            directionPointer.name = "RTS_DirectionPointer";
            directionPointer.transform.SetParent(placementRing.transform);
            directionPointer.transform.localPosition = new Vector3(0f, 0.6f, 0.45f);
            directionPointer.transform.localScale = new Vector3(0.18f, 0.4f, 0.45f);
            directionPointer.transform.localRotation = Quaternion.identity;

            pointerMaterial = new Material(unlitShader) { color = new Color(1f, 0.85f, 0.2f, 0.85f) };
            directionPointer.GetComponent<MeshRenderer>().material = pointerMaterial;

            return true;
        }

        private Camera GetActiveCamera()
        {
            if (GameManager.Instance != null && GameManager.Instance.MainCamera != null)
                return GameManager.Instance.MainCamera;
            return Camera.main;
        }

        private void OnGUI()
        {
            if (!isPlacing)
                return;

            float bannerWidth = 540f;
            float bannerHeight = 36f;
            Rect rect = new Rect((Screen.width - bannerWidth) * 0.5f, 14f, bannerWidth, bannerHeight);

            GUI.Box(rect, GUIContent.none, DarkFantasyPixelArtTheme.SectionBannerStyle ?? GUI.skin.box);
            GUILayout.BeginArea(rect);
            GUILayout.Space(6);

            string statusText = isPositionValid
                ? "<color=#55FF55><b>[UBICACIÓN VÁLIDA]</b></color>"
                : "<color=#FF5555><b>[OBSTRUIDO]</b></color>";

            GUIStyle centeredStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                richText = true,
                fontSize = 12
            };

            string modeTitle = placementMode == RtsPlacementMode.WaterBoat
                ? $"RTS Barco (Variante {activeBoatVariant})"
                : (placementMode == RtsPlacementMode.Airship
                    ? $"RTS Aeronave (Alt: {activeAirshipHeightOffset:F0}m | R/F=Subir/Bajar)"
                    : $"RTS Spawner ({activeEnemyType})");

            GUILayout.Label(
                $"<color=#FFDF78><b>{modeTitle}:</b></color> {statusText} | Rueda/Q-E: Rotar | Click Izq: Colocar | Esc: Cancelar",
                centeredStyle
            );

            GUILayout.EndArea();
        }
    }
}
