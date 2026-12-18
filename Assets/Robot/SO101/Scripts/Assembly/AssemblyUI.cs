using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Event-driven UI Toolkit shell & HUD controller for Robot Workshop.
// Owns Title Screen, Cozy HUD (Status Bar, Dynamic Crosshair, Collapsible Blueprint Drawer,
// Collapsible Joint Test Bench, Toasts), Robot Catalog Modal, Pause Menu, Settings Modal,
// and 0.3s palette fade transitions via GameStateManager.
public class AssemblyUI : MonoBehaviour
{
    public AssemblyController controller;
    public AssemblyStation station;
    public GameStateManager gameState;
    public FirstPersonController player;
    public PartInteractor interactor;
    public UIDocument uiDocument;
    public Material highlightMaterial;

    // Order matches the generated joint controls and AssemblyTestRunner checks.
    public static readonly string[] JointNames =
    {
        "shoulder_pan", "shoulder_lift", "elbow_flex", "wrist_flex", "wrist_roll", "gripper"
    };

    // Placeholder audio hook so Milestone 3 audio mixer can subscribe to UI clicks/opens/toasts.
    public event Action<string> UiSoundTriggered;

    public VisualElement Root { get { return root; } }
    public WorkshopSettings Settings { get { return settings; } }
    public bool BlueprintExpanded { get { return blueprintExpanded; } }
    public bool GuideOpen { get { return gameState != null && gameState.ActiveModal == WorkshopModal.Guide; } }
    public AssemblyGuideBookView GuideView { get { return guideView; } }
    public int JointControlCount { get { return jointSliders.Count; } }

    readonly WorkshopSettings settings = new WorkshopSettings();
    IInputBackend input;

    VisualElement root;

    // Top-level screens & modals
    VisualElement titleScreen;
    VisualElement hudLayer;
    VisualElement catalogModal;
    VisualElement pauseModal;
    VisualElement settingsModal;
    VisualElement aboutModal;
    VisualElement guideModal;
    VisualElement fadeOverlay;

    // Title screen
    Button btnTitlePlay;
    Button btnTitleContinue;
    Button btnTitleSettings;
    Button btnTitleAbout;
    Button btnAboutClose;
    Button btnTitleQuit;

    // HUD status bar
    Label hudClock;
    VisualElement hudEnergyFill;
    Label hudEnergyPct;

    // HUD top-right & compact step card
    Button chipBlueprint;
    Button chipGuide;
    Button chipPause;
    VisualElement stepMiniCard;
    Label miniRobotName;
    Label miniProgressCount;
    Label miniNextStep;
    Label miniHintLabel;
    VisualElement miniProgressFill;
    Button btnExpandBlueprint;

    // Collapsible Blueprint Drawer
    VisualElement blueprintDrawer;
    Label drawerRobotTitle;
    Label drawerProgressCount;
    VisualElement drawerProgressFill;
    Button btnCloseDrawer;
    ScrollView blueprintStepList;
    Button btnHint;
    Button btnUndo;
    Button btnReset;
    Toggle tglAssist;
    Toggle tglGuided;

    // Collapsible Joint Test Bench
    VisualElement jointDrawer;
    VisualElement jointBody;
    Button btnToggleJoints;
    Label lblCompleteStatus;
    VisualElement jointSlidersContainer;
    Button btnZeroPose;
    readonly List<Slider> jointSliders = new List<Slider>();
    readonly List<Label> jointValueLabels = new List<Label>();

    // Crosshair, context prompt & toast
    VisualElement crosshairDot;
    Label partTooltip;
    VisualElement contextPrompt;
    Label contextPromptKey;
    Label contextPromptText;
    VisualElement toastPill;
    Label toastText;

    // Catalog Modal
    Label catalogTitle;
    VisualElement catalogList;
    Button btnCatalogClear;
    Button btnCatalogClose;

    // Pause Modal
    Button btnPauseResume;
    Button btnPauseSettings;
    Button btnPauseRestart;
    Button btnPauseTitle;
    Button btnPauseQuit;

    // Settings Modal
    Slider sldSensitivity;
    Label lblSensVal;
    Toggle tglInvertY;
    Slider sldMusic;
    Label lblMusicVal;
    Slider sldSfx;
    Label lblSfxVal;
    Toggle tglFullscreen;
    Toggle tglHdGraphics;
    Toggle tglSettingsAssist;
    Toggle tglSettingsGuided;
    Button btnSettingsDefaults;
    Button btnSettingsBack;
    bool lastKnownFullscreen;

    // Dynamic step rows
    struct StepRowWidgets
    {
        public string partId;
        public VisualElement row;
        public VisualElement badge;
        public Label badgeNum;
        public VisualElement badgeCheck;
        public Label label;
    }
    readonly List<StepRowWidgets> stepRows = new List<StepRowWidgets>();
    string builtStepsKey;

    // Guide Book modal ([G]); returns to the catalog when it was opened from there.
    AssemblyGuideBookView guideView;
    bool guideReturnToCatalog;

    bool wired;
    bool blueprintExpanded;
    bool jointsCollapsed;
    bool announcedComplete;
    string stationPrompt;
    AssemblyPart hoveredPart;
    float toastTimer;

    void Awake()
    {
        input = new DefaultInputBackend();
        if (uiDocument == null) uiDocument = GetComponent<UIDocument>();
        if (gameState == null) gameState = GetComponent<GameStateManager>();
        if (gameState == null) gameState = FindAnyObjectByType<GameStateManager>();
        if (player == null) player = FindAnyObjectByType<FirstPersonController>();
        if (interactor == null) interactor = FindAnyObjectByType<PartInteractor>();
    }

    void OnEnable()
    {
        if (!Application.isPlaying) return;
        BindVisualTree();
    }

    void Start()
    {
        if (!Application.isPlaying) return;

        if (controller == null)
        {
            Debug.LogError("[SO101] AssemblyUI has no controller.", this);
            enabled = false;
            return;
        }

        BindVisualTree();

        settings.Changed += ApplySettingsToGameplay;
        settings.Load();

        controller.StateChanged += OnAssemblyStateChanged;
        controller.MessageShown += OnAssemblyMessage;

        if (gameState != null)
        {
            gameState.StateChanged += OnGameStateChanged;
            gameState.FadeChanged += OnFadeChanged;
        }

        if (interactor != null)
        {
            interactor.HoverChanged += OnHoverChanged;
        }

        BuildCatalogCards();
        BuildJointSliders();
        SetWorkshopStatus("2:30 PM", 1f);
        RefreshAll();
    }

    void OnDestroy()
    {
        settings.Changed -= ApplySettingsToGameplay;
        if (controller != null)
        {
            controller.StateChanged -= OnAssemblyStateChanged;
            controller.MessageShown -= OnAssemblyMessage;
        }
        if (gameState != null)
        {
            gameState.StateChanged -= OnGameStateChanged;
            gameState.FadeChanged -= OnFadeChanged;
        }
        if (interactor != null)
        {
            interactor.HoverChanged -= OnHoverChanged;
        }
    }

    void Update()
    {
        if (!Application.isPlaying || root == null) return;

        float unscaledDt = Time.unscaledDeltaTime;

        // Toast auto-dismiss timer (runs on unscaled time).
        if (toastTimer > 0f)
        {
            toastTimer -= unscaledDt;
            if (toastTimer <= 0f) HideToast();
        }

        if (input == null || !input.Available || gameState == null) return;

        // Sync Fullscreen toggle if browser or OS exited fullscreen externally (e.g. browser Esc).
        if (Screen.fullScreen != lastKnownFullscreen)
        {
            lastKnownFullscreen = Screen.fullScreen;
            if (tglFullscreen != null) tglFullscreen.SetValueWithoutNotify(lastKnownFullscreen);
        }

        if (input.FullscreenPressed)
        {
            SetFullscreenMode(!Screen.fullScreen);
        }

        // Title quick-start with Enter / Space when no modal is covering Title.
        if (gameState.State == WorkshopGameState.Title && gameState.ActiveModal == WorkshopModal.None)
        {
            if (input.SubmitPressed)
            {
                PlayUiSound("open");
                gameState.StartWorkshop();
            }
            return;
        }

        // Guide Book open: G / Escape close it, arrow keys turn pages.
        if (gameState.ActiveModal == WorkshopModal.Guide)
        {
            if (input.PausePressed || input.GuidePressed) CloseGuide();
            else if (input.PagePrevPressed) guideView?.Prev();
            else if (input.PageNextPressed) guideView?.Next();
            return;
        }

        // G in the robot catalog opens the guide of the first kit, so it can be read before building.
        if (gameState.ActiveModal == WorkshopModal.Catalog && input.GuidePressed)
        {
            OpenGuide(true);
            return;
        }

        // The track editor and the line follower run handle their own keys, Escape included.
        if (gameState.ActiveModal == WorkshopModal.TrackEditor || gameState.ActiveModal == WorkshopModal.LineFollowerRun ||
            gameState.LastModalCloseFrame == Time.frameCount)
            return;

        // Escape cleanly pops modals, closes unlocked drawer cursor, or toggles Pause.
        if (input.PausePressed)
        {
            if (gameState.State == WorkshopGameState.Playing && gameState.ActiveModal == WorkshopModal.None && blueprintExpanded)
            {
                SetBlueprintExpanded(false);
            }
            else
            {
                PlayUiSound("close");
                gameState.HandleEscapePressed();
            }
            return;
        }

        // Playing shortcuts: B / Tab toggle Blueprint Drawer (or cursor for Joint Bench), H highlights next part.
        if (gameState.State == WorkshopGameState.Playing && gameState.ActiveModal == WorkshopModal.None)
        {
            if (input.GuidePressed)
            {
                OpenGuide(false);
                return;
            }

            if (input.BlueprintPressed && controller != null && controller.Active)
            {
                SetBlueprintExpanded(!blueprintExpanded);
                return;
            }

            if (input.ToggleCursorPressed)
            {
                if (controller != null && controller.Active && (!controller.IsComplete || !controller.HasJoints))
                {
                    SetBlueprintExpanded(!blueprintExpanded);
                }
                else
                {
                    gameState.SetCursorUnlockedInPlay(!gameState.CursorUnlockedInPlay);
                }
                return;
            }

            if (input.HintPressed && controller != null && controller.Active && !controller.IsComplete)
            {
                OnHintClicked();
            }
        }
    }

    #region Visual Tree Binding

    void BindVisualTree()
    {
        if (wired || uiDocument == null) return;
        root = uiDocument.rootVisualElement;
        if (root == null) return;

        // Screens & Modals
        titleScreen = root.Q<VisualElement>("title-screen");
        hudLayer = root.Q<VisualElement>("hud-layer");
        catalogModal = root.Q<VisualElement>("catalog-modal");
        pauseModal = root.Q<VisualElement>("pause-modal");
        settingsModal = root.Q<VisualElement>("settings-modal");
        aboutModal = root.Q<VisualElement>("about-modal");
        guideModal = root.Q<VisualElement>("guide-modal");
        fadeOverlay = root.Q<VisualElement>("fade-overlay");

        // Title Screen
        btnTitlePlay = root.Q<Button>("btn-title-play");
        btnTitleContinue = root.Q<Button>("btn-title-continue");
        btnTitleSettings = root.Q<Button>("btn-title-settings");
        btnTitleAbout = root.Q<Button>("btn-title-about");
        btnAboutClose = root.Q<Button>("btn-about-close");
        btnTitleQuit = root.Q<Button>("btn-title-quit");

        if (btnTitlePlay != null) btnTitlePlay.clicked += () => { PlayUiSound("open"); gameState?.StartWorkshop(); };
        if (btnTitleContinue != null) btnTitleContinue.SetEnabled(false); // Enabled in Milestone 5 once save slots land.
        if (btnTitleSettings != null) btnTitleSettings.clicked += () => { PlayUiSound("open"); gameState?.OpenModal(WorkshopModal.Settings); };
        if (btnTitleAbout != null) btnTitleAbout.clicked += () => { PlayUiSound("open"); gameState?.OpenModal(WorkshopModal.About); };
        if (btnAboutClose != null) btnAboutClose.clicked += () => { PlayUiSound("close"); gameState?.CloseModal(); };
        if (btnTitleQuit != null) btnTitleQuit.clicked += () => { PlayUiSound("click"); gameState?.QuitGame(); };

        // Status Bar
        hudClock = root.Q<Label>("hud-clock");
        hudEnergyFill = root.Q<VisualElement>("hud-energy-fill");
        hudEnergyPct = root.Q<Label>("hud-energy-pct");

        // Top-Right Chips & Compact Step Pill
        chipBlueprint = root.Q<Button>("chip-blueprint");
        chipGuide = root.Q<Button>("chip-guide");
        chipPause = root.Q<Button>("chip-pause");
        stepMiniCard = root.Q<VisualElement>("step-mini-card");
        miniRobotName = root.Q<Label>("mini-robot-name");
        miniProgressCount = root.Q<Label>("mini-progress-count");
        miniNextStep = root.Q<Label>("mini-next-step");
        miniHintLabel = root.Q<Label>("mini-hint-label");
        miniProgressFill = root.Q<VisualElement>("mini-progress-fill");
        btnExpandBlueprint = root.Q<Button>("btn-expand-blueprint");

        if (chipBlueprint != null) chipBlueprint.clicked += () => SetBlueprintExpanded(!blueprintExpanded);
        if (chipGuide != null) chipGuide.clicked += () => OpenGuide(false);
        if (chipPause != null) chipPause.clicked += () => { PlayUiSound("open"); gameState?.PauseGame(); };
        if (btnExpandBlueprint != null) btnExpandBlueprint.clicked += () => SetBlueprintExpanded(true);

        // Blueprint Drawer
        blueprintDrawer = root.Q<VisualElement>("blueprint-drawer");
        drawerRobotTitle = root.Q<Label>("drawer-robot-title");
        drawerProgressCount = root.Q<Label>("drawer-progress-count");
        drawerProgressFill = root.Q<VisualElement>("drawer-progress-fill");
        btnCloseDrawer = root.Q<Button>("btn-close-drawer");
        blueprintStepList = root.Q<ScrollView>("blueprint-step-list");
        btnHint = root.Q<Button>("btn-hint");
        btnUndo = root.Q<Button>("btn-undo");
        btnReset = root.Q<Button>("btn-reset");
        tglAssist = root.Q<Toggle>("tgl-assist");
        tglGuided = root.Q<Toggle>("tgl-guided");

        if (btnCloseDrawer != null) btnCloseDrawer.clicked += () => SetBlueprintExpanded(false);
        if (btnHint != null) btnHint.clicked += OnHintClicked;
        if (btnUndo != null) btnUndo.clicked += OnUndoClicked;
        if (btnReset != null) btnReset.clicked += OnResetClicked;
        if (tglAssist != null) tglAssist.RegisterValueChangedCallback(evt => { PlayUiSound("toggle"); settings.SetAssistMode(evt.newValue); });
        if (tglGuided != null) tglGuided.RegisterValueChangedCallback(evt => { PlayUiSound("toggle"); settings.SetGuidedGhost(evt.newValue); });

        // Joint Test Drawer
        jointDrawer = root.Q<VisualElement>("joint-drawer");
        jointBody = root.Q<VisualElement>("joint-body");
        btnToggleJoints = root.Q<Button>("btn-toggle-joints");
        lblCompleteStatus = root.Q<Label>("lbl-complete-status");
        jointSlidersContainer = root.Q<VisualElement>("joint-sliders-container");
        btnZeroPose = root.Q<Button>("btn-zero-pose");

        if (btnToggleJoints != null) btnToggleJoints.clicked += ToggleJointBody;
        if (btnZeroPose != null) btnZeroPose.clicked += OnZeroPoseClicked;

        // Crosshair, Context Prompt & Toast
        crosshairDot = root.Q<VisualElement>("crosshair-dot");
        partTooltip = root.Q<Label>("part-tooltip");
        contextPrompt = root.Q<VisualElement>("context-prompt");
        contextPromptKey = root.Q<Label>("context-prompt-key");
        contextPromptText = root.Q<Label>("context-prompt-text");
        toastPill = root.Q<VisualElement>("toast-pill");
        toastText = root.Q<Label>("toast-text");

        // Catalog Modal
        catalogTitle = root.Q<Label>("catalog-title");
        catalogList = root.Q<VisualElement>("catalog-list");
        btnCatalogClear = root.Q<Button>("btn-catalog-clear");
        btnCatalogClose = root.Q<Button>("btn-catalog-close");

        if (btnCatalogClear != null) btnCatalogClear.clicked += OnCatalogClearClicked;
        if (btnCatalogClose != null) btnCatalogClose.clicked += OnCatalogCloseClicked;

        // Guide Book Modal
        if (guideModal != null)
        {
            guideView = new AssemblyGuideBookView(station, controller, PlayUiSound);
            guideView.Bind(root);
            if (guideView.CloseButton != null) guideView.CloseButton.clicked += CloseGuide;
        }

        // Pause Modal
        btnPauseResume = root.Q<Button>("btn-pause-resume");
        btnPauseSettings = root.Q<Button>("btn-pause-settings");
        btnPauseRestart = root.Q<Button>("btn-pause-restart");
        btnPauseTitle = root.Q<Button>("btn-pause-title");
        btnPauseQuit = root.Q<Button>("btn-pause-quit");

        if (btnPauseResume != null) btnPauseResume.clicked += () => { PlayUiSound("close"); gameState?.ResumeGame(); };
        if (btnPauseSettings != null) btnPauseSettings.clicked += () => { PlayUiSound("open"); gameState?.OpenModal(WorkshopModal.Settings); };
        if (btnPauseRestart != null) btnPauseRestart.clicked += () => { PlayUiSound("click"); gameState?.RestartSession(); ShowToast("Workshop reset", ToastKind.Info); };
        if (btnPauseTitle != null) btnPauseTitle.clicked += () => { PlayUiSound("close"); gameState?.ReturnToTitle(); };
        if (btnPauseQuit != null) btnPauseQuit.clicked += () => { PlayUiSound("click"); gameState?.QuitGame(); };

        // Settings Modal
        sldSensitivity = root.Q<Slider>("sld-sensitivity");
        lblSensVal = root.Q<Label>("lbl-sens-val");
        tglInvertY = root.Q<Toggle>("tgl-invert-y");
        sldMusic = root.Q<Slider>("sld-music");
        lblMusicVal = root.Q<Label>("lbl-music-val");
        sldSfx = root.Q<Slider>("sld-sfx");
        lblSfxVal = root.Q<Label>("lbl-sfx-val");
        tglFullscreen = root.Q<Toggle>("tgl-fullscreen");
        tglHdGraphics = root.Q<Toggle>("tgl-hd-graphics");
        tglSettingsAssist = root.Q<Toggle>("tgl-settings-assist");
        tglSettingsGuided = root.Q<Toggle>("tgl-settings-guided");
        btnSettingsDefaults = root.Q<Button>("btn-settings-defaults");
        btnSettingsBack = root.Q<Button>("btn-settings-back");

        if (sldSensitivity != null) sldSensitivity.RegisterValueChangedCallback(evt => settings.SetMouseSensitivity(evt.newValue));
        if (tglInvertY != null) tglInvertY.RegisterValueChangedCallback(evt => { PlayUiSound("toggle"); settings.SetInvertY(evt.newValue); });
        if (sldMusic != null) sldMusic.RegisterValueChangedCallback(evt => settings.SetMusicVolume(evt.newValue));
        if (sldSfx != null) sldSfx.RegisterValueChangedCallback(evt => settings.SetSfxVolume(evt.newValue));
        if (tglFullscreen != null)
        {
            lastKnownFullscreen = Screen.fullScreen;
            tglFullscreen.SetValueWithoutNotify(lastKnownFullscreen);
            tglFullscreen.RegisterValueChangedCallback(evt => { PlayUiSound("toggle"); SetFullscreenMode(evt.newValue); });
        }
        if (tglHdGraphics != null) tglHdGraphics.RegisterValueChangedCallback(evt => { PlayUiSound("toggle"); settings.SetHdGraphics(evt.newValue); });
        if (tglSettingsAssist != null) tglSettingsAssist.RegisterValueChangedCallback(evt => { PlayUiSound("toggle"); settings.SetAssistMode(evt.newValue); });
        if (tglSettingsGuided != null) tglSettingsGuided.RegisterValueChangedCallback(evt => { PlayUiSound("toggle"); settings.SetGuidedGhost(evt.newValue); });
        if (btnSettingsDefaults != null) btnSettingsDefaults.clicked += () => { PlayUiSound("click"); settings.ResetDefaults(); ShowToast("Settings reset to defaults", ToastKind.Info); };
        if (btnSettingsBack != null) btnSettingsBack.clicked += () => { PlayUiSound("close"); settings.Save(); gameState?.CloseModal(); };

        wired = true;
    }

    #endregion

    #region Public API (Station, Economy & Test Hooks)

    // focusIndex, when 0 or more, picks out that robot's card and focuses its build button.
    public void ShowStartPanel(bool open, bool assemblyActive, int focusIndex = -1)
    {
        if (root == null) return;
        if (catalogTitle != null)
            catalogTitle.text = assemblyActive ? "Switch Robot Kit" : "Workbench Catalog";
        SetVisible(btnCatalogClear, assemblyActive);
        if (open)
        {
            BuildCatalogCards();
            SetVisible(catalogModal, true);
            if (!FocusCatalogCard(focusIndex)) FocusFirstCatalogButton();
        }
        else
        {
            SetVisible(catalogModal, false);
        }
    }

    public void SetPrompt(string text)
    {
        stationPrompt = text;
        RefreshCrosshairAndPrompt();
    }

    public void SetWorkshopStatus(string clock, float energyNormalized)
    {
        if (hudClock != null) hudClock.text = clock ?? string.Empty;
        float clamped = Mathf.Clamp01(energyNormalized);
        if (hudEnergyFill != null) hudEnergyFill.style.width = Length.Percent(clamped * 100f);
        if (hudEnergyPct != null) hudEnergyPct.text = Mathf.RoundToInt(clamped * 100f) + "%";
    }

    public void SetBlueprintExpanded(bool expanded)
    {
        blueprintExpanded = expanded && controller != null && controller.Active;
        PlayUiSound(blueprintExpanded ? "open" : "close");
        if (gameState != null && gameState.State == WorkshopGameState.Playing && gameState.ActiveModal == WorkshopModal.None)
        {
            gameState.SetCursorUnlockedInPlay(blueprintExpanded);
        }
        RefreshAssemblyHud();
    }

    // Opens the Guide Book. robotIndex -1 picks the robot on the workbench (or the first kit) and jumps to
    // the player's next step; fromCatalog makes closing the book return to the robot catalog.
    public void OpenGuide(bool fromCatalog = false, int robotIndex = -1)
    {
        if (gameState == null || guideView == null || station == null || station.catalog == null || station.catalog.Count == 0) return;
        if (gameState.IsTransitioning || gameState.State == WorkshopGameState.Title || gameState.State == WorkshopGameState.Paused) return;
        if (gameState.ActiveModal == WorkshopModal.Settings || gameState.ActiveModal == WorkshopModal.Guide) return;

        blueprintExpanded = false;
        guideReturnToCatalog = fromCatalog || gameState.ActiveModal == WorkshopModal.Catalog;
        if (gameState.ActiveModal == WorkshopModal.Catalog) station.NotifyPanelClosedExternally();

        int index = robotIndex >= 0 ? robotIndex : Mathf.Max(0, ActiveRobotIndex());
        guideView.Open(index, robotIndex < 0 || robotIndex == ActiveRobotIndex());
        PlayUiSound("open");
        gameState.OpenModal(WorkshopModal.Guide);
        RefreshAssemblyHud();
    }

    public void CloseGuide()
    {
        if (gameState == null || gameState.ActiveModal != WorkshopModal.Guide) return;
        PlayUiSound("close");
        bool backToCatalog = guideReturnToCatalog;
        guideReturnToCatalog = false;
        gameState.CloseModal();
        if (backToCatalog && station != null) station.OpenPanel();
    }

    public enum ToastKind { Info, Success, Error }

    public void ShowToast(string message, ToastKind kind = ToastKind.Info, float duration = 3.6f)
    {
        if (toastPill == null || toastText == null || string.IsNullOrEmpty(message)) return;
        toastText.text = message;
        toastPill.RemoveFromClassList("toast-pill-success");
        toastPill.RemoveFromClassList("toast-pill-error");
        if (kind == ToastKind.Success) toastPill.AddToClassList("toast-pill-success");
        else if (kind == ToastKind.Error) toastPill.AddToClassList("toast-pill-error");
        SetVisible(toastPill, true);
        toastTimer = duration;
        PlayUiSound("toast");
    }

    public void HideToast()
    {
        toastTimer = 0f;
        SetVisible(toastPill, false);
    }

    #endregion

    #region Dynamic Builders (Catalog, Blueprint Steps, Joint Sliders)

    void BuildCatalogCards()
    {
        if (catalogList == null || station == null || station.catalog == null) return;
        catalogList.Clear();

        for (int i = 0; i < station.catalog.Count; i++)
        {
            int index = i;
            RobotAssemblyEntry entry = station.catalog.Get(i);
            if (entry == null) continue;

            var card = new VisualElement();
            card.AddToClassList("robot-entry-card");

            var iconBox = new VisualElement();
            iconBox.AddToClassList("robot-entry-icon-box");
            var icon = new VisualElement();
            icon.AddToClassList("icon");
            icon.AddToClassList("icon-lg");
            icon.AddToClassList("icon-robot");
            iconBox.Add(icon);
            card.Add(iconBox);

            var info = new VisualElement();
            info.AddToClassList("robot-entry-info");

            var nameLbl = new Label(entry.displayName);
            nameLbl.AddToClassList("robot-entry-name");
            info.Add(nameLbl);

            var descLbl = new Label(string.IsNullOrEmpty(entry.description) ? "Modular robot kit" : entry.description);
            descLbl.AddToClassList("robot-entry-desc");
            info.Add(descLbl);

            var tags = new VisualElement();
            tags.AddToClassList("robot-entry-tags");
            int partCount = entry.steps != null && entry.steps.steps != null ? entry.steps.steps.Length : 0;
            var partsTag = new Label(partCount + " Parts");
            partsTag.AddToClassList("tag-pill");
            tags.Add(partsTag);

            var tierTag = new Label("Robot Kit");
            tierTag.AddToClassList("tag-pill");
            tierTag.AddToClassList("tag-pill-sage");
            tags.Add(tierTag);

            info.Add(tags);
            card.Add(info);

            bool active = controller != null && controller.Active;
            var startBtn = new Button(() =>
            {
                PlayUiSound("open");
                station.StartAssembly(index);
                ShowToast("Unpacked " + entry.displayName + " onto workbench!", ToastKind.Success);
            });
            startBtn.text = active ? "Rebuild Kit" : "Start Build";
            startBtn.AddToClassList("btn");
            startBtn.AddToClassList("btn-primary");

            var guideBtn = new Button(() => OpenGuide(true, index));
            guideBtn.text = "Read Guide";
            guideBtn.AddToClassList("btn");
            guideBtn.AddToClassList("btn-compact");
            guideBtn.AddToClassList("robot-entry-guide-btn");

            var actions = new VisualElement();
            actions.AddToClassList("robot-entry-actions");
            actions.Add(startBtn);
            actions.Add(guideBtn);
            card.Add(actions);

            catalogList.Add(card);
        }
    }

    void EnsureBlueprintStepRows()
    {
        if (blueprintStepList == null || controller == null || controller.steps == null || controller.steps.steps == null) return;
        string key = controller.steps.name + "_" + controller.steps.steps.Length;
        if (builtStepsKey == key && stepRows.Count == controller.steps.steps.Length) return;

        builtStepsKey = key;
        stepRows.Clear();
        blueprintStepList.Clear();

        AssemblyStepDef[] steps = controller.steps.steps;
        for (int i = 0; i < steps.Length; i++)
        {
            var row = new VisualElement();
            row.AddToClassList("step-row");

            var badge = new VisualElement();
            badge.AddToClassList("step-badge");
            var badgeNum = new Label((i + 1).ToString());
            badgeNum.AddToClassList("step-badge-num");
            badge.Add(badgeNum);

            var badgeCheck = new VisualElement();
            badgeCheck.AddToClassList("step-badge-check");
            badgeCheck.AddToClassList("hidden");
            badge.Add(badgeCheck);
            row.Add(badge);

            var label = new Label(steps[i].displayName);
            label.AddToClassList("step-row-label");
            row.Add(label);

            blueprintStepList.Add(row);
            stepRows.Add(new StepRowWidgets
            {
                partId = steps[i].partId,
                row = row,
                badge = badge,
                badgeNum = badgeNum,
                badgeCheck = badgeCheck,
                label = label
            });
        }
    }

    void BuildJointSliders()
    {
        if (jointSlidersContainer == null) return;
        jointSlidersContainer.Clear();
        jointSliders.Clear();
        jointValueLabels.Clear();

        for (int i = 0; i < JointNames.Length; i++)
        {
            int idx = i;
            var row = new VisualElement();
            row.AddToClassList("joint-row");

            var top = new VisualElement();
            top.AddToClassList("joint-row-top");

            var nameLbl = new Label(PrettyJointName(JointNames[i]));
            nameLbl.AddToClassList("joint-name");
            top.Add(nameLbl);

            var valLbl = new Label("0°");
            valLbl.AddToClassList("joint-deg");
            top.Add(valLbl);

            var slider = new Slider(-180f, 180f);
            slider.value = 0f;
            slider.AddToClassList("workshop-slider");
            slider.RegisterValueChangedCallback(evt => OnJointSliderChanged(idx, evt.newValue));

            row.Add(top);
            row.Add(slider);
            jointSlidersContainer.Add(row);

            jointSliders.Add(slider);
            jointValueLabels.Add(valLbl);
        }
    }

    #endregion

    #region State Sync & Event Handlers

    void OnGameStateChanged(WorkshopGameState state, WorkshopModal modal)
    {
        RefreshScreens(state, modal);
        RefreshCrosshairAndPrompt();
    }

    void OnFadeChanged(float alpha)
    {
        if (fadeOverlay != null) fadeOverlay.style.opacity = alpha;
    }

    void OnAssemblyStateChanged()
    {
        if (controller != null && !controller.Active)
        {
            blueprintExpanded = false;
            announcedComplete = false;
        }
        else if (controller != null && controller.IsComplete && !announcedComplete)
        {
            announcedComplete = true;
            jointsCollapsed = false;
            string done = ActiveRobotName() + " Complete!";
            ShowToast(controller.HasJoints ? done + " Press Tab to test joints." : done, ToastKind.Success, 5f);
        }

        if (GuideOpen && guideView != null) guideView.Refresh();
        RefreshAssemblyHud();
        RefreshCrosshairAndPrompt();
    }

    void OnAssemblyMessage(string msg)
    {
        if (string.IsNullOrEmpty(msg)) return;
        bool isRemoved = msg.StartsWith("Removed", StringComparison.OrdinalIgnoreCase);
        ShowToast(msg, isRemoved ? ToastKind.Info : ToastKind.Error);
    }

    void OnHoverChanged(AssemblyPart part)
    {
        hoveredPart = part;
        RefreshCrosshairAndPrompt();
    }

    void ApplySettingsToGameplay()
    {
        if (player != null)
        {
            player.lookSensitivity = settings.MouseSensitivity;
            player.invertY = settings.InvertY;
        }
        if (controller != null)
        {
            if (controller.Assist != settings.AssistMode) controller.SetAssist(settings.AssistMode);
            if (controller.Guided != settings.GuidedGhost) controller.SetGuided(settings.GuidedGhost);
        }

        // Sync Settings Modal + Blueprint Drawer controls without firing duplicate callbacks.
        if (sldSensitivity != null) sldSensitivity.SetValueWithoutNotify(settings.MouseSensitivity);
        if (lblSensVal != null) lblSensVal.text = settings.MouseSensitivity.ToString("F2");
        if (tglInvertY != null) tglInvertY.SetValueWithoutNotify(settings.InvertY);

        if (sldMusic != null) sldMusic.SetValueWithoutNotify(settings.MusicVolume);
        if (lblMusicVal != null) lblMusicVal.text = Mathf.RoundToInt(settings.MusicVolume * 100f) + "%";
        if (sldSfx != null) sldSfx.SetValueWithoutNotify(settings.SfxVolume);
        if (lblSfxVal != null) lblSfxVal.text = Mathf.RoundToInt(settings.SfxVolume * 100f) + "%";

        if (tglSettingsAssist != null) tglSettingsAssist.SetValueWithoutNotify(settings.AssistMode);
        if (tglSettingsGuided != null) tglSettingsGuided.SetValueWithoutNotify(settings.GuidedGhost);
        if (tglHdGraphics != null) tglHdGraphics.SetValueWithoutNotify(settings.HdGraphics);
        if (tglAssist != null) tglAssist.SetValueWithoutNotify(settings.AssistMode);
        if (tglGuided != null) tglGuided.SetValueWithoutNotify(settings.GuidedGhost);

        ApplyGraphicsQuality(settings.HdGraphics);
    }

    static void ApplyGraphicsQuality(bool hd)
    {
        if (QualitySettings.names == null || QualitySettings.names.Length < 2) return;
        // Index 1 = PC (HD 1.0 render scale, 4x MSAA, 2048 soft shadows, SSAO); Index 0 = Mobile (Performance).
        int targetLevel = hd ? (QualitySettings.names.Length - 1) : 0;
        if (QualitySettings.GetQualityLevel() != targetLevel)
            QualitySettings.SetQualityLevel(targetLevel, true);
    }

    void SetFullscreenMode(bool fullscreen)
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        Screen.fullScreen = fullscreen;
#else
        Screen.fullScreenMode = fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
        Screen.fullScreen = fullscreen;
#endif
        lastKnownFullscreen = fullscreen;
        if (tglFullscreen != null) tglFullscreen.SetValueWithoutNotify(fullscreen);
    }

    void RefreshAll()
    {
        WorkshopGameState state = gameState != null ? gameState.State : WorkshopGameState.Playing;
        WorkshopModal modal = gameState != null ? gameState.ActiveModal : WorkshopModal.None;
        RefreshScreens(state, modal);
        RefreshAssemblyHud();
        RefreshCrosshairAndPrompt();
    }

    void RefreshScreens(WorkshopGameState state, WorkshopModal modal)
    {
        if (root == null) return;

        bool onTitle = state == WorkshopGameState.Title;
        bool showSettings = modal == WorkshopModal.Settings;
        bool showCatalog = modal == WorkshopModal.Catalog;
        bool showGuide = modal == WorkshopModal.Guide;
        bool showAbout = modal == WorkshopModal.About;
        bool showPause = state == WorkshopGameState.Paused && !showSettings && !showAbout;
        bool showHud = !onTitle;

        SetVisible(titleScreen, onTitle);
        SetVisible(hudLayer, showHud);
        SetVisible(catalogModal, showCatalog);
        SetVisible(pauseModal, showPause);
        SetVisible(settingsModal, showSettings);
        SetVisible(guideModal, showGuide);
        SetVisible(aboutModal, showAbout);

        // Keep keyboard/gamepad focus cleanly anchored on the topmost modal, and BLUR focus when
        // entering Playing so Space (Jump) never activates a hidden Title/Pause button!
        if (showSettings) btnSettingsBack?.Focus();
        else if (showAbout) btnAboutClose?.Focus();
        else if (showCatalog) FocusFirstCatalogButton();
        else if (showPause) btnPauseResume?.Focus();
        else if (onTitle) btnTitlePlay?.Focus();
        else root.focusController?.focusedElement?.Blur();
    }

    bool FocusCatalogCard(int index)
    {
        if (catalogList == null || index < 0 || index >= catalogList.childCount) return false;
        VisualElement card = catalogList[index];
        Color blue = new Color32(43, 140, 255, 255);
        card.style.borderLeftColor = blue;
        card.style.borderRightColor = blue;
        card.style.borderTopColor = blue;
        card.style.borderBottomColor = blue;
        card.style.borderLeftWidth = 3;
        card.style.borderRightWidth = 3;
        card.style.borderTopWidth = 3;
        card.style.borderBottomWidth = 3;
        Button build = card.Q<Button>();
        if (build != null) build.Focus();
        return true;
    }

    void FocusFirstCatalogButton()
    {
        if (catalogList == null) return;
        Button first = catalogList.Q<Button>();
        if (first != null) first.Focus();
        else btnCatalogClose?.Focus();
    }

    void RefreshAssemblyHud()
    {
        if (root == null || controller == null) return;
        bool active = controller.Active;
        bool complete = active && controller.IsComplete;

        SetVisible(chipBlueprint, active);
        SetVisible(stepMiniCard, active && !blueprintExpanded);
        SetVisible(blueprintDrawer, active && blueprintExpanded);
        SetVisible(jointDrawer, complete && controller.HasJoints);

        if (!active) return;

        EnsureBlueprintStepRows();

        int placed = controller.PlacedCount;
        int total = Mathf.Max(1, controller.TotalCount);
        float pct = (placed / (float)total) * 100f;
        string countLabel = placed + " / " + controller.TotalCount;
        string nextId = controller.NextHintPartId();
        string nextName = !string.IsNullOrEmpty(nextId) ? controller.DisplayName(nextId) : "All parts snapped!";

        string robotName = ActiveRobotName();

        if (miniRobotName != null) miniRobotName.text = robotName.Contains("SO-101") ? "SO-101" : robotName.ToUpperInvariant();
        string shortTitle = robotName.Contains("SO-101") ? "SO-101" : robotName;
        if (drawerRobotTitle != null) drawerRobotTitle.text = shortTitle;
        if (miniProgressCount != null) miniProgressCount.text = countLabel;
        if (drawerProgressCount != null) drawerProgressCount.text = countLabel;
        if (miniNextStep != null) miniNextStep.text = complete ? (controller.HasJoints ? "Complete! Test your joints." : "Assembly complete!") : ("Next: " + nextName);
        if (miniHintLabel != null) miniHintLabel.text = complete ? (controller.HasJoints ? "[Tab] Drag Sliders" : "[F] Switch Robot Kit") : "[H] Hint  ·  [B] Steps  ·  [G] Guide";
        if (miniProgressFill != null) miniProgressFill.style.width = Length.Percent(pct);
        if (drawerProgressFill != null) drawerProgressFill.style.width = Length.Percent(pct);

        for (int i = 0; i < stepRows.Count; i++)
        {
            StepRowWidgets w = stepRows[i];
            bool isPlaced = controller.IsPlaced(w.partId);
            bool isCurrent = !isPlaced && w.partId == nextId;

            w.row.EnableInClassList("step-row-done", isPlaced);
            w.row.EnableInClassList("step-row-current", isCurrent);
            w.badge.EnableInClassList("step-badge-done", isPlaced);
            w.badge.EnableInClassList("step-badge-current", isCurrent);
            SetVisible(w.badgeNum, !isPlaced);
            SetVisible(w.badgeCheck, isPlaced);
            if (!isPlaced) w.badgeNum.text = (i + 1).ToString();
        }

        if (btnUndo != null) btnUndo.SetEnabled(placed > 0);
        if (btnHint != null) btnHint.SetEnabled(!complete);

        if (complete && controller.HasJoints)
        {
            SyncJointSliders();
            SetVisible(jointBody, !jointsCollapsed);
            if (btnToggleJoints != null) btnToggleJoints.text = jointsCollapsed ? "Show" : "Hide";
        }
    }

    int ActiveRobotIndex()
    {
        RobotAssemblyEntry entry = station != null ? station.ActiveEntry : null;
        if (entry == null || station.catalog == null) return -1;
        for (int i = 0; i < station.catalog.Count; i++)
        {
            if (station.catalog.Get(i) == entry) return i;
        }
        return -1;
    }

    string ActiveRobotName()
    {
        RobotAssemblyEntry entry = station != null ? station.ActiveEntry : null;
        return entry != null && !string.IsNullOrEmpty(entry.displayName) ? entry.displayName : "Robot";
    }

    void RefreshCrosshairAndPrompt()
    {
        if (root == null) return;

        bool canInteract = gameState == null || gameState.CanControlPlayer;
        SetVisible(crosshairDot, canInteract);

        bool showName = canInteract && hoveredPart != null && controller != null && controller.Active && !controller.IsHolding;
        if (showName && partTooltip != null) partTooltip.text = controller.DisplayName(hoveredPart.partId);
        SetVisible(partTooltip, showName);

        if (!canInteract)
        {
            SetVisible(contextPrompt, false);
            return;
        }

        // Priority 1: Holding a part
        if (controller != null && controller.IsHolding)
        {
            crosshairDot?.AddToClassList("crosshair-dot-active");
            ShowContextPrompt("Q / E", "Rotate 15° · Release LMB to Snap");
            return;
        }

        // Priority 2: Hovering a pickable SO-101 part in the bin
        if (hoveredPart != null && controller != null && controller.Active)
        {
            crosshairDot?.AddToClassList("crosshair-dot-active");
            ShowContextPrompt("LMB", "Pick Up · " + controller.DisplayName(hoveredPart.partId));
            return;
        }

        // Priority 3: Near an interactive station (e.g. Assembly Workbench)
        if (!string.IsNullOrEmpty(stationPrompt))
        {
            crosshairDot?.AddToClassList("crosshair-dot-active");
            ShowContextPrompt("F", stationPrompt);
            return;
        }

        crosshairDot?.RemoveFromClassList("crosshair-dot-active");
        SetVisible(contextPrompt, false);
    }

    void ShowContextPrompt(string key, string label)
    {
        if (contextPromptKey != null) contextPromptKey.text = "[" + key + "]";
        if (contextPromptText != null) contextPromptText.text = label;
        SetVisible(contextPrompt, true);
    }

    void SyncJointSliders()
    {
        if (controller == null) return;
        for (int i = 0; i < jointSliders.Count && i < JointNames.Length; i++)
        {
            JointInfo joint = controller.GetJoint(JointNames[i]);
            if (joint == null) continue;
            Slider s = jointSliders[i];
            s.lowValue = joint.minAngle;
            s.highValue = joint.maxAngle;
            if (!Mathf.Approximately(s.value, joint.currentAngle))
                s.SetValueWithoutNotify(joint.currentAngle);
            if (i < jointValueLabels.Count)
                jointValueLabels[i].text = Mathf.RoundToInt(joint.currentAngle) + "°";
        }
    }

    #endregion

    #region Button Actions

    void OnHintClicked()
    {
        if (controller == null) return;
        PlayUiSound("click");
        controller.ShowHint(highlightMaterial);
        string nextId = controller.NextHintPartId();
        if (!string.IsNullOrEmpty(nextId))
            ShowToast("Highlighted next part: " + controller.DisplayName(nextId), ToastKind.Info, 2.8f);
    }

    void OnUndoClicked()
    {
        if (controller == null) return;
        PlayUiSound("click");
        controller.Undo(out string _);
    }

    void OnResetClicked()
    {
        if (controller == null) return;
        PlayUiSound("click");
        controller.ResetAssembly();
        SyncJointSliders();
        ShowToast("Assembly reset to parts bin", ToastKind.Info, 2.5f);
    }

    void OnZeroPoseClicked()
    {
        if (controller == null) return;
        PlayUiSound("click");
        controller.ZeroPose();
        SyncJointSliders();
    }

    void ToggleJointBody()
    {
        jointsCollapsed = !jointsCollapsed;
        PlayUiSound("click");
        SetVisible(jointBody, !jointsCollapsed);
        if (btnToggleJoints != null) btnToggleJoints.text = jointsCollapsed ? "Show" : "Hide";
    }

    void OnJointSliderChanged(int index, float degrees)
    {
        if (controller == null || index < 0 || index >= JointNames.Length) return;
        controller.SetJointAngle(JointNames[index], degrees);
        if (index < jointValueLabels.Count)
            jointValueLabels[index].text = Mathf.RoundToInt(degrees) + "°";
    }

    void OnCatalogClearClicked()
    {
        if (station == null) return;
        PlayUiSound("click");
        station.EndAssembly();
        station.ClosePanel();
        ShowToast("Workbench cleared", ToastKind.Info);
    }

    void OnCatalogCloseClicked()
    {
        PlayUiSound("close");
        if (station != null) station.ClosePanel();
        else gameState?.CloseModal();
    }

    #endregion

    #region Helpers

    void PlayUiSound(string cue)
    {
        UiSoundTriggered?.Invoke(cue);
    }

    static void SetVisible(VisualElement el, bool visible)
    {
        if (el == null) return;
        el.EnableInClassList("hidden", !visible);
    }

    static string PrettyJointName(string jointName)
    {
        switch (jointName)
        {
            case "shoulder_pan": return "Shoulder Pan";
            case "shoulder_lift": return "Shoulder Lift";
            case "elbow_flex": return "Elbow Flex";
            case "wrist_flex": return "Wrist Flex";
            case "wrist_roll": return "Wrist Roll";
            case "gripper": return "Gripper Jaw";
            default: return jointName;
        }
    }

    #endregion
}
