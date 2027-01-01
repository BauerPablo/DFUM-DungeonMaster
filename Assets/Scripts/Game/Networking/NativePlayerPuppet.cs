// Project:         Daggerfall Unity
// Copyright:       Copyright (C) 2009-2022 Daggerfall Workshop
// Web Site:        http://www.dfworkshop.net
// License:         MIT License (http://www.opensource.org/licenses/mit-license.php)
// Source Code:     https://github.com/Interkarma/daggerfall-unity

using UnityEngine;
using DaggerfallWorkshop;
using DaggerfallWorkshop.Game;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Utility;

namespace DaggerfallWorkshop.Game.Networking
{
    /// <summary>
    /// Visual puppet representation for a connected party member in the game world.
    /// Handles standing animations, class-specific crouch / crouch-walk / sitting poses
    /// with 4-way directional views, overhead 3D name tags, and smooth snapshot interpolation.
    /// </summary>
    public class NativePlayerPuppet : MonoBehaviour
    {
        [Header("Player Metadata")]
        public int connectionId;
        public string playerName;
        public string careerName;
        public string raceName;
        public int gender;
        public bool isDm;

        [Header("Motion Interpolation")]
        public float lerpRate = 12.0f;
        public float snapDistance = 3.5f;

        private Vector3 targetPosition;
        private Quaternion targetRotation;
        private bool isMoving;
        private bool isCrouching;
        private bool isSitting;
        private bool isAttacking;
        private int weaponType;
        private bool lastAttacking;
        private CapsuleCollider capsuleCollider;
        private float castAnimTimer = 0f;
        private float crouchWalkTimer = 0f;

        private MobileUnit mobileUnit;
        private GameObject nameTagObject;
        private TextMesh nameTextMesh;
        private Color nameTagBaseColor = new Color(0.2f, 0.9f, 1.0f);

        // Pose billboard (handles Crouch Idle, Crouch-Walk, and Sitting with Front/Side/Back sprites)
        private GameObject poseBillboardObject;
        private MeshRenderer poseRenderer;
        private Material poseMaterial;

        private Texture2D crouchFrontIdleTex;
        private Texture2D crouchBackIdleTex;
        private Texture2D crouchSideIdleTex;
        private Texture2D crouchFrontStepLTex;
        private Texture2D crouchFrontStepRTex;
        private Texture2D crouchBackStepLTex;
        private Texture2D crouchBackStepRTex;
        private Texture2D crouchSideStepLTex;
        private Texture2D crouchSideStepRTex;

        private Texture2D sitFrontTex;
        private Texture2D sitBackTex;
        private Texture2D sitSideTex;

        private bool hasCrouchTextures = false;
        private bool hasSitTextures = false;

        private bool isDowned = false;
        public bool IsDowned => isDowned;
        private GameObject downedBillboardObject;

        // Tier 3 Mount / Vehicle visual sync (Free Rein / Horse, Cart, Dragon Rider, Ship, Airship)
        private byte mountState = 0; // 0=Foot, 1=Horse, 2=Cart, 3=Ship, 4=DragonRider, 5=Airship
        private GameObject horseMountBillboardObject;
        private GameObject cartMountObject;
        private GameObject dragonMountObject;

        // Tier 3 Druid Wildshape (Borrowed Skins) animal visual sync
        private byte wildshapeForm = 0; // 0=Human, 1=Bear, 2=Spider, 3=Rat, 4=Bat, 5=Slaughterfish
        private byte activeWildshapeVisualForm = 0;
        private GameObject wildshapeAnimalObject;
        private MobileUnit wildshapeMobileUnit;

        // Handheld Torch / Lantern light sync on remote player puppet
        private byte lightSourceType = 0; // 0=None, 1=Torch, 2=Lantern, 3=Candle
        private GameObject heldLightObject;
        private Light heldPointLight;
        private Renderer heldFlameRenderer;

        public void Initialize(MsgPlayerProfile profile)
        {
            connectionId = profile.connectionId;
            playerName = profile.playerName;
            careerName = profile.careerName;
            raceName = profile.raceName;
            gender = profile.gender;
            isDm = profile.isDm || (profile.careerName != null && profile.careerName.Contains("Dungeon Master")) || (profile.playerName != null && profile.playerName.Contains("[DM]"));

            isMoving = false;
            isCrouching = false;
            isSitting = false;
            mountState = 0;
            wildshapeForm = 0;
            lightSourceType = 0;
            isAttacking = false;
            lastAttacking = false;

            targetPosition = profile.position;
            targetRotation = Quaternion.Euler(0, profile.yaw, 0);

            transform.position = profile.position;
            transform.rotation = targetRotation;

            capsuleCollider = GetComponent<CapsuleCollider>();
            if (capsuleCollider != null)
            {
                capsuleCollider.isTrigger = true;
                if (GameManager.Instance != null && GameManager.Instance.PlayerController != null)
                {
                    Physics.IgnoreCollision(GameManager.Instance.PlayerController, capsuleCollider, true);
                }
            }

            SetupDemoEnemy setup = GetComponent<SetupDemoEnemy>();
            if (setup != null)
                mobileUnit = setup.GetMobileBillboardChild();
            if (mobileUnit == null)
                mobileUnit = GetComponentInChildren<MobileUnit>();

            if (mobileUnit != null)
                mobileUnit.ChangeEnemyState(MobileStates.Idle);

            CreateOverheadNameTag();
            InitializePoseBillboard();
        }

        private int ResolveClassSpriteArchive()
        {
            // First check the live standing MobileUnit so crouch/sit archive ALWAYS matches the exact standing sprite
            if (mobileUnit != null && mobileUnit.Summary.Enemy.ID >= 128)
            {
                int standingArch = (gender == 1 && mobileUnit.Summary.Enemy.FemaleTexture > 0)
                    ? mobileUnit.Summary.Enemy.FemaleTexture
                    : mobileUnit.Summary.Enemy.MaleTexture;
                if (standingArch > 0)
                    return standingArch;
            }

            MobileTypes mobileType = GameObjectHelper.ResolvePlayerClassMobileType(careerName);
            if (EnemyBasics.GetEnemy(mobileType, out MobileEnemy mobileEnemy))
            {
                int arch = (gender == 1 && mobileEnemy.FemaleTexture > 0)
                    ? mobileEnemy.FemaleTexture
                    : mobileEnemy.MaleTexture;
                if (arch > 0)
                    return arch;
            }
            return (gender == 1) ? 487 : 488;
        }

        private string FindPoseTextureDirectory(int preferredArchive)
        {
            int[] archiveCandidates = preferredArchive == 488
                ? new[] { 488 }
                : new[] { preferredArchive, (gender == 1 ? 487 : 488), 488 };

            foreach (int arch in archiveCandidates)
            {
                string folderName = $"TEXTURE.{arch:000}";
                string[] candidateDirs = new string[]
                {
                    System.IO.Path.Combine(Application.streamingAssetsPath, "Textures", folderName),
                    System.IO.Path.Combine(Application.streamingAssetsPath, folderName),
                    System.IO.Path.Combine(Application.dataPath, "StreamingAssets", "Textures", folderName)
                };

                foreach (string dir in candidateDirs)
                {
                    if (System.IO.Directory.Exists(dir) &&
                        (System.IO.File.Exists(System.IO.Path.Combine(dir, "25-0.PNG")) ||
                         System.IO.File.Exists(System.IO.Path.Combine(dir, "26-0.PNG"))))
                    {
                        return dir;
                    }
                }
            }
            return null;
        }

        private Texture2D TryLoadPointPng(string dir, string filename)
        {
            string fullPath = System.IO.Path.Combine(dir, filename);
            if (!System.IO.File.Exists(fullPath))
                return null;

            byte[] bytes = System.IO.File.ReadAllBytes(fullPath);
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(bytes))
            {
                Destroy(tex);
                return null;
            }
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            return tex;
        }

        private void DisposePoseAssets()
        {
            if (poseBillboardObject != null)
            {
                Destroy(poseBillboardObject);
                poseBillboardObject = null;
            }
            poseRenderer = null;
            if (poseMaterial != null)
            {
                Destroy(poseMaterial);
                poseMaterial = null;
            }
            DestroyIfNotNull(crouchFrontIdleTex); crouchFrontIdleTex = null;
            DestroyIfNotNull(crouchBackIdleTex); crouchBackIdleTex = null;
            DestroyIfNotNull(crouchSideIdleTex); crouchSideIdleTex = null;
            DestroyIfNotNull(crouchFrontStepLTex); crouchFrontStepLTex = null;
            DestroyIfNotNull(crouchFrontStepRTex); crouchFrontStepRTex = null;
            DestroyIfNotNull(crouchBackStepLTex); crouchBackStepLTex = null;
            DestroyIfNotNull(crouchBackStepRTex); crouchBackStepRTex = null;
            DestroyIfNotNull(crouchSideStepLTex); crouchSideStepLTex = null;
            DestroyIfNotNull(crouchSideStepRTex); crouchSideStepRTex = null;
            DestroyIfNotNull(sitFrontTex); sitFrontTex = null;
            DestroyIfNotNull(sitBackTex); sitBackTex = null;
            DestroyIfNotNull(sitSideTex); sitSideTex = null;
            hasCrouchTextures = false;
            hasSitTextures = false;
        }

        private void InitializePoseBillboard()
        {
            DisposePoseAssets();

            try
            {
                int archive = ResolveClassSpriteArchive();
                string foundDir = FindPoseTextureDirectory(archive);
                Debug.Log($"[DFU Puppet] Pose sprite archive for '{playerName}' (Career='{careerName}', Gender={gender}): TEXTURE.{archive:000} -> {(foundDir ?? "NOT FOUND")}");

                if (foundDir != null)
                {
                    // Crouch Idle & Crouch-Walk frames (25-0..25-8)
                    crouchFrontIdleTex = TryLoadPointPng(foundDir, "25-0.PNG");
                    crouchBackIdleTex = TryLoadPointPng(foundDir, "25-1.PNG");
                    crouchFrontStepLTex = TryLoadPointPng(foundDir, "25-2.PNG");
                    crouchFrontStepRTex = TryLoadPointPng(foundDir, "25-3.PNG");
                    crouchBackStepLTex = TryLoadPointPng(foundDir, "25-4.PNG");
                    crouchBackStepRTex = TryLoadPointPng(foundDir, "25-5.PNG");
                    crouchSideIdleTex = TryLoadPointPng(foundDir, "25-6.PNG");
                    crouchSideStepLTex = TryLoadPointPng(foundDir, "25-7.PNG");
                    crouchSideStepRTex = TryLoadPointPng(foundDir, "25-8.PNG");
                    hasCrouchTextures = (crouchFrontIdleTex != null);

                    // Sitting frames (26-0 front, 26-1 back, 26-2 side)
                    sitFrontTex = TryLoadPointPng(foundDir, "26-0.PNG");
                    sitBackTex = TryLoadPointPng(foundDir, "26-1.PNG");
                    sitSideTex = TryLoadPointPng(foundDir, "26-2.PNG");
                    hasSitTextures = (sitFrontTex != null);
                }

                if (hasCrouchTextures || hasSitTextures)
                {
                    poseBillboardObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    poseBillboardObject.name = "PoseBillboard";
                    poseBillboardObject.transform.SetParent(transform, false);

                    Collider col = poseBillboardObject.GetComponent<Collider>();
                    if (col != null)
                        Destroy(col);

                    poseRenderer = poseBillboardObject.GetComponent<MeshRenderer>();
                    MeshRenderer unitRenderer = mobileUnit != null ? mobileUnit.GetComponent<MeshRenderer>() : null;
                    if (unitRenderer != null && unitRenderer.sharedMaterial != null)
                    {
                        poseMaterial = new Material(unitRenderer.sharedMaterial);
                    }
                    else
                    {
                        Shader shader = Shader.Find("Daggerfall/Billboard") ?? Shader.Find("Sprites/Default");
                        poseMaterial = new Material(shader);
                    }
                    poseMaterial.mainTexture = crouchFrontIdleTex ?? sitFrontTex;
                    poseRenderer.material = poseMaterial;

                    poseBillboardObject.SetActive(false);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[DFU Puppet] Could not initialize class pose billboard: {ex.Message}");
            }
        }

        private void InitializeDownedBillboard()
        {
            if (downedBillboardObject != null)
                return;

            try
            {
                downedBillboardObject = new GameObject("DownedBillboard");
                downedBillboardObject.transform.SetParent(transform, false);

                DaggerfallBillboard dfBillboard = downedBillboardObject.AddComponent<DaggerfallBillboard>();

                int arch = 401;
                int rec = 1;
                if (EnemyBasics.GetEnemy(GameObjectHelper.ResolvePlayerClassMobileType(careerName), out MobileEnemy mobileEnemy))
                {
                    int corpseTex = (gender == 1 && mobileEnemy.FemaleCorpseTexture != 0) ? mobileEnemy.FemaleCorpseTexture : mobileEnemy.CorpseTexture;
                    EnemyBasics.ReverseCorpseTexture(corpseTex, out arch, out rec);
                }

                dfBillboard.SetMaterial(arch, rec);
                downedBillboardObject.SetActive(false);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[DFU Puppet] Could not initialize downed corpse billboard: {ex.Message}");
            }
        }

        private void UpdateDownedBillboardPosition()
        {
            if (downedBillboardObject == null)
                return;

            DaggerfallBillboard dfBillboard = downedBillboardObject.GetComponent<DaggerfallBillboard>();
            float spriteHeight = (dfBillboard != null && dfBillboard.Summary.Size.y > 0) ? dfBillboard.Summary.Size.y : 0.8f;
            float groundY = transform.position.y - 0.9f;

            if (Physics.Raycast(transform.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit floorHit, 4.0f))
            {
                groundY = floorHit.point.y;
            }

            float localY = (groundY + (spriteHeight * 0.5f)) - transform.position.y;
            downedBillboardObject.transform.localPosition = new Vector3(0, localY, 0);
        }

        public void SetDowned(bool downed)
        {
            isDowned = downed;

            DaggerfallEntityBehaviour entityBeh = GetComponent<DaggerfallEntityBehaviour>();
            if (entityBeh != null && entityBeh.Entity != null)
            {
                entityBeh.Entity.CurrentHealth = isDowned ? 0 : entityBeh.Entity.MaxHealth;
            }

            if (isDowned)
            {
                InitializeDownedBillboard();
                UpdateDownedBillboardPosition();

                if (mobileUnit != null && mobileUnit.gameObject.activeSelf)
                    mobileUnit.gameObject.SetActive(false);

                if (poseBillboardObject != null && poseBillboardObject.activeSelf)
                    poseBillboardObject.SetActive(false);

                if (downedBillboardObject != null && !downedBillboardObject.activeSelf)
                    downedBillboardObject.SetActive(true);

                if (nameTagObject != null)
                    nameTagObject.transform.localPosition = new Vector3(0, 0.40f, 0);

                if (nameTextMesh != null)
                {
                    nameTextMesh.text = $"[INCONSCIENTE]\n{playerName}";
                    nameTextMesh.color = new Color(1.0f, 0.25f, 0.25f, 1.0f);
                }
            }
            else
            {
                if (downedBillboardObject != null && downedBillboardObject.activeSelf)
                    downedBillboardObject.SetActive(false);

                if (mobileUnit != null && !mobileUnit.gameObject.activeSelf)
                {
                    mobileUnit.gameObject.SetActive(true);
                    mobileUnit.ChangeEnemyState(MobileStates.Idle);
                }

                if (nameTagObject != null)
                {
                    float tagY = isCrouching ? 1.15f : (isSitting ? 1.35f : 2.15f);
                    nameTagObject.transform.localPosition = new Vector3(0, tagY, 0);
                }
                if (nameTextMesh != null)
                {
                    nameTextMesh.text = isDm ? $"[DUNGEON MASTER]\n{playerName}" : playerName;
                    nameTextMesh.color = nameTagBaseColor;
                }
            }
        }

        private void EnsureHorseMountBillboard()
        {
            if (horseMountBillboardObject != null)
                return;

            try
            {
                horseMountBillboardObject = new GameObject("HorseMountBillboard");
                horseMountBillboardObject.transform.SetParent(transform, false);
                DaggerfallBillboard dfBillboard = horseMountBillboardObject.AddComponent<DaggerfallBillboard>();
                // Classic Daggerfall 'man on horseback' sprite (FLATS.CFG archive 184, record 34)
                dfBillboard.SetMaterial(184, 34);
                horseMountBillboardObject.transform.localPosition = new Vector3(0f, 0.25f, 0f);
                horseMountBillboardObject.SetActive(false);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[DFU Puppet] Could not initialize horseback billboard: {ex.Message}");
            }
        }

        private void EnsureCartMountVisual()
        {
            if (cartMountObject != null)
                return;

            try
            {
                // Classic Daggerfall 3D Cart models: 41241 (Cart - Full), fallback 41214 (Cart - Empty)
                cartMountObject = GameObjectHelper.CreateDaggerfallMeshGameObject(41241, transform);
                if (cartMountObject == null)
                    cartMountObject = GameObjectHelper.CreateDaggerfallMeshGameObject(41214, transform);

                if (cartMountObject != null)
                {
                    cartMountObject.name = "CartMountVisual";
                    foreach (Collider c in cartMountObject.GetComponentsInChildren<Collider>(true))
                    {
                        if (c != null) Destroy(c);
                    }
                    // Trailing behind the horseman, grounded flush with feet
                    cartMountObject.transform.localPosition = new Vector3(0f, -0.90f, -2.75f);
                    cartMountObject.transform.localRotation = Quaternion.identity;
                    cartMountObject.transform.localScale = Vector3.one * 1.15f;
                    cartMountObject.SetActive(false);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[DFU Puppet] Could not initialize 3D cart visual: {ex.Message}");
            }
        }

        private void EnsureDragonMountVisual()
        {
            if (dragonMountObject != null)
                return;

            try
            {
                if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.Option_EnemyPrefab != null)
                {
                    dragonMountObject = GameObjectHelper.InstantiatePrefab(
                        DaggerfallUnity.Instance.Option_EnemyPrefab.gameObject,
                        "DragonRiderMountVisual",
                        transform,
                        Vector3.zero);
                    if (dragonMountObject != null)
                    {
                        SetupDemoEnemy setup = dragonMountObject.GetComponent<SetupDemoEnemy>();
                        if (setup != null)
                            setup.ApplyEnemySettings(MobileTypes.Dragonling, MobileReactions.Passive, MobileGender.Unspecified, alliedToPlayer: true);

                        // Destroy components strictly in reverse RequireComponent dependency order
                        if (setup != null) Destroy(setup);
                        EnemyAttack ea = dragonMountObject.GetComponent<EnemyAttack>(); if (ea != null) Destroy(ea);
                        EnemySenses es = dragonMountObject.GetComponent<EnemySenses>(); if (es != null) Destroy(es);
                        EnemySounds snd = dragonMountObject.GetComponent<EnemySounds>(); if (snd != null) Destroy(snd);
                        EnemyBlood bld = dragonMountObject.GetComponent<EnemyBlood>(); if (bld != null) Destroy(bld);
                        EnemyDeath dth = dragonMountObject.GetComponent<EnemyDeath>(); if (dth != null) Destroy(dth);
                        EnemyMotor em = dragonMountObject.GetComponent<EnemyMotor>(); if (em != null) Destroy(em);
                        DaggerfallEntityBehaviour deb = dragonMountObject.GetComponent<DaggerfallEntityBehaviour>(); if (deb != null) Destroy(deb);
                        CharacterController cc = dragonMountObject.GetComponent<CharacterController>(); if (cc != null) Destroy(cc);
                        foreach (Collider col in dragonMountObject.GetComponentsInChildren<Collider>(true))
                            if (col != null) Destroy(col);
                        Rigidbody rb = dragonMountObject.GetComponent<Rigidbody>(); if (rb != null) Destroy(rb);

                        // Gigantic imposing dragon tucked right beneath the rider (no floating gap)
                        dragonMountObject.transform.localPosition = new Vector3(0f, -0.85f, 0f);
                        dragonMountObject.transform.localScale = Vector3.one * 4.5f;
                        dragonMountObject.SetActive(false);
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[DFU Puppet] Could not initialize Dragon Rider mount visual: {ex.Message}");
            }
        }

        private void EnsureWildshapeVisual(byte form)
        {
            if (form == 0)
            {
                if (wildshapeAnimalObject != null && wildshapeAnimalObject.activeSelf)
                    wildshapeAnimalObject.SetActive(false);
                return;
            }

            if (wildshapeAnimalObject != null && activeWildshapeVisualForm == form)
            {
                if (!wildshapeAnimalObject.activeSelf)
                    wildshapeAnimalObject.SetActive(true);
                return;
            }

            if (wildshapeAnimalObject != null)
            {
                Destroy(wildshapeAnimalObject);
                wildshapeAnimalObject = null;
                wildshapeMobileUnit = null;
                activeWildshapeVisualForm = 0;
            }

            MobileTypes animalType;
            float animalScale = 1.0f;
            bool groundAligned = true;
            float fallbackYOffset = 0.0f;
            switch (form)
            {
                case 1: animalType = MobileTypes.GrizzlyBear; animalScale = 1.15f; groundAligned = true; fallbackYOffset = 0.0f; break;
                case 2: animalType = MobileTypes.Spider; animalScale = 0.90f; groundAligned = true; fallbackYOffset = -0.45f; break;
                case 3: animalType = MobileTypes.Rat; animalScale = 0.85f; groundAligned = true; fallbackYOffset = -0.65f; break;
                case 4: animalType = MobileTypes.GiantBat; animalScale = 0.90f; groundAligned = false; fallbackYOffset = 0.15f; break;
                case 5: animalType = MobileTypes.Slaughterfish; animalScale = 0.95f; groundAligned = false; fallbackYOffset = -0.15f; break;
                default: return;
            }

            try
            {
                if (DaggerfallUnity.Instance != null && DaggerfallUnity.Instance.Option_EnemyPrefab != null)
                {
                    wildshapeAnimalObject = GameObjectHelper.InstantiatePrefab(
                        DaggerfallUnity.Instance.Option_EnemyPrefab.gameObject,
                        $"DruidWildshapeVisual_{animalType}",
                        transform,
                        Vector3.zero);
                    if (wildshapeAnimalObject != null)
                    {
                        SetupDemoEnemy setup = wildshapeAnimalObject.GetComponent<SetupDemoEnemy>();
                        if (setup != null)
                        {
                            setup.ApplyEnemySettings(animalType, MobileReactions.Passive, MobileGender.Unspecified, alliedToPlayer: true);
                            wildshapeMobileUnit = setup.GetMobileBillboardChild();
                        }
                        if (wildshapeMobileUnit == null)
                            wildshapeMobileUnit = wildshapeAnimalObject.GetComponentInChildren<MobileUnit>();

                        if (setup != null) Destroy(setup);
                        EnemyAttack ea = wildshapeAnimalObject.GetComponent<EnemyAttack>(); if (ea != null) Destroy(ea);
                        EnemySenses es = wildshapeAnimalObject.GetComponent<EnemySenses>(); if (es != null) Destroy(es);
                        EnemySounds snd = wildshapeAnimalObject.GetComponent<EnemySounds>(); if (snd != null) Destroy(snd);
                        EnemyBlood bld = wildshapeAnimalObject.GetComponent<EnemyBlood>(); if (bld != null) Destroy(bld);
                        EnemyDeath dth = wildshapeAnimalObject.GetComponent<EnemyDeath>(); if (dth != null) Destroy(dth);
                        EnemyMotor em = wildshapeAnimalObject.GetComponent<EnemyMotor>(); if (em != null) Destroy(em);
                        DaggerfallEntityBehaviour deb = wildshapeAnimalObject.GetComponent<DaggerfallEntityBehaviour>(); if (deb != null) Destroy(deb);
                        CharacterController cc = wildshapeAnimalObject.GetComponent<CharacterController>(); if (cc != null) Destroy(cc);
                        foreach (Collider col in wildshapeAnimalObject.GetComponentsInChildren<Collider>(true))
                            if (col != null) Destroy(col);
                        Rigidbody rb = wildshapeAnimalObject.GetComponent<Rigidbody>(); if (rb != null) Destroy(rb);

                        // In classic Daggerfall (archive 259), GrizzlyBear's MobileStates.Idle records (15-19)
                        // are a sleeping bear lying flat on the ground. Keep Bear in standing Move pose (frozen when stationary).
                        if (wildshapeMobileUnit != null && form == 1)
                        {
                            wildshapeMobileUnit.ChangeEnemyState(MobileStates.Move);
                            wildshapeMobileUnit.FreezeAnims = true;
                        }

                        // Compute exact vertical placement so grounded animals stand flush on ground (puppet feet = localY -0.90f)
                        float computedY = fallbackYOffset;
                        if (groundAligned && wildshapeMobileUnit != null)
                        {
                            float spriteH = wildshapeMobileUnit.GetSize().y;
                            if (spriteH > 0.05f)
                                computedY = -0.90f + (spriteH * animalScale * 0.5f);
                        }

                        wildshapeAnimalObject.transform.localPosition = new Vector3(0f, computedY, 0f);
                        wildshapeAnimalObject.transform.localScale = Vector3.one * animalScale;
                        wildshapeAnimalObject.SetActive(true);
                        activeWildshapeVisualForm = form;
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[DFU Puppet] Could not initialize Druid wildshape visual ({animalType}): {ex.Message}");
            }
        }

        private string GetMountTagSuffix()
        {
            string suffix = string.Empty;
            switch (wildshapeForm)
            {
                case 1: suffix += "\n[OSO]"; break;
                case 2: suffix += "\n[ARAÑA]"; break;
                case 3: suffix += "\n[RATA]"; break;
                case 4: suffix += "\n[MURCIÉLAGO]"; break;
                case 5: suffix += "\n[PEZ]"; break;
            }
            switch (mountState)
            {
                case 1: suffix += "\n[A CABALLO]"; break;
                case 2: suffix += "\n[EN CARRETA]"; break;
                case 3: suffix += "\n[EN BARCO]"; break;
                case 4: suffix += "\n[EN DRAGÓN]"; break;
                case 5: suffix += "\n[EN AERONAVE]"; break;
            }
            return suffix;
        }

        private void CreateOverheadNameTag()
        {
            if (nameTagObject == null)
            {
                nameTagObject = new GameObject("NameTag");
                nameTagObject.transform.SetParent(transform, false);
                nameTagObject.transform.localPosition = new Vector3(0, 2.15f, 0);

                nameTextMesh = nameTagObject.AddComponent<TextMesh>();
                nameTextMesh.alignment = TextAlignment.Center;
                nameTextMesh.anchor = TextAnchor.MiddleCenter;
                nameTextMesh.characterSize = 0.12f;
                nameTextMesh.fontSize = 24;
            }

            if (nameTextMesh != null)
            {
                if (isDm)
                {
                    nameTextMesh.text = $"[DUNGEON MASTER]\n{playerName}";
                    nameTagBaseColor = new Color(1.0f, 0.84f, 0.0f, 1.0f);
                }
                else
                {
                    nameTextMesh.text = playerName;
                    nameTagBaseColor = new Color(0.2f, 0.9f, 1.0f, 1.0f);
                }
                nameTextMesh.color = nameTagBaseColor;
            }
        }

        private void Update()
        {
            float currentDist = Vector3.Distance(transform.position, targetPosition);
            float effectiveLerpRate = currentDist > 1.5f ? lerpRate * 2.5f : lerpRate;
            transform.position = Vector3.Lerp(transform.position, targetPosition, Time.deltaTime * effectiveLerpRate);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, Time.deltaTime * effectiveLerpRate);

            bool actuallyMoving = isMoving || (Vector3.Distance(transform.position, targetPosition) > 0.04f);

            // Orient 3D name tag towards active camera and apply distance fadeout
            if (nameTagObject != null)
            {
                Camera mainCam = GameManager.Instance.MainCamera;
                if (mainCam != null)
                {
                    nameTagObject.transform.rotation = mainCam.transform.rotation;

                    if (isDm)
                    {
                        if (!nameTagObject.activeSelf)
                            nameTagObject.SetActive(true);
                        if (nameTextMesh != null)
                        {
                            nameTextMesh.color = nameTagBaseColor;
                            nameTextMesh.text = $"[DUNGEON MASTER]\n{playerName}{GetMountTagSuffix()}";
                        }
                    }
                    else
                    {
                        float dist = Vector3.Distance(transform.position, mainCam.transform.position);
                        float maxDist = (DFUNetworkManager.Instance != null) ? DFUNetworkManager.Instance.nametagMaxDistance : 35f;
                        float startDist = Mathf.Max(2f, maxDist * 0.35f);

                        if (dist >= maxDist)
                        {
                            if (nameTagObject.activeSelf)
                                nameTagObject.SetActive(false);
                        }
                        else
                        {
                            if (!nameTagObject.activeSelf)
                                nameTagObject.SetActive(true);

                            float alpha = 1.0f;
                            if (dist > startDist)
                                alpha = Mathf.Clamp01(1.0f - ((dist - startDist) / (maxDist - startDist)));

                            if (nameTextMesh != null)
                            {
                                Color textColor = isDowned ? new Color(1.0f, 0.25f, 0.25f) : nameTagBaseColor;
                                nameTextMesh.color = new Color(textColor.r, textColor.g, textColor.b, alpha);
                                nameTextMesh.text = isDowned
                                    ? $"[INCONSCIENTE]\n{playerName}"
                                    : $"{playerName}{GetMountTagSuffix()}";
                            }
                        }
                    }
                }
            }

            // Nametag & collider posture sizing
            bool isWildshaped = !isDowned && wildshapeForm > 0;
            bool ridingHorseOrCart = !isDowned && !isWildshaped && (mountState == 1 || mountState == 2);
            bool pullingCart = !isDowned && !isWildshaped && mountState == 2;
            bool ridingDragon = !isDowned && !isWildshaped && mountState == 4;

            if (nameTagObject != null)
            {
                float tagY = isDowned ? 0.40f
                    : (isWildshaped ? (wildshapeForm == 1 ? 1.75f : (wildshapeForm == 4 ? 1.55f : 1.15f))
                    : (ridingHorseOrCart ? 2.65f
                    : (ridingDragon ? 3.15f
                    : (isCrouching ? 1.15f
                    : (isSitting ? 1.35f : 2.15f)))));
                nameTagObject.transform.localPosition = new Vector3(0, tagY, 0);
            }
            if (capsuleCollider != null)
            {
                capsuleCollider.isTrigger = true;
                bool lowPosture = isCrouching || isSitting;
                capsuleCollider.height = lowPosture ? 1.05f : 1.8f;
                capsuleCollider.center = isCrouching ? Vector3.zero : (isSitting ? new Vector3(0, -0.35f, 0) : new Vector3(0, 0.9f, 0));

                if (capsuleCollider.enabled && GameManager.Instance != null && GameManager.Instance.PlayerController != null && GameManager.Instance.PlayerController.enabled)
                {
                    Physics.IgnoreCollision(GameManager.Instance.PlayerController, capsuleCollider, true);
                }
            }

            // Toggle Horse / Cart / Dragon Rider mount visuals cleanly
            if (ridingHorseOrCart)
            {
                EnsureHorseMountBillboard();
                if (horseMountBillboardObject != null && !horseMountBillboardObject.activeSelf)
                    horseMountBillboardObject.SetActive(true);
            }
            else if (horseMountBillboardObject != null && horseMountBillboardObject.activeSelf)
            {
                horseMountBillboardObject.SetActive(false);
            }

            if (pullingCart)
            {
                EnsureCartMountVisual();
                if (cartMountObject != null && !cartMountObject.activeSelf)
                    cartMountObject.SetActive(true);
            }
            else if (cartMountObject != null && cartMountObject.activeSelf)
            {
                cartMountObject.SetActive(false);
            }

            if (ridingDragon)
            {
                EnsureDragonMountVisual();
                if (dragonMountObject != null && !dragonMountObject.activeSelf)
                    dragonMountObject.SetActive(true);
            }
            else if (dragonMountObject != null && dragonMountObject.activeSelf)
            {
                dragonMountObject.SetActive(false);
            }

            if (isWildshaped)
            {
                EnsureWildshapeVisual(wildshapeForm);
                if (wildshapeMobileUnit != null)
                {
                    if (isAttacking)
                    {
                        wildshapeMobileUnit.FreezeAnims = false;
                        if (wildshapeMobileUnit.EnemyState != MobileStates.PrimaryAttack)
                            wildshapeMobileUnit.ChangeEnemyState(MobileStates.PrimaryAttack);
                    }
                    else if (actuallyMoving)
                    {
                        wildshapeMobileUnit.FreezeAnims = false;
                        if (wildshapeMobileUnit.EnemyState != MobileStates.Move)
                            wildshapeMobileUnit.ChangeEnemyState(MobileStates.Move);
                    }
                    else if (wildshapeForm == 1)
                    {
                        // GrizzlyBear's Idle state (archive 259 records 15-19) is a bear lying down asleep.
                        // Keep the standing Move pose and pause its walk cycle while stationary.
                        if (wildshapeMobileUnit.EnemyState != MobileStates.Move)
                            wildshapeMobileUnit.ChangeEnemyState(MobileStates.Move);
                        wildshapeMobileUnit.FreezeAnims = true;
                    }
                    else
                    {
                        wildshapeMobileUnit.FreezeAnims = false;
                        if (wildshapeMobileUnit.EnemyState != MobileStates.Idle)
                            wildshapeMobileUnit.ChangeEnemyState(MobileStates.Idle);
                    }
                }
            }
            else
            {
                EnsureWildshapeVisual(0);
            }

            UpdateHeldLightVisual();

            bool showSitPose = !isDowned && !isWildshaped && !ridingHorseOrCart && (isSitting || ridingDragon) && !isCrouching && hasSitTextures && poseBillboardObject != null;
            bool showCrouchPose = !isDowned && !isWildshaped && !ridingHorseOrCart && !ridingDragon && isCrouching && hasCrouchTextures && poseBillboardObject != null;

            if (isDowned)
            {
                if (mobileUnit != null && mobileUnit.gameObject.activeSelf)
                    mobileUnit.gameObject.SetActive(false);

                if (poseBillboardObject != null && poseBillboardObject.activeSelf)
                    poseBillboardObject.SetActive(false);

                if (downedBillboardObject != null && !downedBillboardObject.activeSelf)
                    downedBillboardObject.SetActive(true);

                UpdateDownedBillboardPosition();
            }
            else if (isWildshaped)
            {
                if (mobileUnit != null && mobileUnit.gameObject.activeSelf)
                    mobileUnit.gameObject.SetActive(false);
                if (poseBillboardObject != null && poseBillboardObject.activeSelf)
                    poseBillboardObject.SetActive(false);
            }
            else if (ridingHorseOrCart && horseMountBillboardObject != null)
            {
                if (mobileUnit != null && mobileUnit.gameObject.activeSelf)
                    mobileUnit.gameObject.SetActive(false);
                if (poseBillboardObject != null && poseBillboardObject.activeSelf)
                    poseBillboardObject.SetActive(false);
            }
            else if (showCrouchPose || showSitPose)
            {
                if (mobileUnit != null && mobileUnit.gameObject.activeSelf)
                    mobileUnit.gameObject.SetActive(false);

                if (!poseBillboardObject.activeSelf)
                    poseBillboardObject.SetActive(true);

                UpdatePoseBillboardVisual(showSitPose, actuallyMoving);
            }
            else
            {
                if (poseBillboardObject != null && poseBillboardObject.activeSelf)
                    poseBillboardObject.SetActive(false);

                if (!isDowned && mobileUnit != null && !mobileUnit.gameObject.activeSelf)
                    mobileUnit.gameObject.SetActive(true);
            }

            // Standing attack and motion animations
            if (!isDowned && mobileUnit != null && mobileUnit.gameObject.activeSelf)
            {
                if (castAnimTimer > 0f)
                {
                    castAnimTimer -= Time.deltaTime;
                    if (castAnimTimer <= 0f && !isAttacking)
                    {
                        mobileUnit.ChangeEnemyState(actuallyMoving ? MobileStates.Move : MobileStates.Idle);
                    }
                }

                if (isAttacking)
                {
                    MobileStates attackState = (weaponType == (int)WeaponTypes.Bow) ? MobileStates.RangedAttack1 : MobileStates.PrimaryAttack;
                    if (mobileUnit.EnemyState != attackState && (mobileUnit.EnemyState == MobileStates.Idle || !lastAttacking))
                    {
                        mobileUnit.ChangeEnemyState(attackState);

                        if (DaggerfallUI.Instance != null && DaggerfallUI.Instance.DaggerfallAudioSource != null)
                        {
                            SoundClips clip = (weaponType == (int)WeaponTypes.Bow) ? SoundClips.ArrowShoot : SoundClips.SwingMediumPitch;
                            DaggerfallUI.Instance.DaggerfallAudioSource.PlayClipAtPoint(clip, transform.position, 0.8f);
                        }
                    }
                }
                else if (castAnimTimer <= 0f)
                {
                    if (actuallyMoving && mobileUnit.EnemyState != MobileStates.Move && mobileUnit.EnemyState != MobileStates.PrimaryAttack && mobileUnit.EnemyState != MobileStates.RangedAttack1 && mobileUnit.EnemyState != MobileStates.Spell)
                    {
                        mobileUnit.ChangeEnemyState(MobileStates.Move);
                    }
                    else if (!actuallyMoving && (mobileUnit.EnemyState == MobileStates.Move || mobileUnit.EnemyState == MobileStates.PrimaryAttack || mobileUnit.EnemyState == MobileStates.Spell || mobileUnit.EnemyState == MobileStates.RangedAttack1))
                    {
                        mobileUnit.ChangeEnemyState(MobileStates.Idle);
                    }
                }
                lastAttacking = isAttacking;
            }
        }

        private void UpdatePoseBillboardVisual(bool sittingMode, bool moving)
        {
            Camera mainCam = GameManager.Instance.MainCamera;
            if (mainCam == null)
                return;

            poseBillboardObject.transform.rotation = mainCam.transform.rotation;

            Vector3 toCamera = mainCam.transform.position - transform.position;
            toCamera.y = 0f;
            if (toCamera.sqrMagnitude < 0.0001f)
                toCamera = transform.forward;
            else
                toCamera.Normalize();

            float dotForward = Vector3.Dot(transform.forward, toCamera);
            float dotRight = Vector3.Dot(transform.right, toCamera);

            // 4-way view selection: Front (>0.55), Back (<-0.55), Side (with horizontal mirror for left/right)
            int viewDir; // 0 = Front, 1 = Back, 2 = Side
            bool flipHorizontal = false;
            if (dotForward > 0.55f)
            {
                viewDir = 0;
            }
            else if (dotForward < -0.55f)
            {
                viewDir = 1;
            }
            else
            {
                viewDir = 2;
                // Side sprites in Daggerfall face LEFT on screen; flip when puppet faces right from camera's POV
                flipHorizontal = (dotRight < 0f);
            }

            Texture2D targetTex;
            if (sittingMode)
            {
                if (viewDir == 0)
                    targetTex = sitFrontTex;
                else if (viewDir == 1)
                    targetTex = sitBackTex ?? sitFrontTex;
                else
                    targetTex = sitSideTex ?? sitFrontTex;
            }
            else
            {
                // Crouch Idle vs 4-phase Crouch-Walk cycle (Idle -> StepL -> Idle -> StepR)
                int walkPhase = 0;
                if (moving)
                {
                    crouchWalkTimer += Time.deltaTime * 6.5f;
                    walkPhase = ((int)crouchWalkTimer) % 4;
                }
                else
                {
                    crouchWalkTimer = 0f;
                }

                if (viewDir == 0)
                {
                    targetTex = walkPhase == 1 ? (crouchFrontStepLTex ?? crouchFrontIdleTex)
                        : (walkPhase == 3 ? (crouchFrontStepRTex ?? crouchFrontIdleTex) : crouchFrontIdleTex);
                }
                else if (viewDir == 1)
                {
                    Texture2D idleBack = crouchBackIdleTex ?? crouchFrontIdleTex;
                    targetTex = walkPhase == 1 ? (crouchBackStepLTex ?? idleBack)
                        : (walkPhase == 3 ? (crouchBackStepRTex ?? idleBack) : idleBack);
                }
                else
                {
                    Texture2D idleSide = crouchSideIdleTex ?? crouchFrontIdleTex;
                    targetTex = walkPhase == 1 ? (crouchSideStepLTex ?? idleSide)
                        : (walkPhase == 3 ? (crouchSideStepRTex ?? idleSide) : idleSide);
                }
            }

            if (poseMaterial != null && targetTex != null && poseMaterial.mainTexture != targetTex)
            {
                poseMaterial.mainTexture = targetTex;
            }

            float aspect = (targetTex != null && targetTex.height > 0) ? (float)targetTex.width / targetTex.height : 0.75f;
            float spriteHeight = sittingMode ? 1.32f : 1.22f;
            float spriteWidth = spriteHeight * aspect;
            poseBillboardObject.transform.localScale = new Vector3(flipHorizontal ? -spriteWidth : spriteWidth, spriteHeight, 1f);

            // Ground bottom of sprite flush with floor (standing root is at Y_ground + 0.90m; crouching root is at Y_ground + 0.45m)
            // When riding the gigantic dragon, seat the rider flush on the dragon's shoulders/back (no floating gap)
            float rootToGroundOffset = (mountState == 4) ? -0.35f : (isCrouching ? -0.45f : -0.90f);
            poseBillboardObject.transform.localPosition = new Vector3(0f, rootToGroundOffset + (spriteHeight * 0.5f), 0f);
        }

        private void OnDestroy()
        {
            DisposePoseAssets();
        }

        private static void DestroyIfNotNull(UnityEngine.Object obj)
        {
            if (obj != null)
                Destroy(obj);
        }

        public void SetCellVisibility(bool isVisible)
        {
            if (gameObject.activeSelf != isVisible)
            {
                gameObject.SetActive(isVisible);
                if (isVisible)
                {
                    transform.position = targetPosition;
                    transform.rotation = targetRotation;
                }
            }
        }

        private void UpdateHeldLightVisual()
        {
            bool showLight = !isDowned && wildshapeForm == 0 && lightSourceType > 0;
            if (!showLight)
            {
                if (heldLightObject != null && heldLightObject.activeSelf)
                    heldLightObject.SetActive(false);
                return;
            }

            if (heldLightObject == null)
            {
                heldLightObject = new GameObject("PuppetHeldLight");
                heldLightObject.transform.SetParent(transform, false);
                heldLightObject.transform.localPosition = new Vector3(-0.42f, 0.25f, 0.35f);

                heldPointLight = heldLightObject.AddComponent<Light>();
                heldPointLight.type = LightType.Point;
                heldPointLight.shadows = LightShadows.None;

                GameObject ember = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ember.name = "HeldLightFlame";
                Destroy(ember.GetComponent<Collider>());
                ember.transform.SetParent(heldLightObject.transform, false);
                ember.transform.localPosition = Vector3.zero;
                ember.transform.localScale = Vector3.one * 0.14f;
                heldFlameRenderer = ember.GetComponent<Renderer>();
                if (heldFlameRenderer != null)
                {
                    Shader unlit = Shader.Find("Unlit/Color") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
                    heldFlameRenderer.material = new Material(unlit);
                    heldFlameRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    heldFlameRenderer.receiveShadows = false;
                }
            }

            if (!heldLightObject.activeSelf)
                heldLightObject.SetActive(true);

            bool isLantern = (lightSourceType == 2);
            float flicker = 0.88f + 0.12f * Mathf.Sin(Time.time * 9.5f + connectionId * 1.7f);
            if (heldPointLight != null)
            {
                heldPointLight.color = isLantern ? new Color(1.0f, 0.82f, 0.45f) : new Color(1.0f, 0.62f, 0.22f);
                heldPointLight.range = isLantern ? 15f : 12f;
                heldPointLight.intensity = (isLantern ? 1.45f : 1.65f) * flicker;
            }
            if (heldFlameRenderer != null && heldFlameRenderer.material != null)
            {
                heldFlameRenderer.material.color = isLantern ? new Color(1.0f, 0.88f, 0.48f, 1f) : new Color(1.0f, 0.56f, 0.15f, 1f);
            }
        }

        public void ApplyTransform(Vector3 pos, float yaw, bool moving, bool crouching, bool attacking, int weapon, bool sitting = false, byte mount = 0, byte wildshape = 0, byte lightType = 0)
        {
            targetPosition = pos;
            targetRotation = Quaternion.Euler(0, yaw, 0);
            isMoving = moving;
            isCrouching = crouching;
            isSitting = sitting;
            mountState = mount;
            wildshapeForm = wildshape;
            lightSourceType = lightType;
            isAttacking = attacking;
            weaponType = weapon;

            if (Vector3.Distance(transform.position, pos) > snapDistance)
            {
                transform.position = pos;
                transform.rotation = targetRotation;
            }
        }

        public DaggerfallEntityBehaviour EntityBehaviour => GetComponent<DaggerfallEntityBehaviour>();

        public void TriggerCastAnimation()
        {
            if (mobileUnit != null && mobileUnit.gameObject.activeSelf)
            {
                try
                {
                    var summary = mobileUnit.Summary;
                    if (summary.Enemy.HasSpellAnimation && summary.Enemy.SpellAnimFrames != null && summary.Enemy.SpellAnimFrames.Length > 0)
                    {
                        mobileUnit.ChangeEnemyState(MobileStates.Spell);
                    }
                    else
                    {
                        mobileUnit.ChangeEnemyState(MobileStates.PrimaryAttack);
                    }
                    castAnimTimer = 0.5f;
                }
                catch (System.Exception ex)
                {
                    UnityEngine.Debug.LogWarning($"[DFU Magic] Failed to trigger cast animation on puppet: {ex.Message}");
                }
            }
        }

        public void TriggerAttackAnimation()
        {
            if (mobileUnit != null && mobileUnit.gameObject.activeSelf)
            {
                try
                {
                    MobileStates attackState = (weaponType == (int)WeaponTypes.Bow) ? MobileStates.RangedAttack1 : MobileStates.PrimaryAttack;
                    mobileUnit.ChangeEnemyState(attackState);
                    castAnimTimer = 0.5f;
                }
                catch (System.Exception ex)
                {
                    UnityEngine.Debug.LogWarning($"[DFU Attack] Failed to trigger attack animation on puppet: {ex.Message}");
                }
            }
        }
    }
}
