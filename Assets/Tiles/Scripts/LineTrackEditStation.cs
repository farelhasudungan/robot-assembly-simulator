using UnityEngine;
using UnityEngine.UIElements;

// Lets the player set up and run the line follower track. The track's edit area is the interaction box,
// marked by a floating checkered flag: standing inside it pops up "Press F to play Line Follower", and F
// opens a flat top-down editor of the grid (LineTrackEditorView). F or Escape closes it again, and
// "Finish and Play" starts the line follower run (LineFollowerRun), first offering to send the player to
// the workbench when they have never built the robot. Edits change the scene's tiles directly.
[RequireComponent(typeof(LineTrack))]
public class LineTrackEditStation : MonoBehaviour
{
    public LineTrack track;
    public AssemblyUI ui;
    public AssemblyController controller;
    public FirstPersonController player;
    public GameStateManager gameState;
    public LineFollowerRun run;
    [Tooltip("The workbench, where \"Yes, assemble it first\" sends the player.")]
    public AssemblyStation assemblyStation;
    [Tooltip("How far past the edge of the track area the player can still start, in metres.")]
    public float zoneMargin = 0.3f;

    IInputBackend input;
    LineTrackEditorView view;
    bool openWithoutGameState;

    VisualElement popup;
    bool popupWanted;
    float popupShown;

    // True while the player stands in the track's interaction box. The assembly table checks this so that
    // only one F prompt shows where the two overlap.
    public bool PlayerInZone
    {
        get { return player != null && track != null && track.IsOverEditArea(player.transform.position, zoneMargin); }
    }

    public bool EditorOpen
    {
        get { return gameState != null ? gameState.ActiveModal == WorkshopModal.TrackEditor : openWithoutGameState; }
    }

    void Awake()
    {
        input = new DefaultInputBackend();
        if (track == null) track = GetComponent<LineTrack>();
        if (gameState == null) gameState = FindAnyObjectByType<GameStateManager>();
        if (ui == null) ui = FindAnyObjectByType<AssemblyUI>();
        if (controller == null) controller = FindAnyObjectByType<AssemblyController>();
        if (player == null) player = FindAnyObjectByType<FirstPersonController>();
        if (run == null) run = GetComponent<LineFollowerRun>();
        if (assemblyStation == null) assemblyStation = FindAnyObjectByType<AssemblyStation>();
    }

    void OnEnable()
    {
        if (gameState != null) gameState.StateChanged += OnGameStateChanged;
    }

    void OnDisable()
    {
        if (gameState != null) gameState.StateChanged -= OnGameStateChanged;
    }

    void Update()
    {
        AnimatePopup();
        if (input == null || !input.Available || track == null) return;

        if (EditorOpen)
        {
            popupWanted = false;
            bool confirming = view != null && view.ConfirmOpen;
            if (input.PausePressed && confirming) view.HideConfirm();
            else if (input.PausePressed || (input.InteractPressed && !confirming)) Close();
            else if (view != null) view.Tick(input);
            return;
        }

        // The F that just closed the editor or ended a run must not open the editor again.
        if (gameState != null && gameState.LastModalCloseFrame == Time.frameCount) return;

        bool canControl = gameState == null || gameState.CanControlPlayer;
        bool near = canControl && PlayerInZone && (controller == null || !controller.IsHolding);
        popupWanted = near;
        if (near && input.InteractPressed) Open();
    }

    public void Open()
    {
        if (EditorOpen) return;
        if (view == null)
        {
            if (ui == null || ui.Root == null) return;
            view = new LineTrackEditorView(track, ui.Root);
            view.FinishAndPlayClicked += FinishAndPlay;
        }
        popupWanted = false;

        if (gameState != null)
        {
            gameState.OpenModal(WorkshopModal.TrackEditor);
            // OpenModal refuses during a fade.
            if (gameState.ActiveModal != WorkshopModal.TrackEditor) return;
        }
        else
        {
            openWithoutGameState = true;
            if (player != null) player.SetLookActive(false);
        }
        view.Show(true);
    }

    public void Close()
    {
        if (!EditorOpen) return;
        if (gameState != null)
        {
            gameState.CloseModal();
        }
        else
        {
            openWithoutGameState = false;
            if (player != null) player.SetLookActive(true);
        }
        if (view != null) view.Show(false);
    }

    void FinishAndPlay()
    {
        if (run == null) return;
        string problem = run.StartProblem();
        if (problem != null)
        {
            view.ShowConfirm(problem, "OK", null, null, null);
            return;
        }
        if (!RobotProgress.IsBuilt(run.robotName))
        {
            view.ShowConfirm("The robot hasn't been assembled.\nAssemble it first?", "Yes",
                "No, skip the assembling part", AssembleFirst, Play);
            return;
        }
        Play();
    }

    void Play()
    {
        Close();
        run.StartRun();
    }

    // Sends the player to the workbench catalog with the line follower picked out.
    void AssembleFirst()
    {
        Close();
        if (assemblyStation == null) return;
        assemblyStation.OpenPanel(assemblyStation.CatalogIndexOf(run.robotName));
        if (ui != null) ui.ShowToast("Assemble the " + run.robotName + " at the workbench, then come back to play.");
    }

    // Keeps the view in step when something else closes the modal, such as Escape.
    void OnGameStateChanged(WorkshopGameState state, WorkshopModal modal)
    {
        if (view != null) view.Show(modal == WorkshopModal.TrackEditor);
    }

    #region Popup

    // "Press [F] to play Line Follower", below the crosshair. It pops in with a quick scale and fade.
    void AnimatePopup()
    {
        if (popup == null)
        {
            if (!popupWanted || ui == null || ui.Root == null) return;
            popup = BuildPopup();
            ui.Root.Add(popup);
        }

        float target = popupWanted ? 1f : 0f;
        popupShown = Mathf.MoveTowards(popupShown, target, Time.unscaledDeltaTime / 0.15f);
        popup.style.display = popupShown > 0f ? DisplayStyle.Flex : DisplayStyle.None;
        if (popupShown <= 0f) return;

        // A little overshoot on the way in makes it pop.
        float eased = 1f - Mathf.Pow(1f - popupShown, 3f);
        float scale = popupWanted ? 0.8f + 0.2f * eased + Mathf.Sin(popupShown * Mathf.PI) * 0.08f : 0.9f + 0.1f * eased;
        popup.style.opacity = eased;
        popup.style.scale = new StyleScale(new Scale(new Vector2(scale, scale)));
    }

    static VisualElement BuildPopup()
    {
        // A full-width strip that ignores the pointer, so the pill stays centred without blocking clicks.
        var anchor = new VisualElement { name = "line-follower-popup", pickingMode = PickingMode.Ignore };
        anchor.style.position = Position.Absolute;
        anchor.style.left = 0;
        anchor.style.right = 0;
        anchor.style.bottom = Length.Percent(24);
        anchor.style.alignItems = Align.Center;
        anchor.style.display = DisplayStyle.None;

        var pill = new VisualElement { pickingMode = PickingMode.Ignore };
        pill.style.flexDirection = FlexDirection.Row;
        pill.style.alignItems = Align.Center;
        pill.style.backgroundColor = TrackUiKit.Panel;
        pill.style.paddingLeft = 26;
        pill.style.paddingRight = 26;
        pill.style.paddingTop = 12;
        pill.style.paddingBottom = 12;
        TrackUiKit.SetRadius(pill, 18f);
        pill.style.borderLeftWidth = 2;
        pill.style.borderRightWidth = 2;
        pill.style.borderTopWidth = 2;
        pill.style.borderBottomWidth = 2;
        pill.style.borderLeftColor = TrackUiKit.Amber;
        pill.style.borderRightColor = TrackUiKit.Amber;
        pill.style.borderTopColor = TrackUiKit.Amber;
        pill.style.borderBottomColor = TrackUiKit.Amber;
        anchor.Add(pill);

        pill.Add(PopupText("Press"));
        var key = new Label("F") { pickingMode = PickingMode.Ignore };
        key.style.backgroundColor = TrackUiKit.Amber;
        key.style.color = TrackUiKit.Ink;
        key.style.fontSize = 26;
        key.style.unityFontStyleAndWeight = FontStyle.Bold;
        key.style.unityTextAlign = TextAnchor.MiddleCenter;
        key.style.minWidth = 40;
        key.style.paddingLeft = 10;
        key.style.paddingRight = 10;
        key.style.paddingTop = 2;
        key.style.paddingBottom = 2;
        key.style.marginLeft = 12;
        key.style.marginRight = 12;
        TrackUiKit.SetRadius(key, 8f);
        pill.Add(key);
        pill.Add(PopupText("to play Line Follower"));
        return anchor;
    }

    static Label PopupText(string text)
    {
        var label = new Label(text) { pickingMode = PickingMode.Ignore };
        label.style.color = TrackUiKit.Paper;
        label.style.fontSize = 26;
        label.style.unityFontStyleAndWeight = FontStyle.Bold;
        return label;
    }


    #endregion
}
