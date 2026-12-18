using System;
using UnityEngine;

public enum WorkshopGameState
{
    Title = 0,
    Playing = 1,
    ModalUI = 2,
    Paused = 3
}

public enum WorkshopModal
{
    None = 0,
    Catalog = 1,
    Settings = 2,
    Guide = 3,
    TrackEditor = 4,
    LineFollowerRun = 5,
    About = 6
}

// Single-owner state machine for the Robot Workshop game shell:
//  - Title (live slow-orbiting sunlit basement camera, clean title menu)
//  - Playing (first-person workshop exploration + assembly, optional unlocked cursor for drawers)
//  - ModalUI (Robot Catalog or Settings overlay with automatic cursor release)
//  - Paused (Time.timeScale = 0, Pause Menu or Settings stacked cleanly)
// Drives smooth 0.3s unscaled-time palette fades across major transitions.
public class GameStateManager : MonoBehaviour
{
    public FirstPersonController player;
    public Camera mainCamera;
    public AssemblyStation station;
    public AssemblyController controller;

    [Header("Transitions & Title Camera")]
    public bool startOnTitle = true;
    public float fadeDuration = 0.30f;

    public WorkshopGameState State { get; private set; } = WorkshopGameState.Title;
    public WorkshopModal ActiveModal { get; private set; } = WorkshopModal.None;
    public float FadeAlpha { get; private set; }
    public bool IsTransitioning { get { return fading; } }
    public bool CursorUnlockedInPlay { get; private set; }
    // Frame in which a modal last closed. The key that closed it (F, Escape) is ignored by everything
    // else for the rest of that frame.
    public int LastModalCloseFrame { get; private set; } = -1;

    // True only when gameplay movement, look, and part picking should accept input.
    public bool CanControlPlayer
    {
        get { return State == WorkshopGameState.Playing && ActiveModal == WorkshopModal.None && !CursorUnlockedInPlay && !fading; }
    }

    public event Action<WorkshopGameState, WorkshopModal> StateChanged;
    public event Action<float> FadeChanged;

    // Saved player camera local pose so Title orbit cleanly hands back control to FPS look.
    Vector3 playerCamLocalPos = new Vector3(0f, 1.34f, 0f);
    Quaternion playerCamLocalRot = Quaternion.identity;
    bool cachedCamLocal;

    // Gentle sunlit workbench showcase orbit while on Title screen.
    float orbitTime;
    static readonly Vector3 TitleLookTarget = new Vector3(1.65f, 1.12f, 1.10f);

    // Unscaled fade state machine (fade out -> swap state -> fade in).
    bool fading;
    bool fadeOutPhase;
    float fadeElapsed;
    Action pendingTransition;

    WorkshopGameState modalReturnState = WorkshopGameState.Playing;

    void Awake()
    {
        if (player == null) player = FindAnyObjectByType<FirstPersonController>();
        if (mainCamera == null) mainCamera = Camera.main;
        if (station == null) station = FindAnyObjectByType<AssemblyStation>();
        if (controller == null) controller = FindAnyObjectByType<AssemblyController>();

        CacheCameraLocalPose();
    }

    void Start()
    {
        if (!Application.isPlaying) return;

        if (startOnTitle)
        {
            ApplyStateImmediate(WorkshopGameState.Title, WorkshopModal.None, false);
            UpdateTitleCamera(0f);
        }
        else
        {
            ApplyStateImmediate(WorkshopGameState.Playing, WorkshopModal.None, false);
        }
    }

    void OnDestroy()
    {
        // Always leave Time.timeScale clean when exiting Play Mode.
        Time.timeScale = 1f;
    }

    void Update()
    {
        if (!Application.isPlaying) return;

        float dt = Time.unscaledDeltaTime;

        if (State == WorkshopGameState.Title)
        {
            UpdateTitleCamera(dt);
        }

        if (fading)
        {
            AdvanceFade(dt);
        }

        // If the player returns focus to the Game View (e.g. after alt-tab) while in active Playing mode,
        // clicking back into the viewport seamlessly re-locks the FPS cursor without needing Esc.
        if (CanControlPlayer && Cursor.lockState != CursorLockMode.Locked)
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Mouse.current != null && UnityEngine.InputSystem.Mouse.current.leftButton.wasPressedThisFrame)
                SyncCursorAndPlayer();
#endif
        }
    }

    void CacheCameraLocalPose()
    {
        if (cachedCamLocal || mainCamera == null || player == null) return;
        // Always anchor the first-person camera centered on the player's CharacterController axis (x=0, z=0)
        // so an accidental scene offset can never push the camera outside the capsule into a wall.
        playerCamLocalPos = new Vector3(0f, player.standingEyeHeight, 0f);
        playerCamLocalRot = Quaternion.identity;
        cachedCamLocal = true;
    }

    void UpdateTitleCamera(float dt)
    {
        if (mainCamera == null) return;
        orbitTime += dt;
        // Gentle 4.5 deg/s nostalgic sway across the sunlit workbench, framing the SO-101 kit
        // and hopper windows in the right two-thirds of the viewport.
        float sway = Mathf.Sin(orbitTime * 0.22f);
        Vector3 pos = new Vector3(
            0.25f + sway * 0.55f,
            1.70f + Mathf.Cos(orbitTime * 0.17f) * 0.05f,
            -1.60f + sway * 0.16f);
        mainCamera.transform.position = pos;
        mainCamera.transform.LookAt(TitleLookTarget);
    }

    void RestorePlayerCamera()
    {
        if (mainCamera == null || player == null) return;
        if (mainCamera.transform.parent != player.transform)
            mainCamera.transform.SetParent(player.transform, false);
        float eyeY = player.IsCrouching ? player.crouchEyeHeight : player.standingEyeHeight;
        mainCamera.transform.localPosition = new Vector3(0f, eyeY, 0f);
        mainCamera.transform.localRotation = playerCamLocalRot;
    }

    #region Public Transitions

    public void StartWorkshop()
    {
        if (fading) return;
        // Lock cursor immediately inside the Play click event so Unity Game View captures pointer cleanly.
        if (Application.isPlaying)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        TransitionWithFade(() =>
        {
            RestorePlayerCamera();
            ApplyStateImmediate(WorkshopGameState.Playing, WorkshopModal.None, false);
        });
    }

    public void ReturnToTitle()
    {
        if (fading) return;
        TransitionWithFade(() =>
        {
            if (controller != null && controller.IsHolding) controller.CancelHold();
            if (station != null && station.PanelOpen) station.ClosePanel();
            ApplyStateImmediate(WorkshopGameState.Title, WorkshopModal.None, false);
            UpdateTitleCamera(0f);
        });
    }

    public void RestartSession()
    {
        if (fading) return;
        TransitionWithFade(() =>
        {
            if (controller != null && controller.Active) controller.ResetAssembly();
            if (player != null) player.Teleport(new Vector3(0.75f, 0.05f, -1.65f), 0f);
            RestorePlayerCamera();
            ApplyStateImmediate(WorkshopGameState.Playing, WorkshopModal.None, false);
        });
    }

    public void PauseGame()
    {
        if (fading || State == WorkshopGameState.Title) return;
        if (controller != null && controller.IsHolding) controller.CancelHold();
        ApplyStateImmediate(WorkshopGameState.Paused, WorkshopModal.None, false);
    }

    public void ResumeGame()
    {
        if (fading) return;
        RestorePlayerCamera();
        ApplyStateImmediate(WorkshopGameState.Playing, WorkshopModal.None, false);
    }

    public void OpenModal(WorkshopModal modal)
    {
        if (fading || modal == WorkshopModal.None) return;
        if (controller != null && controller.IsHolding) controller.CancelHold();

        if (modal == WorkshopModal.Settings || modal == WorkshopModal.About)
        {
            // Remember whether Settings / About was opened from Title or Pause so Back returns cleanly.
            modalReturnState = State == WorkshopGameState.Title ? WorkshopGameState.Title : WorkshopGameState.Paused;
            ApplyStateImmediate(modalReturnState, modal, false);
        }
        else
        {
            modalReturnState = WorkshopGameState.Playing;
            ApplyStateImmediate(WorkshopGameState.ModalUI, modal, false);
        }
    }

    public void CloseModal()
    {
        if (ActiveModal == WorkshopModal.None) return;
        WorkshopModal closing = ActiveModal;
        LastModalCloseFrame = Time.frameCount;
        if (closing == WorkshopModal.Catalog && station != null && station.PanelOpen)
        {
            // Keep AssemblyStation's internal panelOpen flag in sync.
            station.NotifyPanelClosedExternally();
        }
        ApplyStateImmediate(modalReturnState, WorkshopModal.None, false);
    }

    public void SetCursorUnlockedInPlay(bool unlocked)
    {
        if (State != WorkshopGameState.Playing || ActiveModal != WorkshopModal.None) return;
        if (CursorUnlockedInPlay == unlocked) return;
        if (unlocked && controller != null && controller.IsHolding) controller.CancelHold();
        CursorUnlockedInPlay = unlocked;
        SyncCursorAndPlayer();
        StateChanged?.Invoke(State, ActiveModal);
    }

    public void HandleEscapePressed()
    {
        if (fading) return;

        if (ActiveModal != WorkshopModal.None)
        {
            CloseModal();
            return;
        }

        if (State == WorkshopGameState.Paused)
        {
            ResumeGame();
            return;
        }

        if (State == WorkshopGameState.Playing)
        {
            if (CursorUnlockedInPlay)
            {
                SetCursorUnlockedInPlay(false);
                return;
            }
            PauseGame();
        }
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // Direct non-faded state setter for deterministic UI state previews & automated verification.
    public void SetStateImmediate(WorkshopGameState newState, WorkshopModal newModal = WorkshopModal.None, bool unlockCursor = false)
    {
        fading = false;
        FadeAlpha = 0f;
        FadeChanged?.Invoke(0f);
        if (newState == WorkshopGameState.Playing) RestorePlayerCamera();
        else if (newState == WorkshopGameState.Title) UpdateTitleCamera(0f);
        ApplyStateImmediate(newState, newModal, unlockCursor);
    }

    #endregion

    void ApplyStateImmediate(WorkshopGameState newState, WorkshopModal newModal, bool unlockCursor)
    {
        State = newState;
        ActiveModal = newModal;
        CursorUnlockedInPlay = (newState == WorkshopGameState.Playing && newModal == WorkshopModal.None) && unlockCursor;
        Time.timeScale = (newState == WorkshopGameState.Paused) ? 0f : 1f;
        SyncCursorAndPlayer();
        StateChanged?.Invoke(State, ActiveModal);
    }

    void SyncCursorAndPlayer()
    {
        // Lock look whenever Playing without modal or drawer cursor unlock (even during fade-in so
        // player look/movement is immediately active the instant the workshop opens!).
        bool lockLook = State == WorkshopGameState.Playing && ActiveModal == WorkshopModal.None && !CursorUnlockedInPlay;
        if (player != null) player.SetLookActive(lockLook);
        else if (Application.isPlaying)
        {
            Cursor.lockState = lockLook ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !lockLook;
        }
    }

    void TransitionWithFade(Action onMidpoint)
    {
        if (fadeDuration <= 0.01f)
        {
            onMidpoint?.Invoke();
            return;
        }
        pendingTransition = onMidpoint;
        fading = true;
        fadeOutPhase = true;
        fadeElapsed = 0f;
    }

    void AdvanceFade(float dt)
    {
        float half = Mathf.Max(0.05f, fadeDuration * 0.5f);
        fadeElapsed += dt;

        if (fadeOutPhase)
        {
            FadeAlpha = Mathf.Clamp01(fadeElapsed / half);
            FadeChanged?.Invoke(FadeAlpha);
            if (fadeElapsed >= half)
            {
                fadeOutPhase = false;
                fadeElapsed = 0f;
                Action action = pendingTransition;
                pendingTransition = null;
                action?.Invoke();
            }
        }
        else
        {
            FadeAlpha = 1f - Mathf.Clamp01(fadeElapsed / half);
            FadeChanged?.Invoke(FadeAlpha);
            if (fadeElapsed >= half)
            {
                FadeAlpha = 0f;
                FadeChanged?.Invoke(0f);
                fading = false;
                // Re-sync cursor, player look, and UI state once fade completes!
                SyncCursorAndPlayer();
                StateChanged?.Invoke(State, ActiveModal);
            }
        }
    }
}
