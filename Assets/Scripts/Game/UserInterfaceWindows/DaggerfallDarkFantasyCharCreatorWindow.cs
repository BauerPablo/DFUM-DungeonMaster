using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using DaggerfallConnect;
using DaggerfallConnect.Arena2;
using DaggerfallWorkshop.Game.Entity;
using DaggerfallWorkshop.Game.Formulas;
using DaggerfallWorkshop.Game.Items;
using DaggerfallWorkshop.Game.Networking;
using DaggerfallWorkshop.Game.Player;
using DaggerfallWorkshop.Game.UserInterface;
using DaggerfallWorkshop.Game.Utility;
using DaggerfallWorkshop.Utility;

namespace DaggerfallWorkshop.Game.UserInterfaceWindows
{
    /// <summary>
    /// Unified Dark Fantasy Pixel-Art Character Creator replacing the 14-window classic wizard
    /// for both Single-Player and Multiplayer Lobby while preserving all classic Daggerfall mechanics
    /// (races, 18 classes, class quiz, custom class builder, biography Q&A / auto-bio, attributes,
    /// skills, reflexes) plus a grounded Starting Equipment & Gold Budget outfitter step.
    /// </summary>
    public class DaggerfallDarkFantasyCharCreatorWindow : DaggerfallBaseWindow
    {
        #region Constants & Enums

        private const int MainWidth = 308;
        private const int MainHeight = 192;
        private const int StepCount = 8;

        private const string newGameCinematic1 = "ANIM0000.VID";
        private const string newGameCinematic2 = "ANIM0001.VID";
        private const string newGameCinematic3 = "ANIM0012.VID";

        private const int startClassDescriptionID = 2100;
        private const int minStatBonusRoll = 0;
        private const int maxStatBonusRoll = 10;
        private const int minStatBonusPool = 6;
        private const int maxStatBonusPool = 14;
        private const int skillBonusPoolPerGroup = 6;
        private const int minPrimarySkill = 28;
        private const int minMajorSkill = 18;
        private const int minMinorSkill = 13;
        private const int maxSkillBonusRoll = 3;

        private static readonly string[] StepShortLabels =
        {
            "1.ORIG", "2.CLAS", "3.BIO", "4.NAME", "5.STAT", "6.SKIL", "7.GEAR", "8.DONE"
        };

        private static readonly string[] StatShortNames =
        {
            "STR", "INT", "WIL", "AGI", "END", "PER", "SPD", "LUK"
        };

        private static readonly string[] StatFullNames =
        {
            "Strength", "Intelligence", "Willpower", "Agility",
            "Endurance", "Personality", "Speed", "Luck"
        };

        private static readonly string[] ReflexNames =
        {
            "Very High", "High", "Average", "Low", "Very Low"
        };

        #endregion

        #region Fields

        private readonly bool isForMultiplayerLobby;
        private readonly Action<CharacterDocument> onCharacterConfirmedCallback;

        private StartGameBehaviour startGameBehaviour;
        private CharacterDocument characterDocument = new CharacterDocument();
        private NameHelper nameHelper = new NameHelper();

        // Navigation state
        private int currentStep = 0;
        private int highestReachedStep = 0;
        private string statusMessage = string.Empty;
        private Color statusMessageColor = DarkFantasyPixelArtTheme.TextWarnAmber;

        // Data catalogs
        private List<RaceTemplate> orderedRaces = new List<RaceTemplate>();
        private int selectedRaceIndex = 0;
        private List<DFCareer> classicClasses = new List<DFCareer>();
        private int selectedClassListIndex = 0;
        private bool isCustomClassSelected = false;

        // Classic sub-modals (reused cleanly for Quiz and Custom Class Builder)
        private CreateCharClassQuestions classQuestionsModal;
        private CreateCharCustomClass customClassModal;

        // Biography state
        private bool bioCompleted = false;
        private bool bioInteractiveMode = false;
        private BiogFile activeBiogFile;
        private int activeBiogQuestionIndex = 0;
        private int bioAnswerPage = 0;
        private string bioSummaryText = string.Empty;
        private int bioClassIndexGenerated = -1;

        // Identity state
        private string enteredName = string.Empty;
        private TextBox nameTextBox;
        private ImageData[] cachedFaceImages = new ImageData[10];
        private int cachedFaceRaceId = -1;
        private Genders cachedFaceGender = Genders.Male;
        private IMECompositionMode prevIME;

        // Attributes state
        private bool statsRolled = false;
        private DFCareer statsRolledForCareer;
        private DaggerfallStats rolledBaseStats = new DaggerfallStats();
        private DaggerfallStats workingStats = new DaggerfallStats();
        private int statBonusPool = 0;
        private bool hasSavedStatRoll = false;
        private DaggerfallStats savedBaseStats = new DaggerfallStats();
        private DaggerfallStats savedWorkingStats = new DaggerfallStats();
        private int savedStatBonusPool = 0;

        // Skills state
        private bool skillsRolled = false;
        private DFCareer skillsRolledForCareer;
        private DaggerfallSkills rolledBaseSkills = new DaggerfallSkills();
        private DaggerfallSkills workingSkills = new DaggerfallSkills();
        private int primarySkillPool = skillBonusPoolPerGroup;
        private int majorSkillPool = skillBonusPoolPerGroup;
        private int minorSkillPool = skillBonusPoolPerGroup;
        private int activeSkillGroupTab = 0; // 0=Primary, 1=Major, 2=Minor
        private IEnumerable<int> cachedBioSkillBonuses;

        // Starting equipment shop state
        private int startingBudget = StartingEquipmentCatalog.DefaultStartingBudget;
        private StartingEquipmentCatalog.Category activeGearCategory = StartingEquipmentCatalog.Category.Weapons;
        private int gearCatalogPage = 0;
        private int gearCartPage = 0;
        private readonly Dictionary<string, int> gearCart = new Dictionary<string, int>();
        private bool starterKitInitialized = false;

        // Theme & Background textures
        private Texture2D bgOriginsTex;
        private Texture2D bgChronicleTex;
        private Texture2D bgTrainingTex;
        private Texture2D bgArmoryTex;
        private Texture2D bgFallbackTex;

        private Texture2D mainFrameTex;
        private Texture2D contentRecessedTex;
        private Texture2D parchmentTex;
        private Texture2D goldBtnTex;
        private Texture2D emeraldBtnTex;
        private Texture2D crimsonBtnTex;
        private Texture2D ironBtnTex;
        private Texture2D stepActiveTex;
        private Texture2D stepDoneTex;
        private Texture2D stepLockedTex;

        // Root UI panels
        private Panel mainPanel = new Panel();
        private Panel contentPanel = new Panel();
        private Button[] stepButtons = new Button[StepCount];
        private TextLabel titleLabel;
        private TextLabel statusLabel;
        private Button backButton;
        private TextLabel backButtonLabel;
        private Button nextButton;
        private TextLabel nextButtonLabel;

        #endregion

        #region Constructors

        public DaggerfallDarkFantasyCharCreatorWindow(IUserInterfaceManager uiManager)
            : this(uiManager, false, null)
        {
        }

        public DaggerfallDarkFantasyCharCreatorWindow(
            IUserInterfaceManager uiManager,
            bool isForMultiplayerLobby,
            Action<CharacterDocument> onCharacterConfirmedCallback = null)
            : base(uiManager)
        {
            this.isForMultiplayerLobby = isForMultiplayerLobby;
            this.onCharacterConfirmedCallback = onCharacterConfirmedCallback;
        }

        #endregion

        #region Lifecycle

        protected override void Setup()
        {
            startGameBehaviour = GameObject.FindObjectOfType<StartGameBehaviour>();

            LoadStageBackgrounds();
            GenerateThemeTextures();
            LoadRacesAndClasses();
            InitializeDefaultCharacterState();

            ParentPanel.BackgroundColor = new Color(0.03f, 0.02f, 0.04f, 1f);
            NativePanel.BackgroundColor = Color.clear;

            mainPanel.HorizontalAlignment = HorizontalAlignment.Center;
            mainPanel.VerticalAlignment = VerticalAlignment.Middle;
            mainPanel.Size = new Vector2(MainWidth, MainHeight);
            mainPanel.BackgroundTexture = mainFrameTex;
            NativePanel.Components.Add(mainPanel);

            // Title bar
            titleLabel = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 5), mainPanel);
            titleLabel.Text = isForMultiplayerLobby
                ? "CHARACTER CREATOR  [MULTIPLAYER LOBBY]"
                : "DARK FANTASY CHARACTER CREATOR";
            titleLabel.TextColor = DarkFantasyPixelArtTheme.TextGold;
            titleLabel.HorizontalAlignment = HorizontalAlignment.Center;
            titleLabel.TextScale = 0.92f;

            // Stepper bar (8 pills)
            float stepStartX = 6f;
            float stepW = 36f;
            float stepGap = 1f;
            for (int i = 0; i < StepCount; i++)
            {
                int idx = i;
                Button sBtn = DaggerfallUI.AddButton(new Vector2(stepStartX + i * (stepW + stepGap), 15), new Vector2(stepW, 10), mainPanel);
                TextLabel sLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), sBtn);
                sLbl.Text = StepShortLabels[i];
                sLbl.TextScale = 0.72f;
                sLbl.HorizontalAlignment = HorizontalAlignment.Center;
                sBtn.OnMouseClick += (s, e) =>
                {
                    if (idx <= highestReachedStep && idx != currentStep)
                    {
                        SaveCurrentStepTransientInputs();
                        GoToStep(idx);
                    }
                };
                stepButtons[i] = sBtn;
            }

            // Main recessed content area
            contentPanel.Position = new Vector2(6, 27);
            contentPanel.Size = new Vector2(MainWidth - 12, 136);
            contentPanel.BackgroundTexture = contentRecessedTex;
            mainPanel.Components.Add(contentPanel);

            // Inline status/validation line
            statusLabel = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, new Vector2(8, 165), string.Empty, mainPanel);
            statusLabel.TextScale = 0.78f;
            statusLabel.TextColor = DarkFantasyPixelArtTheme.TextWarnAmber;

            // Bottom navigation bar
            Button cancelBtn = DaggerfallUI.AddButton(new Vector2(6, 174), new Vector2(64, 13), mainPanel);
            cancelBtn.BackgroundTexture = crimsonBtnTex;
            TextLabel cancelLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), cancelBtn);
            cancelLbl.Text = isForMultiplayerLobby ? "TO LOBBY" : "CANCEL";
            cancelLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            cancelLbl.TextScale = 0.85f;
            cancelLbl.HorizontalAlignment = HorizontalAlignment.Center;
            cancelBtn.OnMouseClick += (s, e) => CancelAndExit();

            backButton = DaggerfallUI.AddButton(new Vector2(74, 174), new Vector2(64, 13), mainPanel);
            backButton.BackgroundTexture = ironBtnTex;
            backButtonLabel = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), backButton);
            backButtonLabel.Text = "< BACK";
            backButtonLabel.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            backButtonLabel.TextScale = 0.85f;
            backButtonLabel.HorizontalAlignment = HorizontalAlignment.Center;
            backButton.OnMouseClick += (s, e) =>
            {
                SaveCurrentStepTransientInputs();
                if (currentStep > 0)
                    GoToStep(currentStep - 1);
                else
                    CancelAndExit();
            };

            nextButton = DaggerfallUI.AddButton(new Vector2(182, 174), new Vector2(120, 13), mainPanel);
            nextButton.BackgroundTexture = emeraldBtnTex;
            nextButtonLabel = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), nextButton);
            nextButtonLabel.Text = "NEXT STEP >";
            nextButtonLabel.TextColor = DarkFantasyPixelArtTheme.GoldBright;
            nextButtonLabel.TextScale = 0.88f;
            nextButtonLabel.HorizontalAlignment = HorizontalAlignment.Center;
            nextButton.OnMouseClick += (s, e) => HandleNextOrConfirm();

            GoToStep(0);
        }

        public override void OnPush()
        {
            base.OnPush();
            prevIME = Input.imeCompositionMode;
            Input.imeCompositionMode = IMECompositionMode.On;
            InputManager.Instance.CursorVisible = true;
        }

        public override void OnReturn()
        {
            base.OnReturn();
            InputManager.Instance.CursorVisible = true;
            if (IsSetup)
                RebuildCurrentStepUI();
        }

        public override void OnPop()
        {
            Input.imeCompositionMode = prevIME;
            base.OnPop();
        }

        public override void Update()
        {
            base.Update();
            InputManager.Instance.CursorVisible = true;

            // Allow ESC to step back cleanly (only when no text box has focus)
            if (FocusControl == null && InputManager.Instance.GetBackButtonUp())
            {
                SaveCurrentStepTransientInputs();
                if (currentStep > 0)
                    GoToStep(currentStep - 1);
                else
                    CancelAndExit();
            }
        }

        #endregion

        #region Initialization & Assets

        private void LoadStageBackgrounds()
        {
            bgOriginsTex = LoadPixelBg("Screens/charcreate_origins");
            bgChronicleTex = LoadPixelBg("Screens/charcreate_chronicle");
            bgTrainingTex = LoadPixelBg("Screens/charcreate_training");
            bgArmoryTex = LoadPixelBg("Screens/charcreate_armory");
            bgFallbackTex = LoadPixelBg("Screens/background_menu");
        }

        private Texture2D LoadPixelBg(string resourcePath)
        {
            Texture2D tex = Resources.Load<Texture2D>(resourcePath);
            if (tex != null)
                tex.filterMode = FilterMode.Point;
            return tex;
        }

        private void ApplyStageBackground(int step)
        {
            Texture2D tex = bgFallbackTex;
            if (step <= 1 && bgOriginsTex != null)
                tex = bgOriginsTex;
            else if (step <= 3 && bgChronicleTex != null)
                tex = bgChronicleTex;
            else if (step <= 5 && bgTrainingTex != null)
                tex = bgTrainingTex;
            else if (bgArmoryTex != null)
                tex = bgArmoryTex;

            if (tex != null)
            {
                ParentPanel.BackgroundTexture = tex;
                ParentPanel.BackgroundTextureLayout = BackgroundLayout.ScaleToFit;
                NativePanel.BackgroundTexture = tex;
                NativePanel.BackgroundTextureLayout = BackgroundLayout.StretchToFill;
            }
        }

        private void GenerateThemeTextures()
        {
            mainFrameTex = DarkFantasyPixelArtTheme.CreateOrnateWindowTexture(
                MainWidth, MainHeight, new Color32(15, 13, 19, 224), false);
            contentRecessedTex = DarkFantasyPixelArtTheme.CreateRecessedPanelTexture(
                MainWidth - 12, 136, false);
            parchmentTex = DarkFantasyPixelArtTheme.CreateOrnateWindowTexture(
                156, 126, DarkFantasyPixelArtTheme.ParchmentBase, true);

            goldBtnTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(
                120, 14, new Color32(126, 90, 34, 248), DarkFantasyPixelArtTheme.GoldBright, new Color32(60, 40, 14, 255));
            emeraldBtnTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(
                120, 14, DarkFantasyPixelArtTheme.EmeraldBase, DarkFantasyPixelArtTheme.EmeraldHighlight, DarkFantasyPixelArtTheme.EmeraldShadow);
            crimsonBtnTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(
                120, 14, DarkFantasyPixelArtTheme.CrimsonBase, DarkFantasyPixelArtTheme.CrimsonHighlight, DarkFantasyPixelArtTheme.CrimsonShadow);
            ironBtnTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(
                120, 14, DarkFantasyPixelArtTheme.IronButtonBase, DarkFantasyPixelArtTheme.IronButtonHighlight, DarkFantasyPixelArtTheme.IronButtonShadow);

            stepActiveTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(
                36, 10, new Color32(128, 92, 34, 255), DarkFantasyPixelArtTheme.GoldBright, new Color32(58, 38, 12, 255), false);
            stepDoneTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(
                36, 10, DarkFantasyPixelArtTheme.EmeraldBase, DarkFantasyPixelArtTheme.EmeraldHighlight, DarkFantasyPixelArtTheme.EmeraldShadow, false);
            stepLockedTex = DarkFantasyPixelArtTheme.CreatePixelButtonTexture(
                36, 10, new Color32(34, 30, 38, 245), new Color32(52, 48, 58, 255), new Color32(18, 16, 22, 255), false);
        }

        private void LoadRacesAndClasses()
        {
            orderedRaces.Clear();
            Dictionary<int, RaceTemplate> raceDict = RaceTemplate.GetRaceDictionary();
            Races[] order =
            {
                Races.Breton, Races.Redguard, Races.Nord, Races.DarkElf,
                Races.HighElf, Races.WoodElf, Races.Khajiit, Races.Argonian
            };
            foreach (Races r in order)
            {
                if (raceDict.TryGetValue((int)r, out RaceTemplate tmpl) && tmpl != null)
                    orderedRaces.Add(tmpl);
            }
            if (orderedRaces.Count == 0)
                orderedRaces.Add(new Breton());

            classicClasses.Clear();
            try
            {
                string[] files = Directory.GetFiles(DaggerfallUnity.Instance.Arena2Path, "CLASS*.CFG");
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                // Classic DFU skips the final template (CLASS18.CFG is custom template)
                int count = Mathf.Max(0, files.Length - 1);
                for (int i = 0; i < count; i++)
                {
                    ClassFile cf = new ClassFile(files[i]);
                    if (cf.Career != null)
                        classicClasses.Add(cf.Career);
                }
            }
            catch (Exception ex)
            {
                DaggerfallUnity.LogMessage($"[DFU CharCreator] Failed to enumerate CLASS*.CFG: {ex.Message}");
            }

            if (classicClasses.Count == 0)
                classicClasses.Add(DaggerfallEntity.GetClassCareerTemplate(ClassCareers.Warrior));
        }

        private void InitializeDefaultCharacterState()
        {
            selectedRaceIndex = 0;
            selectedClassListIndex = Mathf.Min(16, classicClasses.Count - 1); // Default Warrior if present
            isCustomClassSelected = false;

            characterDocument = new CharacterDocument();
            characterDocument.raceTemplate = orderedRaces[selectedRaceIndex];
            characterDocument.gender = Genders.Male;
            characterDocument.career = classicClasses[selectedClassListIndex];
            characterDocument.classIndex = selectedClassListIndex;
            characterDocument.isCustom = false;
            characterDocument.reflexes = PlayerReflexes.Average;
            characterDocument.faceIndex = 0;

            string defaultAlias = PlayerPrefs.GetString("DFU_LastPlayerName", string.Empty);
            if (!string.IsNullOrEmpty(defaultAlias) && isForMultiplayerLobby)
                enteredName = defaultAlias;
            else
                enteredName = GenerateRandomNameForCurrentRace();
            characterDocument.name = enteredName;
        }

        #endregion

        #region Step Navigation & Validation

        private void GoToStep(int step)
        {
            currentStep = Mathf.Clamp(step, 0, StepCount - 1);
            if (currentStep > highestReachedStep)
                highestReachedStep = currentStep;

            SetStatus(string.Empty, DarkFantasyPixelArtTheme.TextMuted);

            // Lazy-prepare dependent data upon entering a step
            if (currentStep == 2)
                EnsureBiographyReady();
            else if (currentStep == 4)
                EnsureStatsRolled();
            else if (currentStep == 5)
                EnsureSkillsRolled();
            else if (currentStep == 6)
                EnsureStarterKitInitialized();

            ApplyStageBackground(currentStep);
            UpdateStepperVisuals();
            UpdateBottomNavButtons();
            RebuildCurrentStepUI();
        }

        private void UpdateStepperVisuals()
        {
            for (int i = 0; i < StepCount; i++)
            {
                Button btn = stepButtons[i];
                if (btn == null) continue;

                if (i == currentStep)
                    btn.BackgroundTexture = stepActiveTex;
                else if (i < currentStep || i <= highestReachedStep)
                    btn.BackgroundTexture = stepDoneTex;
                else
                    btn.BackgroundTexture = stepLockedTex;

                if (btn.Components.Count > 0 && btn.Components[0] is TextLabel lbl)
                {
                    lbl.TextColor = (i == currentStep)
                        ? DarkFantasyPixelArtTheme.GoldBright
                        : (i <= highestReachedStep ? DarkFantasyPixelArtTheme.TextIvory : DarkFantasyPixelArtTheme.TextMuted);
                }
            }
        }

        private void UpdateBottomNavButtons()
        {
            backButtonLabel.Text = currentStep == 0 ? "< EXIT" : "< BACK";
            if (currentStep == StepCount - 1)
            {
                nextButton.BackgroundTexture = emeraldBtnTex;
                nextButtonLabel.Text = isForMultiplayerLobby ? "CONFIRM -> LOBBY" : "BEGIN ADVENTURE";
                nextButtonLabel.TextColor = DarkFantasyPixelArtTheme.GoldBright;
            }
            else
            {
                nextButton.BackgroundTexture = goldBtnTex;
                nextButtonLabel.Text = "NEXT STEP >";
                nextButtonLabel.TextColor = DarkFantasyPixelArtTheme.GoldBright;
            }
        }

        private void SaveCurrentStepTransientInputs()
        {
            if (currentStep == 3 && nameTextBox != null)
            {
                enteredName = nameTextBox.Text.Trim();
                characterDocument.name = enteredName;
            }
        }

        private void HandleNextOrConfirm()
        {
            SaveCurrentStepTransientInputs();

            switch (currentStep)
            {
                case 0: // Origin
                    if (characterDocument.raceTemplate == null)
                    {
                        SetStatus("Select a race before continuing.", DarkFantasyPixelArtTheme.TextWarnAmber);
                        return;
                    }
                    GoToStep(1);
                    break;

                case 1: // Class
                    if (characterDocument.career == null)
                    {
                        SetStatus("Choose a class, complete the quiz, or build a custom class.", DarkFantasyPixelArtTheme.TextWarnAmber);
                        return;
                    }
                    // If class changed since bio/stats/skills were rolled, mark them to refresh
                    if (bioClassIndexGenerated != characterDocument.classIndex)
                        bioCompleted = false;
                    GoToStep(2);
                    break;

                case 2: // Biography
                    if (!bioCompleted)
                    {
                        // Auto-complete cleanly if player presses Next without finishing quiz
                        AutoGenerateBiography();
                    }
                    GoToStep(3);
                    break;

                case 3: // Identity
                    if (string.IsNullOrWhiteSpace(enteredName))
                    {
                        SetStatus("Please enter a character name (or click RANDOM).", DarkFantasyPixelArtTheme.TextWarnAmber);
                        return;
                    }
                    characterDocument.name = enteredName;
                    GoToStep(4);
                    break;

                case 4: // Attributes
                    if (statBonusPool > 0)
                    {
                        SetStatus($"Distribute {statBonusPool} remaining attribute bonus point(s) first.", DarkFantasyPixelArtTheme.TextWarnAmber);
                        return;
                    }
                    characterDocument.startingStats.Copy(rolledBaseStats);
                    characterDocument.workingStats.Copy(workingStats);
                    GoToStep(5);
                    break;

                case 5: // Skills
                    int totalSkillsLeft = primarySkillPool + majorSkillPool + minorSkillPool;
                    if (totalSkillsLeft > 0)
                    {
                        SetStatus($"Distribute remaining skill points (Pri:{primarySkillPool} Maj:{majorSkillPool} Min:{minorSkillPool}).", DarkFantasyPixelArtTheme.TextWarnAmber);
                        return;
                    }
                    characterDocument.startingSkills.Copy(rolledBaseSkills);
                    characterDocument.workingSkills.Copy(workingSkills);
                    GoToStep(6);
                    break;

                case 6: // Starting Equipment
                    BakeStartingEquipmentToDocument();
                    GoToStep(7);
                    break;

                case 7: // Summary & Final Confirm
                    FinalizeCharacterCreation();
                    break;
            }
        }

        private void SetStatus(string msg, Color color)
        {
            statusMessage = msg ?? string.Empty;
            statusMessageColor = color;
            if (statusLabel != null)
            {
                statusLabel.Text = statusMessage;
                statusLabel.TextColor = statusMessageColor;
            }
        }

        private void CancelAndExit()
        {
            if (isForMultiplayerLobby && DFUNetworkManager.Instance != null)
            {
                DFUNetworkManager.Instance.isCreatingCharacterForLobby = false;
            }
            CloseWindow();
        }

        #endregion

        #region Step UI Dispatch

        private void RebuildCurrentStepUI()
        {
            contentPanel.Components.Clear();
            nameTextBox = null;

            switch (currentStep)
            {
                case 0: BuildStep0_Origin(); break;
                case 1: BuildStep1_Class(); break;
                case 2: BuildStep2_Biography(); break;
                case 3: BuildStep3_Identity(); break;
                case 4: BuildStep4_Attributes(); break;
                case 5: BuildStep5_Skills(); break;
                case 6: BuildStep6_Equipment(); break;
                case 7: BuildStep7_Summary(); break;
            }
        }

        #endregion

        #region Step 0: Origin (Race & Gender)

        private void BuildStep0_Origin()
        {
            AddSectionHeader("SELECT RACE & GENDER", new Vector2(8, 5));

            // Left column: 8 Races
            float y = 16f;
            for (int i = 0; i < orderedRaces.Count; i++)
            {
                int idx = i;
                RaceTemplate race = orderedRaces[i];
                bool isSel = (idx == selectedRaceIndex);

                Button rBtn = DaggerfallUI.AddButton(new Vector2(8, y), new Vector2(114, 11), contentPanel);
                rBtn.BackgroundTexture = isSel ? goldBtnTex : ironBtnTex;
                TextLabel rLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(6, 2), rBtn);
                rLbl.Text = race.Name;
                rLbl.TextColor = isSel ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
                rLbl.TextScale = 0.82f;
                rBtn.OnMouseClick += (s, e) =>
                {
                    selectedRaceIndex = idx;
                    characterDocument.raceTemplate = orderedRaces[idx];
                    DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
                    RebuildCurrentStepUI();
                };
                y += 12f;
            }

            // Gender toggle buttons below races
            bool isMale = characterDocument.gender == Genders.Male;
            Button maleBtn = DaggerfallUI.AddButton(new Vector2(8, 116), new Vector2(55, 13), contentPanel);
            maleBtn.BackgroundTexture = isMale ? emeraldBtnTex : ironBtnTex;
            TextLabel maleLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), maleBtn);
            maleLbl.Text = "MALE";
            maleLbl.TextColor = isMale ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
            maleLbl.TextScale = 0.82f;
            maleLbl.HorizontalAlignment = HorizontalAlignment.Center;
            maleBtn.OnMouseClick += (s, e) =>
            {
                characterDocument.gender = Genders.Male;
                RebuildCurrentStepUI();
            };

            Button femaleBtn = DaggerfallUI.AddButton(new Vector2(67, 116), new Vector2(55, 13), contentPanel);
            femaleBtn.BackgroundTexture = !isMale ? emeraldBtnTex : ironBtnTex;
            TextLabel femaleLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), femaleBtn);
            femaleLbl.Text = "FEMALE";
            femaleLbl.TextColor = !isMale ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
            femaleLbl.TextScale = 0.82f;
            femaleLbl.HorizontalAlignment = HorizontalAlignment.Center;
            femaleBtn.OnMouseClick += (s, e) =>
            {
                characterDocument.gender = Genders.Female;
                RebuildCurrentStepUI();
            };

            // Right parchment lore & portrait card
            Panel card = AddParchmentCard(new Vector2(128, 6), new Vector2(162, 124));
            RaceTemplate activeRace = characterDocument.raceTemplate ?? orderedRaces[0];

            // Portrait thumbnail
            EnsureFaceCache();
            Panel faceBox = new Panel();
            faceBox.Position = new Vector2(118, 7);
            faceBox.Size = new Vector2(36, 36);
            faceBox.BackgroundColor = new Color32(22, 18, 14, 255);
            faceBox.Outline.Enabled = true;
            faceBox.Outline.Color = DarkFantasyPixelArtTheme.ParchmentBorder;
            card.Components.Add(faceBox);

            if (cachedFaceImages[characterDocument.faceIndex].texture != null)
            {
                Panel faceImg = new Panel();
                faceImg.HorizontalAlignment = HorizontalAlignment.Center;
                faceImg.VerticalAlignment = VerticalAlignment.Middle;
                faceImg.Size = new Vector2(32, 32);
                faceImg.BackgroundTexture = cachedFaceImages[characterDocument.faceIndex].texture;
                faceImg.BackgroundTextureLayout = BackgroundLayout.ScaleToFit;
                faceBox.Components.Add(faceImg);
            }

            AddParchmentLabel(activeRace.Name.ToUpper(), new Vector2(7, 8), card, 0.95f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Gender: {(isMale ? "Male" : "Female")}", new Vector2(7, 19), card, 0.80f, DarkFantasyPixelArtTheme.ParchmentBorder);
            AddParchmentLabel($"Home: {GetProvinceNameForRace((Races)activeRace.ID)}", new Vector2(7, 29), card, 0.78f, DarkFantasyPixelArtTheme.ParchmentBorder);

            // Wrapped racial description from Daggerfall TextProvider
            string desc = ExtractPlainTextFromRSCTokens(activeRace.DescriptionID);
            AddWrappedParchmentText(desc, new Vector2(7, 46), 148, 74, card, 0.76f);
        }

        #endregion

        #region Step 1: Class (18 Classic, Quiz, Custom Class)

        private void BuildStep1_Class()
        {
            // Mode buttons across top
            Button listModeBtn = DaggerfallUI.AddButton(new Vector2(8, 5), new Vector2(90, 12), contentPanel);
            listModeBtn.BackgroundTexture = !isCustomClassSelected ? goldBtnTex : ironBtnTex;
            TextLabel lmLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), listModeBtn);
            lmLbl.Text = "18 CLASSIC CLASSES";
            lmLbl.TextScale = 0.74f;
            lmLbl.TextColor = !isCustomClassSelected ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
            lmLbl.HorizontalAlignment = HorizontalAlignment.Center;
            listModeBtn.OnMouseClick += (s, e) =>
            {
                isCustomClassSelected = false;
                characterDocument.isCustom = false;
                if (selectedClassListIndex >= 0 && selectedClassListIndex < classicClasses.Count)
                {
                    characterDocument.career = classicClasses[selectedClassListIndex];
                    characterDocument.classIndex = selectedClassListIndex;
                }
                RebuildCurrentStepUI();
            };

            Button quizBtn = DaggerfallUI.AddButton(new Vector2(102, 5), new Vector2(90, 12), contentPanel);
            quizBtn.BackgroundTexture = ironBtnTex;
            TextLabel qLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), quizBtn);
            qLbl.Text = "CLASS QUIZ";
            qLbl.TextScale = 0.74f;
            qLbl.TextColor = DarkFantasyPixelArtTheme.TextGold;
            qLbl.HorizontalAlignment = HorizontalAlignment.Center;
            quizBtn.OnMouseClick += (s, e) => OpenClassicClassQuizModal();

            Button customBtn = DaggerfallUI.AddButton(new Vector2(196, 5), new Vector2(94, 12), contentPanel);
            customBtn.BackgroundTexture = isCustomClassSelected ? emeraldBtnTex : ironBtnTex;
            TextLabel cLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), customBtn);
            cLbl.Text = "CUSTOM CLASS";
            cLbl.TextScale = 0.74f;
            cLbl.TextColor = isCustomClassSelected ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextGold;
            cLbl.HorizontalAlignment = HorizontalAlignment.Center;
            customBtn.OnMouseClick += (s, e) => OpenClassicCustomClassModal();

            // Left: scrollable class list
            Panel listBoxFrame = new Panel();
            listBoxFrame.Position = new Vector2(8, 20);
            listBoxFrame.Size = new Vector2(114, 110);
            listBoxFrame.BackgroundColor = new Color32(10, 9, 13, 240);
            listBoxFrame.Outline.Enabled = true;
            listBoxFrame.Outline.Color = DarkFantasyPixelArtTheme.BronzeOuter;
            contentPanel.Components.Add(listBoxFrame);

            ListBox classListBox = new ListBox();
            classListBox.Position = new Vector2(3, 3);
            classListBox.Size = new Vector2(108, 104);
            classListBox.RowsDisplayed = 12;
            classListBox.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            classListBox.SelectedTextColor = DarkFantasyPixelArtTheme.GoldBright;
            listBoxFrame.Components.Add(classListBox);

            foreach (DFCareer c in classicClasses)
                classListBox.AddItem(TextManager.Instance.GetLocalizedText(c.Name));

            if (!isCustomClassSelected && selectedClassListIndex >= 0 && selectedClassListIndex < classicClasses.Count)
                classListBox.SelectIndex(selectedClassListIndex);

            classListBox.OnSelectItem += () =>
            {
                int idx = classListBox.SelectedIndex;
                if (idx >= 0 && idx < classicClasses.Count)
                {
                    isCustomClassSelected = false;
                    selectedClassListIndex = idx;
                    characterDocument.isCustom = false;
                    characterDocument.career = classicClasses[idx];
                    characterDocument.classIndex = idx;
                    DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
                    RebuildCurrentStepUI();
                }
            };

            // Right: Parchment Class Dossier
            Panel card = AddParchmentCard(new Vector2(128, 20), new Vector2(162, 110));
            DFCareer career = characterDocument.career ?? classicClasses[0];
            ITextProvider tp = DaggerfallUnity.Instance.TextProvider;

            string classHeader = isCustomClassSelected ? $"{career.Name} (CUSTOM)" : TextManager.Instance.GetLocalizedText(career.Name);
            AddParchmentLabel(classHeader.ToUpper(), new Vector2(7, 6), card, 0.90f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"HP/Lvl: {career.HitPointsPerLevel}  |  Magicka: x{career.SpellPointMultiplierValue:0.0}", new Vector2(7, 17), card, 0.78f, DarkFantasyPixelArtTheme.ParchmentBorder);

            AddParchmentLabel("PRIMARY SKILLS:", new Vector2(7, 29), card, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"  {tp.GetSkillName(career.PrimarySkill1)}, {tp.GetSkillName(career.PrimarySkill2)},", new Vector2(7, 38), card, 0.74f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"  {tp.GetSkillName(career.PrimarySkill3)}", new Vector2(7, 46), card, 0.74f, DarkFantasyPixelArtTheme.ParchmentInk);

            AddParchmentLabel("MAJOR SKILLS:", new Vector2(7, 56), card, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"  {tp.GetSkillName(career.MajorSkill1)}, {tp.GetSkillName(career.MajorSkill2)},", new Vector2(7, 65), card, 0.74f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"  {tp.GetSkillName(career.MajorSkill3)}", new Vector2(7, 73), card, 0.74f, DarkFantasyPixelArtTheme.ParchmentInk);

            string desc = isCustomClassSelected
                ? "Custom-crafted calling with tailored skills, advantages, and reputations."
                : ExtractPlainTextFromRSCTokens(startClassDescriptionID + Mathf.Clamp(characterDocument.classIndex, 0, classicClasses.Count - 1));
            AddWrappedParchmentText(desc, new Vector2(7, 84), 148, 24, card, 0.70f);
        }

        private void OpenClassicClassQuizModal()
        {
            classQuestionsModal = new CreateCharClassQuestions(uiManager);
            classQuestionsModal.OnClose += () =>
            {
                byte idx = classQuestionsModal.ClassIndex;
                if (idx != CreateCharClassQuestions.noClassIndex && idx < classicClasses.Count)
                {
                    isCustomClassSelected = false;
                    selectedClassListIndex = idx;
                    characterDocument.isCustom = false;
                    characterDocument.career = classicClasses[idx];
                    characterDocument.classIndex = idx;
                    SetStatus($"Class Quiz selected: {characterDocument.career.Name}", DarkFantasyPixelArtTheme.TextReadyGreen);
                }
                RebuildCurrentStepUI();
            };
            uiManager.PushWindow(classQuestionsModal);
        }

        private void OpenClassicCustomClassModal()
        {
            customClassModal = new CreateCharCustomClass(uiManager);
            customClassModal.OnClose += () =>
            {
                if (!customClassModal.Cancelled && customClassModal.CreatedClass != null)
                {
                    DFCareer customCareer = customClassModal.CreatedClass;
                    customCareer.Name = string.IsNullOrEmpty(customClassModal.ClassName) ? "Custom" : customClassModal.ClassName;

                    // Apply custom base attributes just like classic StartNewGameWizard
                    customCareer.Strength = customClassModal.Stats.WorkingStats.LiveStrength;
                    customCareer.Intelligence = customClassModal.Stats.WorkingStats.LiveIntelligence;
                    customCareer.Willpower = customClassModal.Stats.WorkingStats.LiveWillpower;
                    customCareer.Agility = customClassModal.Stats.WorkingStats.LiveAgility;
                    customCareer.Endurance = customClassModal.Stats.WorkingStats.LiveEndurance;
                    customCareer.Personality = customClassModal.Stats.WorkingStats.LivePersonality;
                    customCareer.Speed = customClassModal.Stats.WorkingStats.LiveSpeed;
                    customCareer.Luck = customClassModal.Stats.WorkingStats.LiveLuck;

                    characterDocument.isCustom = true;
                    characterDocument.career = customCareer;
                    characterDocument.classIndex = BiogFile.GetClassAffinityIndex(customCareer, classicClasses);
                    characterDocument.reputationMerchants = customClassModal.MerchantsRep;
                    characterDocument.reputationCommoners = customClassModal.PeasantsRep;
                    characterDocument.reputationScholars = customClassModal.ScholarsRep;
                    characterDocument.reputationNobility = customClassModal.NobilityRep;
                    characterDocument.reputationUnderworld = customClassModal.UnderworldRep;

                    isCustomClassSelected = true;
                    SetStatus($"Custom Class '{customCareer.Name}' applied!", DarkFantasyPixelArtTheme.TextReadyGreen);
                }
                RebuildCurrentStepUI();
            };
            uiManager.PushWindow(customClassModal);
        }

        #endregion

        #region Step 2: Chronicle (Biography Q&A or Auto-Generate)

        private void EnsureBiographyReady()
        {
            PickBiographyTemplateIndex();
            if (!bioCompleted && !bioInteractiveMode)
            {
                AutoGenerateBiography();
            }
        }

        private void PickBiographyTemplateIndex()
        {
            try
            {
                Regex reg = new Regex($"BIOG{characterDocument.classIndex:D2}T([0-9]+)\\.TXT", RegexOptions.IgnoreCase);
                List<Match> matches = Directory.EnumerateFiles(BiogFile.BIOGSourceFolder, "*.TXT")
                    .Select(p => reg.Match(Path.GetFileName(p)))
                    .Where(m => m.Success)
                    .ToList();

                if (matches.Count > 0)
                {
                    int pick = UnityEngine.Random.Range(0, matches.Count);
                    characterDocument.biographyIndex = int.Parse(matches[pick].Groups[1].Value);
                }
                else
                {
                    characterDocument.biographyIndex = 0;
                }
            }
            catch
            {
                characterDocument.biographyIndex = 0;
            }
        }

        private void StartInteractiveBiography()
        {
            PickBiographyTemplateIndex();
            activeBiogFile = new BiogFile(characterDocument);
            activeBiogQuestionIndex = 0;
            bioAnswerPage = 0;
            bioInteractiveMode = true;
            bioCompleted = false;
            bioSummaryText = string.Empty;
            RebuildCurrentStepUI();
        }

        private void AutoGenerateBiography()
        {
            try
            {
                PickBiographyTemplateIndex();
                System.Random rand = new System.Random(Environment.TickCount);
                BiogFile autoBiog = new BiogFile(characterDocument);
                if (autoBiog.Questions != null)
                {
                    for (int i = 0; i < autoBiog.Questions.Length; i++)
                    {
                        List<BiogFile.Answer> answers = autoBiog.Questions[i].Answers;
                        if (answers != null && answers.Count > 0)
                        {
                            int aIdx = rand.Next(0, answers.Count);
                            foreach (string eff in answers[aIdx].Effects)
                                autoBiog.AddEffect(eff, i);
                        }
                    }
                }
                autoBiog.DigestRepChanges();
                characterDocument.biographyEffects = autoBiog.AnswerEffects;
                characterDocument.backStory = autoBiog.GenerateBackstory();
                cachedBioSkillBonuses = BiogFile.GetSkillEffects(characterDocument.biographyEffects);
                bioSummaryText = BuildBiographySummaryText(characterDocument.backStory);
                bioCompleted = true;
                bioInteractiveMode = false;
                bioClassIndexGenerated = characterDocument.classIndex;
            }
            catch (Exception ex)
            {
                DaggerfallUnity.LogMessage($"[DFU CharCreator] Biography generation fallback: {ex.Message}");
                characterDocument.biographyEffects = new List<string>();
                characterDocument.backStory = new List<string> { "An adventurer bound for the Iliac Bay." };
                bioSummaryText = "An adventurer bound for the Iliac Bay.";
                bioCompleted = true;
                bioInteractiveMode = false;
                bioClassIndexGenerated = characterDocument.classIndex;
            }
        }

        private string BuildBiographySummaryText(List<string> backStory)
        {
            if (backStory == null || backStory.Count == 0)
                return "Your history has been recorded in the chronicle.";
            StringBuilder sb = new StringBuilder();
            foreach (string line in backStory)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    if (sb.Length > 0) sb.Append(" ");
                    sb.Append(line.Trim());
                }
            }
            return sb.ToString();
        }

        private void BuildStep2_Biography()
        {
            // Mode buttons
            Button qBtn = DaggerfallUI.AddButton(new Vector2(8, 5), new Vector2(136, 12), contentPanel);
            qBtn.BackgroundTexture = bioInteractiveMode ? goldBtnTex : ironBtnTex;
            TextLabel qLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), qBtn);
            qLbl.Text = "ANSWER QUESTIONS";
            qLbl.TextScale = 0.78f;
            qLbl.TextColor = bioInteractiveMode ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
            qLbl.HorizontalAlignment = HorizontalAlignment.Center;
            qBtn.OnMouseClick += (s, e) => StartInteractiveBiography();

            Button autoBtn = DaggerfallUI.AddButton(new Vector2(150, 5), new Vector2(140, 12), contentPanel);
            autoBtn.BackgroundTexture = !bioInteractiveMode ? emeraldBtnTex : ironBtnTex;
            TextLabel aLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), autoBtn);
            aLbl.Text = bioCompleted && !bioInteractiveMode ? "REROLL AUTO-BIOGRAPHY" : "AUTO-GENERATE BIOGRAPHY";
            aLbl.TextScale = 0.78f;
            aLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            aLbl.HorizontalAlignment = HorizontalAlignment.Center;
            autoBtn.OnMouseClick += (s, e) =>
            {
                AutoGenerateBiography();
                SetStatus("Biography generated! Click NEXT STEP to continue.", DarkFantasyPixelArtTheme.TextReadyGreen);
                RebuildCurrentStepUI();
            };

            if (bioInteractiveMode && activeBiogFile != null && activeBiogFile.Questions != null && activeBiogQuestionIndex < activeBiogFile.Questions.Length)
            {
                BiogFile.Question q = activeBiogFile.Questions[activeBiogQuestionIndex];
                AddSectionHeader($"QUESTION {activeBiogQuestionIndex + 1} OF {activeBiogFile.Questions.Length}", new Vector2(8, 21));

                string qLine0 = (q.Text != null && q.Text.Length > 0) ? q.Text[0] : string.Empty;
                string qLine1 = (q.Text != null && q.Text.Length > 1) ? q.Text[1] : string.Empty;

                TextLabel ql0 = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(8, 32), contentPanel);
                ql0.Text = qLine0;
                ql0.TextColor = DarkFantasyPixelArtTheme.TextIvory;
                ql0.TextScale = 0.80f;

                if (!string.IsNullOrEmpty(qLine1))
                {
                    TextLabel ql1 = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(8, 41), contentPanel);
                    ql1.Text = qLine1;
                    ql1.TextColor = DarkFantasyPixelArtTheme.TextIvory;
                    ql1.TextScale = 0.80f;
                }

                // Render answers cleanly in 2 columns (up to 10 answers = 5 rows x 2 cols)
                int ansCount = q.Answers != null ? q.Answers.Count : 0;
                int perPage = 8;
                int totalPages = Mathf.Max(1, (ansCount + perPage - 1) / perPage);
                bioAnswerPage = Mathf.Clamp(bioAnswerPage, 0, totalPages - 1);
                int start = bioAnswerPage * perPage;
                int end = Mathf.Min(ansCount, start + perPage);

                for (int i = start; i < end; i++)
                {
                    int localIdx = i - start;
                    int ansIdx = i;
                    int col = localIdx % 2;
                    int row = localIdx / 2;
                    float bx = col == 0 ? 8f : 151f;
                    float by = 54f + row * 17f;

                    Button ansBtn = DaggerfallUI.AddButton(new Vector2(bx, by), new Vector2(139, 15), contentPanel);
                    ansBtn.BackgroundTexture = ironBtnTex;
                    TextLabel ansLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(5, 4), ansBtn);
                    ansLbl.Text = TruncateText(q.Answers[ansIdx].Text, 30);
                    ansLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
                    ansLbl.TextScale = 0.72f;
                    ansBtn.OnMouseClick += (s, e) => SubmitBiographyAnswer(ansIdx);
                }

                if (totalPages > 1)
                {
                    Button prevP = DaggerfallUI.AddButton(new Vector2(8, 122), new Vector2(54, 10), contentPanel);
                    prevP.BackgroundTexture = ironBtnTex;
                    TextLabel pL = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 1), prevP);
                    pL.Text = "< MORE";
                    pL.TextScale = 0.72f;
                    pL.HorizontalAlignment = HorizontalAlignment.Center;
                    prevP.OnMouseClick += (s, e) => { bioAnswerPage = (bioAnswerPage + totalPages - 1) % totalPages; RebuildCurrentStepUI(); };

                    Button nextP = DaggerfallUI.AddButton(new Vector2(236, 122), new Vector2(54, 10), contentPanel);
                    nextP.BackgroundTexture = ironBtnTex;
                    TextLabel nL = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 1), nextP);
                    nL.Text = "MORE >";
                    nL.TextScale = 0.72f;
                    nL.HorizontalAlignment = HorizontalAlignment.Center;
                    nextP.OnMouseClick += (s, e) => { bioAnswerPage = (bioAnswerPage + 1) % totalPages; RebuildCurrentStepUI(); };
                }
            }
            else
            {
                // Parchment chronicle display
                Panel card = AddParchmentCard(new Vector2(8, 22), new Vector2(282, 108));
                AddParchmentLabel("CHARACTER CHRONICLE & BACKSTORY", new Vector2(8, 7), card, 0.86f, DarkFantasyPixelArtTheme.ParchmentInk);
                AddWrappedParchmentText(bioSummaryText, new Vector2(8, 20), 266, 82, card, 0.76f);
            }
        }

        private void SubmitBiographyAnswer(int answerIndex)
        {
            if (activeBiogFile == null || activeBiogFile.Questions == null)
                return;

            List<BiogFile.Answer> curAnswers = activeBiogFile.Questions[activeBiogQuestionIndex].Answers;
            if (answerIndex < 0 || answerIndex >= curAnswers.Count)
                return;

            foreach (string effect in curAnswers[answerIndex].Effects)
                activeBiogFile.AddEffect(effect, activeBiogQuestionIndex);

            DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);

            if (activeBiogQuestionIndex < activeBiogFile.Questions.Length - 1)
            {
                activeBiogQuestionIndex++;
                bioAnswerPage = 0;
                RebuildCurrentStepUI();
            }
            else
            {
                activeBiogFile.DigestRepChanges();
                characterDocument.biographyEffects = activeBiogFile.AnswerEffects;
                characterDocument.backStory = activeBiogFile.GenerateBackstory();
                cachedBioSkillBonuses = BiogFile.GetSkillEffects(characterDocument.biographyEffects);
                bioSummaryText = BuildBiographySummaryText(characterDocument.backStory);
                bioCompleted = true;
                bioInteractiveMode = false;
                bioClassIndexGenerated = characterDocument.classIndex;
                SetStatus("Biography completed! Review your chronicle or click NEXT STEP.", DarkFantasyPixelArtTheme.TextReadyGreen);
                RebuildCurrentStepUI();
            }
        }

        #endregion

        #region Step 3: Identity (Name, Portrait & Reflexes)

        private void BuildStep3_Identity()
        {
            AddSectionHeader("CHARACTER IDENTITY", new Vector2(8, 5));

            // Name input
            AddFormSubLabel("CHARACTER NAME:", new Vector2(8, 17));
            Panel nameBg = new Panel();
            nameBg.Position = new Vector2(8, 27);
            nameBg.Size = new Vector2(114, 13);
            nameBg.BackgroundColor = new Color32(10, 9, 14, 245);
            nameBg.Outline.Enabled = true;
            nameBg.Outline.Color = DarkFantasyPixelArtTheme.GoldHighlight;
            contentPanel.Components.Add(nameBg);

            nameTextBox = new TextBox();
            nameTextBox.Position = new Vector2(3, 3);
            nameTextBox.Size = new Vector2(108, 9);
            nameTextBox.MaxCharacters = 24;
            nameTextBox.Text = enteredName;
            nameTextBox.DefaultText = "Enter Name";
            nameTextBox.UseFocus = true;
            nameBg.Components.Add(nameTextBox);

            Button randBtn = DaggerfallUI.AddButton(new Vector2(126, 27), new Vector2(54, 13), contentPanel);
            randBtn.BackgroundTexture = goldBtnTex;
            TextLabel rLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), randBtn);
            rLbl.Text = "RANDOM";
            rLbl.TextColor = DarkFantasyPixelArtTheme.GoldBright;
            rLbl.TextScale = 0.80f;
            rLbl.HorizontalAlignment = HorizontalAlignment.Center;
            randBtn.OnMouseClick += (s, e) =>
            {
                enteredName = GenerateRandomNameForCurrentRace();
                characterDocument.name = enteredName;
                if (nameTextBox != null)
                    nameTextBox.Text = enteredName;
                DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
            };

            // Combat Reflexes selector
            AddFormSubLabel("COMBAT REFLEXES (ENEMY SPEED):", new Vector2(8, 48));
            PlayerReflexes[] reflexValues =
            {
                PlayerReflexes.VeryHigh,
                PlayerReflexes.High,
                PlayerReflexes.Average,
                PlayerReflexes.Low,
                PlayerReflexes.VeryLow
            };

            float ry = 59f;
            for (int i = 0; i < reflexValues.Length; i++)
            {
                PlayerReflexes rv = reflexValues[i];
                bool sel = characterDocument.reflexes == rv;
                Button refBtn = DaggerfallUI.AddButton(new Vector2(8, ry), new Vector2(172, 12), contentPanel);
                refBtn.BackgroundTexture = sel ? emeraldBtnTex : ironBtnTex;
                TextLabel refLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(8, 2), refBtn);
                refLbl.Text = sel ? $"> {ReflexNames[i]}  (Selected)" : $"  {ReflexNames[i]}";
                refLbl.TextColor = sel ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
                refLbl.TextScale = 0.80f;
                refBtn.OnMouseClick += (s, e) =>
                {
                    SaveCurrentStepTransientInputs();
                    characterDocument.reflexes = rv;
                    RebuildCurrentStepUI();
                };
                ry += 13.5f;
            }

            // Right: Ornate Portrait Frame & Prev/Next buttons
            Panel pCard = AddParchmentCard(new Vector2(188, 6), new Vector2(102, 124));
            AddParchmentLabel("PORTRAIT", new Vector2(0, 7), pCard, 0.88f, DarkFantasyPixelArtTheme.ParchmentInk, HorizontalAlignment.Center);

            EnsureFaceCache();
            Panel faceFrame = new Panel();
            faceFrame.Position = new Vector2(17, 20);
            faceFrame.Size = new Vector2(68, 68);
            faceFrame.BackgroundColor = new Color32(18, 14, 12, 255);
            faceFrame.Outline.Enabled = true;
            faceFrame.Outline.Color = DarkFantasyPixelArtTheme.BronzeOuter;
            pCard.Components.Add(faceFrame);

            if (cachedFaceImages[characterDocument.faceIndex].texture != null)
            {
                Panel facePanel = new Panel();
                facePanel.HorizontalAlignment = HorizontalAlignment.Center;
                facePanel.VerticalAlignment = VerticalAlignment.Middle;
                facePanel.Size = new Vector2(60, 60);
                facePanel.BackgroundTexture = cachedFaceImages[characterDocument.faceIndex].texture;
                facePanel.BackgroundTextureLayout = BackgroundLayout.ScaleToFit;
                faceFrame.Components.Add(facePanel);
            }

            AddParchmentLabel($"Face {characterDocument.faceIndex + 1} / 10", new Vector2(0, 92), pCard, 0.80f, DarkFantasyPixelArtTheme.ParchmentInk, HorizontalAlignment.Center);

            Button prevFace = DaggerfallUI.AddButton(new Vector2(8, 104), new Vector2(40, 13), pCard);
            prevFace.BackgroundTexture = ironBtnTex;
            TextLabel pfLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), prevFace);
            pfLbl.Text = "< PREV";
            pfLbl.TextScale = 0.78f;
            pfLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            pfLbl.HorizontalAlignment = HorizontalAlignment.Center;
            prevFace.OnMouseClick += (s, e) =>
            {
                SaveCurrentStepTransientInputs();
                characterDocument.faceIndex = (characterDocument.faceIndex + 9) % 10;
                RebuildCurrentStepUI();
            };

            Button nextFace = DaggerfallUI.AddButton(new Vector2(54, 104), new Vector2(40, 13), pCard);
            nextFace.BackgroundTexture = ironBtnTex;
            TextLabel nfLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), nextFace);
            nfLbl.Text = "NEXT >";
            nfLbl.TextScale = 0.78f;
            nfLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            nfLbl.HorizontalAlignment = HorizontalAlignment.Center;
            nextFace.OnMouseClick += (s, e) =>
            {
                SaveCurrentStepTransientInputs();
                characterDocument.faceIndex = (characterDocument.faceIndex + 1) % 10;
                RebuildCurrentStepUI();
            };
        }

        private string GenerateRandomNameForCurrentRace()
        {
            try
            {
                System.Random rng = new System.Random();
                DFRandom.Seed = (uint)rng.Next();
                Races r = characterDocument.raceTemplate != null ? (Races)characterDocument.raceTemplate.ID : Races.Breton;
                NameHelper.BankTypes bank = MacroHelper.GetNameBank(r);
                string generated = nameHelper.FullName(bank, characterDocument.gender);
                if (!string.IsNullOrEmpty(generated))
                    return generated;
            }
            catch { }
            return "Adventurer";
        }

        private void EnsureFaceCache()
        {
            RaceTemplate rt = characterDocument.raceTemplate ?? orderedRaces[0];
            if (cachedFaceRaceId == rt.ID && cachedFaceGender == characterDocument.gender)
                return;

            cachedFaceRaceId = rt.ID;
            cachedFaceGender = characterDocument.gender;
            string filename = characterDocument.gender == Genders.Male ? rt.PaperDollHeadsMale : rt.PaperDollHeadsFemale;
            for (int i = 0; i < 10; i++)
            {
                try
                {
                    cachedFaceImages[i] = ImageReader.GetImageData(filename, i, 0, true, true);
                }
                catch
                {
                    cachedFaceImages[i] = default(ImageData);
                }
            }
        }

        #endregion

        #region Step 4: Attributes (Classic Roll & Bonus Distribution)

        private void EnsureStatsRolled()
        {
            if (!statsRolled || statsRolledForCareer != characterDocument.career)
                RerollAttributes(false);
        }

        private void RerollAttributes(bool playSound)
        {
            DFCareer career = characterDocument.career ?? classicClasses[0];
            DaggerfallStats rolled = CharacterDocument.GetClassBaseStats(career);

            for (int i = 0; i < DaggerfallStats.Count; i++)
            {
                int baseVal = rolled.GetPermanentStatValue(i);
                int val = Mathf.Min(FormulaHelper.MaxStatValue(), baseVal + UnityEngine.Random.Range(minStatBonusRoll, maxStatBonusRoll + 1));
                rolled.SetPermanentStatValue(i, val);
            }

            rolledBaseStats.Copy(rolled);
            workingStats.Copy(rolled);
            statBonusPool = UnityEngine.Random.Range(minStatBonusPool, maxStatBonusPool + 1);
            statsRolled = true;
            statsRolledForCareer = career;

            if (playSound)
                DaggerfallUI.Instance.PlayOneShot(SoundClips.DiceRoll);
        }

        private void BuildStep4_Attributes()
        {
            AddSectionHeader($"ATTRIBUTES   |   BONUS POOL: {statBonusPool}", new Vector2(8, 5));

            float y = 18f;
            int maxStat = FormulaHelper.MaxStatValue();

            for (int i = 0; i < DaggerfallStats.Count; i++)
            {
                int statIdx = i;
                int baseVal = rolledBaseStats.GetPermanentStatValue(i);
                int curVal = workingStats.GetPermanentStatValue(i);
                bool boosted = curVal > baseVal;

                TextLabel nameLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(8, y + 2), contentPanel);
                nameLbl.Text = $"{StatShortNames[i]}  {StatFullNames[i]}";
                nameLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
                nameLbl.TextScale = 0.80f;

                TextLabel valLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(100, y + 2), contentPanel);
                valLbl.Text = curVal.ToString();
                valLbl.TextColor = boosted ? DarkFantasyPixelArtTheme.TextReadyGreen : DarkFantasyPixelArtTheme.TextGold;
                valLbl.TextScale = 0.85f;

                Button minusBtn = DaggerfallUI.AddButton(new Vector2(124, y), new Vector2(18, 12), contentPanel);
                minusBtn.BackgroundTexture = curVal > baseVal ? crimsonBtnTex : ironBtnTex;
                TextLabel mLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), minusBtn);
                mLbl.Text = "-";
                mLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
                mLbl.HorizontalAlignment = HorizontalAlignment.Center;
                minusBtn.OnMouseClick += (s, e) =>
                {
                    if (workingStats.GetPermanentStatValue(statIdx) > rolledBaseStats.GetPermanentStatValue(statIdx))
                    {
                        workingStats.SetPermanentStatValue(statIdx, workingStats.GetPermanentStatValue(statIdx) - 1);
                        statBonusPool++;
                        RebuildCurrentStepUI();
                    }
                };

                Button plusBtn = DaggerfallUI.AddButton(new Vector2(145, y), new Vector2(18, 12), contentPanel);
                plusBtn.BackgroundTexture = (statBonusPool > 0 && curVal < maxStat) ? emeraldBtnTex : ironBtnTex;
                TextLabel pLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), plusBtn);
                pLbl.Text = "+";
                pLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
                pLbl.HorizontalAlignment = HorizontalAlignment.Center;
                plusBtn.OnMouseClick += (s, e) =>
                {
                    int cur = workingStats.GetPermanentStatValue(statIdx);
                    if (statBonusPool > 0 && cur < maxStat)
                    {
                        workingStats.SetPermanentStatValue(statIdx, cur + 1);
                        statBonusPool--;
                        RebuildCurrentStepUI();
                    }
                };

                y += 14f;
            }

            // Right: Derived Stats Parchment + Reroll / Save / Load Roll
            Panel card = AddParchmentCard(new Vector2(170, 6), new Vector2(120, 82));
            DFCareer career = characterDocument.career ?? classicClasses[0];
            AddParchmentLabel("DERIVED STATS", new Vector2(7, 6), card, 0.85f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Damage Mod:   {FormulaHelper.DamageModifier(workingStats.LiveStrength):+0;-0;0}", new Vector2(7, 18), card, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Max Carry:    {FormulaHelper.MaxEncumbrance(workingStats.LiveStrength)} kg", new Vector2(7, 27), card, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Spell Points: {FormulaHelper.SpellPoints(workingStats.LiveIntelligence, career.SpellPointMultiplierValue)}", new Vector2(7, 36), card, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Magic Resist: {FormulaHelper.MagicResist(workingStats.LiveWillpower)}", new Vector2(7, 45), card, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"To-Hit Mod:   {FormulaHelper.ToHitModifier(workingStats.LiveAgility):+0;-0;0}", new Vector2(7, 54), card, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"HP/Lvl Mod:   {FormulaHelper.HitPointsModifier(workingStats.LiveEndurance):+0;-0;0}", new Vector2(7, 63), card, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Healing Rate: {FormulaHelper.HealingRateModifier(workingStats.LiveEndurance):+0;-0;0}", new Vector2(7, 72), card, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);

            Button rerollBtn = DaggerfallUI.AddButton(new Vector2(170, 92), new Vector2(120, 14), contentPanel);
            rerollBtn.BackgroundTexture = goldBtnTex;
            TextLabel rrLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), rerollBtn);
            rrLbl.Text = "REROLL ATTRIBUTES";
            rrLbl.TextColor = DarkFantasyPixelArtTheme.GoldBright;
            rrLbl.TextScale = 0.80f;
            rrLbl.HorizontalAlignment = HorizontalAlignment.Center;
            rerollBtn.OnMouseClick += (s, e) =>
            {
                RerollAttributes(true);
                RebuildCurrentStepUI();
            };

            Button saveRollBtn = DaggerfallUI.AddButton(new Vector2(170, 110), new Vector2(58, 13), contentPanel);
            saveRollBtn.BackgroundTexture = ironBtnTex;
            TextLabel srLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), saveRollBtn);
            srLbl.Text = "SAVE ROLL";
            srLbl.TextScale = 0.74f;
            srLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            srLbl.HorizontalAlignment = HorizontalAlignment.Center;
            saveRollBtn.OnMouseClick += (s, e) =>
            {
                savedBaseStats.Copy(rolledBaseStats);
                savedWorkingStats.Copy(workingStats);
                savedStatBonusPool = statBonusPool;
                hasSavedStatRoll = true;
                SetStatus("Attribute roll saved.", DarkFantasyPixelArtTheme.TextReadyGreen);
                RebuildCurrentStepUI();
            };

            Button loadRollBtn = DaggerfallUI.AddButton(new Vector2(232, 110), new Vector2(58, 13), contentPanel);
            loadRollBtn.BackgroundTexture = hasSavedStatRoll ? emeraldBtnTex : ironBtnTex;
            TextLabel lrLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), loadRollBtn);
            lrLbl.Text = "LOAD ROLL";
            lrLbl.TextScale = 0.74f;
            lrLbl.TextColor = hasSavedStatRoll ? DarkFantasyPixelArtTheme.TextIvory : DarkFantasyPixelArtTheme.TextMuted;
            lrLbl.HorizontalAlignment = HorizontalAlignment.Center;
            loadRollBtn.OnMouseClick += (s, e) =>
            {
                if (hasSavedStatRoll)
                {
                    rolledBaseStats.Copy(savedBaseStats);
                    workingStats.Copy(savedWorkingStats);
                    statBonusPool = savedStatBonusPool;
                    SetStatus("Saved attribute roll restored.", DarkFantasyPixelArtTheme.TextReadyGreen);
                    RebuildCurrentStepUI();
                }
            };
        }

        #endregion

        #region Step 5: Skills (Primary / Major / Minor)

        private void EnsureSkillsRolled()
        {
            if (!skillsRolled || skillsRolledForCareer != characterDocument.career)
                RerollSkills(false);
        }

        private void RerollSkills(bool playSound)
        {
            DFCareer career = characterDocument.career ?? classicClasses[0];
            rolledBaseSkills.SetDefaults();

            DFCareer.Skills[] primary = GetPrimarySkills(career);
            DFCareer.Skills[] major = GetMajorSkills(career);
            DFCareer.Skills[] minor = GetMinorSkills(career);

            foreach (var sk in primary)
                rolledBaseSkills.SetPermanentSkillValue(sk, (short)(minPrimarySkill + UnityEngine.Random.Range(0, maxSkillBonusRoll + 1)));
            foreach (var sk in major)
                rolledBaseSkills.SetPermanentSkillValue(sk, (short)(minMajorSkill + UnityEngine.Random.Range(0, maxSkillBonusRoll + 1)));
            foreach (var sk in minor)
                rolledBaseSkills.SetPermanentSkillValue(sk, (short)(minMinorSkill + UnityEngine.Random.Range(0, maxSkillBonusRoll + 1)));

            workingSkills.Copy(rolledBaseSkills);
            primarySkillPool = skillBonusPoolPerGroup;
            majorSkillPool = skillBonusPoolPerGroup;
            minorSkillPool = skillBonusPoolPerGroup;
            skillsRolled = true;
            skillsRolledForCareer = career;
            cachedBioSkillBonuses = BiogFile.GetSkillEffects(characterDocument.biographyEffects);

            if (playSound)
                DaggerfallUI.Instance.PlayOneShot(SoundClips.DiceRoll);
        }

        private void BuildStep5_Skills()
        {
            // Group tabs across top
            AddSkillGroupTab(0, $"PRIMARY ({primarySkillPool})", 8, 72);
            AddSkillGroupTab(1, $"MAJOR ({majorSkillPool})", 82, 72);
            AddSkillGroupTab(2, $"MINOR ({minorSkillPool})", 156, 72);

            Button rerollSkBtn = DaggerfallUI.AddButton(new Vector2(232, 5), new Vector2(58, 12), contentPanel);
            rerollSkBtn.BackgroundTexture = goldBtnTex;
            TextLabel rrLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), rerollSkBtn);
            rrLbl.Text = "REROLL";
            rrLbl.TextScale = 0.76f;
            rrLbl.TextColor = DarkFantasyPixelArtTheme.GoldBright;
            rrLbl.HorizontalAlignment = HorizontalAlignment.Center;
            rerollSkBtn.OnMouseClick += (s, e) =>
            {
                RerollSkills(true);
                RebuildCurrentStepUI();
            };

            DFCareer career = characterDocument.career ?? classicClasses[0];
            DFCareer.Skills[] activeList = activeSkillGroupTab == 0
                ? GetPrimarySkills(career)
                : (activeSkillGroupTab == 1 ? GetMajorSkills(career) : GetMinorSkills(career));

            int currentPool = activeSkillGroupTab == 0 ? primarySkillPool : (activeSkillGroupTab == 1 ? majorSkillPool : minorSkillPool);

            ITextProvider tp = DaggerfallUnity.Instance.TextProvider;
            int[] bioBonusArr = cachedBioSkillBonuses != null ? cachedBioSkillBonuses.ToArray() : null;

            float y = 23f;
            for (int i = 0; i < activeList.Length; i++)
            {
                DFCareer.Skills sk = activeList[i];
                short baseVal = rolledBaseSkills.GetPermanentSkillValue(sk);
                short curVal = workingSkills.GetPermanentSkillValue(sk);
                int bioMod = (bioBonusArr != null && (int)sk >= 0 && (int)sk < bioBonusArr.Length) ? bioBonusArr[(int)sk] : 0;
                int displayTotal = curVal + bioMod;
                bool boosted = curVal > baseVal;

                TextLabel skName = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(8, y + 2), contentPanel);
                skName.Text = tp.GetSkillName(sk);
                skName.TextColor = DarkFantasyPixelArtTheme.TextIvory;
                skName.TextScale = 0.80f;

                string bioNote = bioMod != 0 ? $" ({bioMod:+0;-0})" : string.Empty;
                TextLabel skVal = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(100, y + 2), contentPanel);
                skVal.Text = $"{displayTotal}%{bioNote}";
                skVal.TextColor = boosted ? DarkFantasyPixelArtTheme.TextReadyGreen : DarkFantasyPixelArtTheme.TextGold;
                skVal.TextScale = 0.80f;

                Button mBtn = DaggerfallUI.AddButton(new Vector2(142, y), new Vector2(18, 12), contentPanel);
                mBtn.BackgroundTexture = curVal > baseVal ? crimsonBtnTex : ironBtnTex;
                TextLabel mL = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), mBtn);
                mL.Text = "-";
                mL.HorizontalAlignment = HorizontalAlignment.Center;
                mBtn.OnMouseClick += (s, e) => AdjustSkill(sk, -1);

                Button pBtn = DaggerfallUI.AddButton(new Vector2(163, y), new Vector2(18, 12), contentPanel);
                pBtn.BackgroundTexture = (currentPool > 0 && curVal < 95) ? emeraldBtnTex : ironBtnTex;
                TextLabel pL = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), pBtn);
                pL.Text = "+";
                pL.HorizontalAlignment = HorizontalAlignment.Center;
                pBtn.OnMouseClick += (s, e) => AdjustSkill(sk, +1);

                y += 17f;
            }

            // Right parchment pool summary
            Panel card = AddParchmentCard(new Vector2(188, 22), new Vector2(102, 108));
            AddParchmentLabel("SKILL POOLS", new Vector2(7, 7), card, 0.84f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Primary left: {primarySkillPool}", new Vector2(7, 22), card, 0.78f, primarySkillPool == 0 ? DarkFantasyPixelArtTheme.EmeraldShadow : DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Major left:   {majorSkillPool}", new Vector2(7, 34), card, 0.78f, majorSkillPool == 0 ? DarkFantasyPixelArtTheme.EmeraldShadow : DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Minor left:   {minorSkillPool}", new Vector2(7, 46), card, 0.78f, minorSkillPool == 0 ? DarkFantasyPixelArtTheme.EmeraldShadow : DarkFantasyPixelArtTheme.ParchmentInk);

            AddWrappedParchmentText(
                "Distribute all Primary, Major, and Minor bonus points. Biography modifiers are shown in parentheses.",
                new Vector2(7, 64), 88, 40, card, 0.72f);
        }

        private void AddSkillGroupTab(int tabIdx, string text, float x, float w)
        {
            bool active = activeSkillGroupTab == tabIdx;
            Button btn = DaggerfallUI.AddButton(new Vector2(x, 5), new Vector2(w, 12), contentPanel);
            btn.BackgroundTexture = active ? goldBtnTex : ironBtnTex;
            TextLabel lbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), btn);
            lbl.Text = text;
            lbl.TextScale = 0.74f;
            lbl.TextColor = active ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
            lbl.HorizontalAlignment = HorizontalAlignment.Center;
            btn.OnMouseClick += (s, e) =>
            {
                activeSkillGroupTab = tabIdx;
                RebuildCurrentStepUI();
            };
        }

        private void AdjustSkill(DFCareer.Skills skill, int delta)
        {
            short baseVal = rolledBaseSkills.GetPermanentSkillValue(skill);
            short curVal = workingSkills.GetPermanentSkillValue(skill);

            if (delta > 0)
            {
                if (activeSkillGroupTab == 0 && primarySkillPool > 0 && curVal < 95)
                {
                    workingSkills.SetPermanentSkillValue(skill, (short)(curVal + 1));
                    primarySkillPool--;
                }
                else if (activeSkillGroupTab == 1 && majorSkillPool > 0 && curVal < 95)
                {
                    workingSkills.SetPermanentSkillValue(skill, (short)(curVal + 1));
                    majorSkillPool--;
                }
                else if (activeSkillGroupTab == 2 && minorSkillPool > 0 && curVal < 95)
                {
                    workingSkills.SetPermanentSkillValue(skill, (short)(curVal + 1));
                    minorSkillPool--;
                }
            }
            else if (delta < 0 && curVal > baseVal)
            {
                workingSkills.SetPermanentSkillValue(skill, (short)(curVal - 1));
                if (activeSkillGroupTab == 0) primarySkillPool++;
                else if (activeSkillGroupTab == 1) majorSkillPool++;
                else minorSkillPool++;
            }

            RebuildCurrentStepUI();
        }

        #endregion

        #region Step 6: Starting Equipment & Gold Budget Shop

        private void EnsureStarterKitInitialized()
        {
            StartingEquipmentCatalog.RefreshDynamicModItems();

            if (starterKitInitialized)
                return;

            starterKitInitialized = true;
            gearCart.Clear();
            Dictionary<string, int> recommended = StartingEquipmentCatalog.BuildRecommendedStarterKit(characterDocument.career, startingBudget);
            foreach (var kv in recommended)
                gearCart[kv.Key] = kv.Value;
        }

        private int CalculateSpentGold()
        {
            int total = 0;
            foreach (var kv in gearCart)
            {
                StartingEquipmentCatalog.CatalogItem item = StartingEquipmentCatalog.FindById(kv.Key);
                if (item != null && kv.Value > 0)
                    total += item.cost * kv.Value;
            }
            return total;
        }

        private int CalculateRemainingGold()
        {
            return Mathf.Max(0, startingBudget - CalculateSpentGold());
        }

        private void BuildStep6_Equipment()
        {
            int spent = CalculateSpentGold();
            int remaining = CalculateRemainingGold();

            // Category tabs (automatically includes FOOD tab when Climates & Calories or another survival mod is active)
            StartingEquipmentCatalog.RefreshDynamicModItems();
            bool hasFoodMod = StartingEquipmentCatalog.HasModProvisions();
            if (!hasFoodMod && activeGearCategory == StartingEquipmentCatalog.Category.Provisions)
                activeGearCategory = StartingEquipmentCatalog.Category.Supplies;

            if (hasFoodMod)
            {
                AddGearCategoryTab(StartingEquipmentCatalog.Category.Weapons, "WPNS", 8, 34);
                AddGearCategoryTab(StartingEquipmentCatalog.Category.Armor, "ARMOR", 44, 34);
                AddGearCategoryTab(StartingEquipmentCatalog.Category.Clothing, "CLOTH", 80, 34);
                AddGearCategoryTab(StartingEquipmentCatalog.Category.Provisions, "FOOD", 116, 32);
                AddGearCategoryTab(StartingEquipmentCatalog.Category.Supplies, "GEAR", 150, 30);
            }
            else
            {
                AddGearCategoryTab(StartingEquipmentCatalog.Category.Weapons, "WEAPONS", 8, 46);
                AddGearCategoryTab(StartingEquipmentCatalog.Category.Armor, "ARMOR", 56, 38);
                AddGearCategoryTab(StartingEquipmentCatalog.Category.Clothing, "CLOTHES", 96, 44);
                AddGearCategoryTab(StartingEquipmentCatalog.Category.Supplies, "GEAR", 142, 34);
            }

            // Auto Kit & Clear helpers
            Button kitBtn = DaggerfallUI.AddButton(new Vector2(184, 5), new Vector2(54, 12), contentPanel);
            kitBtn.BackgroundTexture = goldBtnTex;
            TextLabel kitLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), kitBtn);
            kitLbl.Text = "AUTO KIT";
            kitLbl.TextScale = 0.72f;
            kitLbl.TextColor = DarkFantasyPixelArtTheme.GoldBright;
            kitLbl.HorizontalAlignment = HorizontalAlignment.Center;
            kitBtn.OnMouseClick += (s, e) =>
            {
                gearCart.Clear();
                foreach (var kv in StartingEquipmentCatalog.BuildRecommendedStarterKit(characterDocument.career, startingBudget))
                    gearCart[kv.Key] = kv.Value;
                gearCartPage = 0;
                SetStatus("Applied recommended class starter kit.", DarkFantasyPixelArtTheme.TextReadyGreen);
                RebuildCurrentStepUI();
            };

            Button clrBtn = DaggerfallUI.AddButton(new Vector2(242, 5), new Vector2(48, 12), contentPanel);
            clrBtn.BackgroundTexture = crimsonBtnTex;
            TextLabel clrLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), clrBtn);
            clrLbl.Text = "CLEAR";
            clrLbl.TextScale = 0.72f;
            clrLbl.TextColor = DarkFantasyPixelArtTheme.TextIvory;
            clrLbl.HorizontalAlignment = HorizontalAlignment.Center;
            clrBtn.OnMouseClick += (s, e) =>
            {
                gearCart.Clear();
                gearCartPage = 0;
                RebuildCurrentStepUI();
            };

            // Left: Outfitter Catalog (paginated, 6 rows per page)
            List<StartingEquipmentCatalog.CatalogItem> catItems = StartingEquipmentCatalog.GetByCategory(activeGearCategory);
            int rowsPerPage = 6;
            int totalCatPages = Mathf.Max(1, (catItems.Count + rowsPerPage - 1) / rowsPerPage);
            gearCatalogPage = Mathf.Clamp(gearCatalogPage, 0, totalCatPages - 1);

            Panel catalogPanel = new Panel();
            catalogPanel.Position = new Vector2(8, 20);
            catalogPanel.Size = new Vector2(168, 110);
            catalogPanel.BackgroundColor = new Color32(10, 9, 13, 238);
            catalogPanel.Outline.Enabled = true;
            catalogPanel.Outline.Color = DarkFantasyPixelArtTheme.BronzeOuter;
            contentPanel.Components.Add(catalogPanel);

            int startIdx = gearCatalogPage * rowsPerPage;
            int endIdx = Mathf.Min(catItems.Count, startIdx + rowsPerPage);
            float ry = 4f;
            for (int i = startIdx; i < endIdx; i++)
            {
                StartingEquipmentCatalog.CatalogItem item = catItems[i];
                bool forbidden = StartingEquipmentCatalog.IsProhibitedByClass(characterDocument.career, item);
                bool canAfford = !forbidden && remaining >= item.cost;

                TextLabel nameLbl = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, new Vector2(4, ry + 2), item.displayName, catalogPanel);
                nameLbl.TextColor = forbidden ? DarkFantasyPixelArtTheme.TextErrorRed : DarkFantasyPixelArtTheme.TextIvory;
                nameLbl.TextScale = 0.76f;

                TextLabel costLbl = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, new Vector2(108, ry + 2),
                    forbidden ? "NO" : $"{item.cost}g", catalogPanel);
                costLbl.TextColor = forbidden
                    ? DarkFantasyPixelArtTheme.TextErrorRed
                    : (canAfford ? DarkFantasyPixelArtTheme.TextGold : DarkFantasyPixelArtTheme.TextMuted);
                costLbl.TextScale = 0.76f;

                Button buyBtn = DaggerfallUI.AddButton(new Vector2(132, ry), new Vector2(32, 13), catalogPanel);
                buyBtn.BackgroundTexture = canAfford ? emeraldBtnTex : ironBtnTex;
                TextLabel buyLbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 3), buyBtn);
                buyLbl.Text = "+BUY";
                buyLbl.TextScale = 0.72f;
                buyLbl.TextColor = canAfford ? DarkFantasyPixelArtTheme.TextIvory : DarkFantasyPixelArtTheme.TextMuted;
                buyLbl.HorizontalAlignment = HorizontalAlignment.Center;

                buyBtn.OnMouseClick += (s, e) =>
                {
                    if (forbidden)
                    {
                        SetStatus($"{item.displayName} is prohibited for your class.", DarkFantasyPixelArtTheme.TextErrorRed);
                        return;
                    }
                    if (CalculateRemainingGold() < item.cost)
                    {
                        SetStatus($"Not enough gold for {item.displayName} ({item.cost} GP).", DarkFantasyPixelArtTheme.TextWarnAmber);
                        return;
                    }
                    if (gearCart.ContainsKey(item.id)) gearCart[item.id]++;
                    else gearCart[item.id] = 1;
                    DaggerfallUI.Instance.PlayOneShot(SoundClips.ButtonClick);
                    SetStatus($"Added {item.displayName} (-{item.cost} GP).", DarkFantasyPixelArtTheme.TextReadyGreen);
                    RebuildCurrentStepUI();
                };

                ry += 15.5f;
            }

            // Catalog pagination footer
            if (totalCatPages > 1)
            {
                Button pPrev = DaggerfallUI.AddButton(new Vector2(4, 97), new Vector2(38, 10), catalogPanel);
                pPrev.BackgroundTexture = ironBtnTex;
                TextLabel pl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 1), pPrev);
                pl.Text = "< PREV";
                pl.TextScale = 0.68f;
                pl.HorizontalAlignment = HorizontalAlignment.Center;
                pPrev.OnMouseClick += (s, e) => { gearCatalogPage = (gearCatalogPage + totalCatPages - 1) % totalCatPages; RebuildCurrentStepUI(); };

                TextLabel pgLbl = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, new Vector2(66, 98), $"Page {gearCatalogPage + 1}/{totalCatPages}", catalogPanel);
                pgLbl.TextColor = DarkFantasyPixelArtTheme.TextMuted;
                pgLbl.TextScale = 0.72f;

                Button pNext = DaggerfallUI.AddButton(new Vector2(126, 97), new Vector2(38, 10), catalogPanel);
                pNext.BackgroundTexture = ironBtnTex;
                TextLabel nl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 1), pNext);
                nl.Text = "NEXT >";
                nl.TextScale = 0.68f;
                nl.HorizontalAlignment = HorizontalAlignment.Center;
                pNext.OnMouseClick += (s, e) => { gearCatalogPage = (gearCatalogPage + 1) % totalCatPages; RebuildCurrentStepUI(); };
            }

            // Right: Parchment Loadout & Gold Purse
            Panel cartCard = AddParchmentCard(new Vector2(180, 20), new Vector2(110, 110));
            AddParchmentLabel($"GOLD LEFT: {remaining} / {startingBudget} GP", new Vector2(6, 6), cartCard, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"Spent: {spent} GP (+Free Spellbook)", new Vector2(6, 15), cartCard, 0.68f, DarkFantasyPixelArtTheme.ParchmentBorder);

            List<KeyValuePair<string, int>> cartEntries = gearCart.Where(kv => kv.Value > 0).ToList();
            int cartPerPage = 5;
            int totalCartPages = Mathf.Max(1, (cartEntries.Count + cartPerPage - 1) / cartPerPage);
            gearCartPage = Mathf.Clamp(gearCartPage, 0, totalCartPages - 1);

            if (cartEntries.Count == 0)
            {
                AddParchmentLabel("No gear selected.", new Vector2(6, 34), cartCard, 0.76f, DarkFantasyPixelArtTheme.ParchmentBorder);
                AddParchmentLabel($"Start with {startingBudget} GP.", new Vector2(6, 45), cartCard, 0.74f, DarkFantasyPixelArtTheme.ParchmentBorder);
            }
            else
            {
                int cStart = gearCartPage * cartPerPage;
                int cEnd = Mathf.Min(cartEntries.Count, cStart + cartPerPage);
                float cy = 26f;
                for (int i = cStart; i < cEnd; i++)
                {
                    string itemId = cartEntries[i].Key;
                    int qty = cartEntries[i].Value;
                    StartingEquipmentCatalog.CatalogItem ci = StartingEquipmentCatalog.FindById(itemId);
                    if (ci == null) continue;

                    string qtyStr = ci.bundleQuantity > 1 ? $"x{qty * ci.bundleQuantity}" : (qty > 1 ? $"x{qty}" : "");
                    string line = TruncateText($"{ci.displayName} {qtyStr}", 16);
                    AddParchmentLabel(line, new Vector2(6, cy + 2), cartCard, 0.70f, DarkFantasyPixelArtTheme.ParchmentInk);

                    Button rmBtn = DaggerfallUI.AddButton(new Vector2(88, cy), new Vector2(16, 12), cartCard);
                    rmBtn.BackgroundTexture = crimsonBtnTex;
                    TextLabel rmL = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), rmBtn);
                    rmL.Text = "-";
                    rmL.TextScale = 0.76f;
                    rmL.HorizontalAlignment = HorizontalAlignment.Center;
                    rmBtn.OnMouseClick += (s, e) =>
                    {
                        if (gearCart.TryGetValue(itemId, out int cur) && cur > 1)
                            gearCart[itemId] = cur - 1;
                        else
                            gearCart.Remove(itemId);
                        RebuildCurrentStepUI();
                    };

                    cy += 14f;
                }

                if (totalCartPages > 1)
                {
                    Button cpPrev = DaggerfallUI.AddButton(new Vector2(6, 97), new Vector2(26, 9), cartCard);
                    cpPrev.BackgroundTexture = ironBtnTex;
                    TextLabel cpl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 1), cpPrev);
                    cpl.Text = "<";
                    cpl.TextScale = 0.70f;
                    cpl.HorizontalAlignment = HorizontalAlignment.Center;
                    cpPrev.OnMouseClick += (s, e) => { gearCartPage = (gearCartPage + totalCartPages - 1) % totalCartPages; RebuildCurrentStepUI(); };

                    AddParchmentLabel($"{gearCartPage + 1}/{totalCartPages}", new Vector2(44, 98), cartCard, 0.70f, DarkFantasyPixelArtTheme.ParchmentInk);

                    Button cpNext = DaggerfallUI.AddButton(new Vector2(78, 97), new Vector2(26, 9), cartCard);
                    cpNext.BackgroundTexture = ironBtnTex;
                    TextLabel cnl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 1), cpNext);
                    cnl.Text = ">";
                    cnl.TextScale = 0.70f;
                    cnl.HorizontalAlignment = HorizontalAlignment.Center;
                    cpNext.OnMouseClick += (s, e) => { gearCartPage = (gearCartPage + 1) % totalCartPages; RebuildCurrentStepUI(); };
                }
            }
        }

        private void AddGearCategoryTab(StartingEquipmentCatalog.Category cat, string label, float x, float w)
        {
            bool active = activeGearCategory == cat;
            Button btn = DaggerfallUI.AddButton(new Vector2(x, 5), new Vector2(w, 12), contentPanel);
            btn.BackgroundTexture = active ? goldBtnTex : ironBtnTex;
            TextLabel lbl = DaggerfallUI.AddDefaultShadowedTextLabel(new Vector2(0, 2), btn);
            lbl.Text = label;
            lbl.TextScale = 0.70f;
            lbl.TextColor = active ? DarkFantasyPixelArtTheme.GoldBright : DarkFantasyPixelArtTheme.TextIvory;
            lbl.HorizontalAlignment = HorizontalAlignment.Center;
            btn.OnMouseClick += (s, e) =>
            {
                activeGearCategory = cat;
                gearCatalogPage = 0;
                RebuildCurrentStepUI();
            };
        }

        private void BakeStartingEquipmentToDocument()
        {
            characterDocument.useCustomStartingGear = true;
            characterDocument.startingGold = CalculateRemainingGold();
            characterDocument.startingGearItems = new List<StartingGearEntry>();

            foreach (var kv in gearCart)
            {
                if (kv.Value <= 0) continue;
                StartingEquipmentCatalog.CatalogItem ci = StartingEquipmentCatalog.FindById(kv.Key);
                if (ci != null)
                    characterDocument.startingGearItems.Add(StartingEquipmentCatalog.ToEntry(ci, kv.Value));
            }
        }

        #endregion

        #region Step 7: Final Summary & Confirm

        private void BuildStep7_Summary()
        {
            BakeStartingEquipmentToDocument();

            // Left parchment: Identity + Stats
            Panel leftCard = AddParchmentCard(new Vector2(8, 6), new Vector2(138, 124));
            EnsureFaceCache();

            Panel faceThumb = new Panel();
            faceThumb.Position = new Vector2(6, 7);
            faceThumb.Size = new Vector2(32, 32);
            faceThumb.BackgroundColor = new Color32(20, 16, 12, 255);
            faceThumb.Outline.Enabled = true;
            faceThumb.Outline.Color = DarkFantasyPixelArtTheme.ParchmentBorder;
            leftCard.Components.Add(faceThumb);

            if (cachedFaceImages[characterDocument.faceIndex].texture != null)
            {
                Panel fImg = new Panel();
                fImg.HorizontalAlignment = HorizontalAlignment.Center;
                fImg.VerticalAlignment = VerticalAlignment.Middle;
                fImg.Size = new Vector2(28, 28);
                fImg.BackgroundTexture = cachedFaceImages[characterDocument.faceIndex].texture;
                fImg.BackgroundTextureLayout = BackgroundLayout.ScaleToFit;
                faceThumb.Components.Add(fImg);
            }

            AddParchmentLabel(TruncateText(characterDocument.name, 16).ToUpper(), new Vector2(42, 8), leftCard, 0.85f, DarkFantasyPixelArtTheme.ParchmentInk);
            AddParchmentLabel($"{characterDocument.raceTemplate?.Name} ({characterDocument.gender})", new Vector2(42, 18), leftCard, 0.72f, DarkFantasyPixelArtTheme.ParchmentBorder);
            AddParchmentLabel($"{characterDocument.career?.Name}", new Vector2(42, 27), leftCard, 0.74f, DarkFantasyPixelArtTheme.ParchmentInk);

            // Two-column attributes summary
            AddParchmentLabel("ATTRIBUTES:", new Vector2(7, 44), leftCard, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            for (int i = 0; i < 4; i++)
            {
                int vL = characterDocument.workingStats.GetPermanentStatValue(i);
                int vR = characterDocument.workingStats.GetPermanentStatValue(i + 4);
                AddParchmentLabel($"{StatShortNames[i]}: {vL}", new Vector2(8, 54 + i * 10), leftCard, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
                AddParchmentLabel($"{StatShortNames[i + 4]}: {vR}", new Vector2(70, 54 + i * 10), leftCard, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            }

            AddParchmentLabel($"Reflexes: {characterDocument.reflexes}", new Vector2(7, 98), leftCard, 0.74f, DarkFantasyPixelArtTheme.ParchmentBorder);
            AddParchmentLabel($"Starting Gold: {characterDocument.startingGold} GP", new Vector2(7, 109), leftCard, 0.80f, DarkFantasyPixelArtTheme.ParchmentInk);

            // Right parchment: Top Skills + Starting Equipment + Mode Banner
            Panel rightCard = AddParchmentCard(new Vector2(150, 6), new Vector2(140, 124));
            ITextProvider tp = DaggerfallUnity.Instance.TextProvider;
            DFCareer career = characterDocument.career ?? classicClasses[0];

            AddParchmentLabel("PRIMARY SKILLS:", new Vector2(7, 7), rightCard, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            DFCareer.Skills[] prim = GetPrimarySkills(career);
            for (int i = 0; i < prim.Length; i++)
            {
                short val = characterDocument.workingSkills.GetPermanentSkillValue(prim[i]);
                AddParchmentLabel($"- {tp.GetSkillName(prim[i])}: {val}%", new Vector2(7, 16 + i * 9), rightCard, 0.72f, DarkFantasyPixelArtTheme.ParchmentInk);
            }

            AddParchmentLabel("STARTING EQUIPMENT:", new Vector2(7, 46), rightCard, 0.76f, DarkFantasyPixelArtTheme.ParchmentInk);
            int maxShow = 5;
            float gy = 55f;
            int shown = 0;
            foreach (StartingGearEntry entry in characterDocument.startingGearItems)
            {
                if (shown >= maxShow)
                {
                    AddParchmentLabel($"+ {characterDocument.startingGearItems.Count - maxShow} more item(s)...", new Vector2(7, gy), rightCard, 0.70f, DarkFantasyPixelArtTheme.ParchmentBorder);
                    break;
                }
                string qStr = entry.quantity > 1 ? $" x{entry.quantity}" : string.Empty;
                AddParchmentLabel($"- {TruncateText(entry.displayName + qStr, 22)}", new Vector2(7, gy), rightCard, 0.70f, DarkFantasyPixelArtTheme.ParchmentInk);
                gy += 9f;
                shown++;
            }
            if (characterDocument.startingGearItems.Count == 0)
                AddParchmentLabel("- Spellbook only", new Vector2(7, 55), rightCard, 0.72f, DarkFantasyPixelArtTheme.ParchmentBorder);

            string modeFooter = isForMultiplayerLobby
                ? "Returns to Lobby so you can mark READY for the DM."
                : "Launches your new adventure immediately.";
            AddWrappedParchmentText(modeFooter, new Vector2(7, 102), 126, 20, rightCard, 0.68f);
        }

        #endregion

        #region Finalize Creation (Guaranteed MP Return-to-Lobby vs SP Launch)

        private void FinalizeCharacterCreation()
        {
            // Ensure all stats, skills, bio, and gear are synced onto characterDocument
            if (!bioCompleted)
                AutoGenerateBiography();
            EnsureStatsRolled();
            EnsureSkillsRolled();

            characterDocument.startingStats.Copy(rolledBaseStats);
            characterDocument.workingStats.Copy(workingStats);
            characterDocument.startingSkills.Copy(rolledBaseSkills);
            characterDocument.workingSkills.Copy(workingSkills);
            characterDocument.name = string.IsNullOrWhiteSpace(enteredName) ? "Adventurer" : enteredName;
            BakeStartingEquipmentToDocument();

            if (startGameBehaviour != null)
                startGameBehaviour.CharacterDocument = characterDocument;

            // MULTIPLAYER LOBBY PATH: NEVER start the 3D game directly!
            // Always register the character with DFUNetworkManager and return cleanly to the Lobby.
            if (isForMultiplayerLobby || (DFUNetworkManager.Instance != null && DFUNetworkManager.Instance.isCreatingCharacterForLobby))
            {
                if (DFUNetworkManager.Instance != null)
                {
                    var netMgr = DFUNetworkManager.Instance;
                    netMgr.isCreatingCharacterForLobby = false;
                    netMgr.pendingLobbyCharacterDocument = characterDocument;
                    netMgr.localLobbySelectionMode = 1; // New Character
                    netMgr.localLobbySaveKey = -1;
                    netMgr.localLobbyCharacterName = characterDocument.name;
                    netMgr.localLobbyRaceName = characterDocument.raceTemplate != null ? characterDocument.raceTemplate.Name : "Breton";
                    netMgr.localLobbyClassName = characterDocument.career != null ? characterDocument.career.Name : "Warrior";
                    netMgr.localLobbyLevel = 1;
                    netMgr.localLobbyIsReady = false; // Player explicitly clicks READY in the Lobby to sync with Host/DM
                    netMgr.SendLocalLobbyUpdate();
                }

                onCharacterConfirmedCallback?.Invoke(characterDocument);
                CloseWindow();
                return;
            }

            // SINGLE-PLAYER PATH: Launch new game normally
            onCharacterConfirmedCallback?.Invoke(characterDocument);

            if (DaggerfallUI.Instance != null && DaggerfallUI.Instance.enableVideos)
            {
                DaggerfallVidPlayerWindow cinematic1 = (DaggerfallVidPlayerWindow)UIWindowFactory.GetInstanceWithArgs(UIWindowType.VidPlayer, new object[] { uiManager, newGameCinematic1 });
                DaggerfallVidPlayerWindow cinematic2 = (DaggerfallVidPlayerWindow)UIWindowFactory.GetInstanceWithArgs(UIWindowType.VidPlayer, new object[] { uiManager, newGameCinematic2 });
                DaggerfallVidPlayerWindow cinematic3 = (DaggerfallVidPlayerWindow)UIWindowFactory.GetInstanceWithArgs(UIWindowType.VidPlayer, new object[] { uiManager, newGameCinematic3 });
                cinematic3.OnVideoFinished += TriggerSinglePlayerGame;
                uiManager.PushWindow(cinematic3);
                uiManager.PushWindow(cinematic2);
                uiManager.PushWindow(cinematic1);
            }
            else
            {
                TriggerSinglePlayerGame();
            }
        }

        private void TriggerSinglePlayerGame()
        {
            if (startGameBehaviour != null)
            {
                startGameBehaviour.useCustomStartLocation = false;
                startGameBehaviour.CharacterDocument = characterDocument;
                startGameBehaviour.StartMethod = StartGameBehaviour.StartMethods.NewCharacter;
            }
        }

        #endregion

        #region UI & Text Helpers

        private void AddSectionHeader(string text, Vector2 pos)
        {
            TextLabel lbl = DaggerfallUI.AddDefaultShadowedTextLabel(pos, contentPanel);
            lbl.Text = text;
            lbl.TextColor = DarkFantasyPixelArtTheme.TextGold;
            lbl.TextScale = 0.85f;
        }

        private void AddFormSubLabel(string text, Vector2 pos)
        {
            TextLabel lbl = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, pos, text, contentPanel);
            lbl.TextColor = DarkFantasyPixelArtTheme.TextGold;
            lbl.TextScale = 0.78f;
        }

        private Panel AddParchmentCard(Vector2 pos, Vector2 size)
        {
            Panel p = new Panel();
            p.Position = pos;
            p.Size = size;
            p.BackgroundTexture = parchmentTex;
            p.BackgroundTextureLayout = BackgroundLayout.StretchToFill;
            contentPanel.Components.Add(p);
            return p;
        }

        private TextLabel AddParchmentLabel(string text, Vector2 pos, Panel parent, float scale, Color color, HorizontalAlignment align = HorizontalAlignment.None)
        {
            TextLabel lbl = DaggerfallUI.AddTextLabel(DaggerfallUI.DefaultFont, pos, text, parent);
            lbl.TextColor = color;
            lbl.ShadowPosition = Vector2.zero;
            lbl.TextScale = scale;
            if (align != HorizontalAlignment.None)
                lbl.HorizontalAlignment = align;
            return lbl;
        }

        private void AddWrappedParchmentText(string text, Vector2 pos, float maxWidth, float maxHeight, Panel parent, float scale)
        {
            if (string.IsNullOrEmpty(text))
                return;

            int approxCharsPerLine = Mathf.Max(14, Mathf.FloorToInt(maxWidth / (4.8f * scale)));
            float lineHeight = Mathf.Max(7f, 9.5f * scale);
            int maxLines = Mathf.Max(1, Mathf.FloorToInt(maxHeight / lineHeight));

            List<string> lines = WrapLines(text, approxCharsPerLine, maxLines);
            for (int i = 0; i < lines.Count; i++)
            {
                AddParchmentLabel(lines[i], new Vector2(pos.x, pos.y + i * lineHeight), parent, scale, DarkFantasyPixelArtTheme.ParchmentInk);
            }
        }

        private static List<string> WrapLines(string text, int maxCharsPerLine, int maxLines)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrEmpty(text)) return result;

            string[] words = text.Replace("\r", " ").Replace("\n", " ").Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            StringBuilder current = new StringBuilder();
            foreach (string w in words)
            {
                if (current.Length == 0)
                {
                    current.Append(w);
                }
                else if (current.Length + 1 + w.Length <= maxCharsPerLine)
                {
                    current.Append(' ').Append(w);
                }
                else
                {
                    result.Add(current.ToString());
                    if (result.Count >= maxLines)
                    {
                        if (result[result.Count - 1].Length > 3)
                            result[result.Count - 1] = result[result.Count - 1].Substring(0, Math.Min(result[result.Count - 1].Length, maxCharsPerLine - 3)) + "...";
                        return result;
                    }
                    current.Length = 0;
                    current.Append(w);
                }
            }
            if (current.Length > 0 && result.Count < maxLines)
                result.Add(current.ToString());
            return result;
        }

        private static string TruncateText(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (text.Length <= maxChars) return text;
            return text.Substring(0, Math.Max(1, maxChars - 2)) + "..";
        }

        private static string ExtractPlainTextFromRSCTokens(int textId)
        {
            try
            {
                TextFile.Token[] tokens = DaggerfallUnity.Instance.TextProvider.GetRSCTokens(textId);
                if (tokens == null || tokens.Length == 0)
                    return string.Empty;
                StringBuilder sb = new StringBuilder();
                foreach (var t in tokens)
                {
                    if (!string.IsNullOrWhiteSpace(t.text))
                    {
                        if (sb.Length > 0) sb.Append(" ");
                        sb.Append(t.text.Trim());
                    }
                }
                return sb.ToString();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string GetProvinceNameForRace(Races race)
        {
            switch (race)
            {
                case Races.Breton: return "High Rock";
                case Races.Redguard: return "Hammerfell";
                case Races.Nord: return "Skyrim";
                case Races.DarkElf: return "Morrowind";
                case Races.HighElf: return "Summerset Isle";
                case Races.WoodElf: return "Valenwood";
                case Races.Khajiit: return "Elsweyr";
                case Races.Argonian: return "Black Marsh";
                default: return "Tamriel";
            }
        }

        private static DFCareer.Skills[] GetPrimarySkills(DFCareer c)
        {
            return new[] { c.PrimarySkill1, c.PrimarySkill2, c.PrimarySkill3 };
        }

        private static DFCareer.Skills[] GetMajorSkills(DFCareer c)
        {
            return new[] { c.MajorSkill1, c.MajorSkill2, c.MajorSkill3 };
        }

        private static DFCareer.Skills[] GetMinorSkills(DFCareer c)
        {
            return new[] { c.MinorSkill1, c.MinorSkill2, c.MinorSkill3, c.MinorSkill4, c.MinorSkill5, c.MinorSkill6 };
        }

        #endregion
    }
}
