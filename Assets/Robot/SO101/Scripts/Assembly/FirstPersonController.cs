using UnityEngine;

// First person walk, run, crouch, jump, and smooth inspect-zoom controller for the basement workshop.
// Movement uses a CharacterController so the player walks cleanly on the floor and stairs without Rigidbody jitter.
public class FirstPersonController : MonoBehaviour
{
    public Camera cam;
    [Header("Movement")]
    public float walkSpeed = 2.4f;
    public float runSpeed = 4.0f;
    public float crouchSpeed = 1.45f;
    public float jumpHeight = 0.78f;
    public float gravity = -18f;

    [Header("Stature & Crouch")]
    public float standingHeight = 1.48f;
    public float standingEyeHeight = 1.34f;
    public float crouchHeight = 0.96f;
    public float crouchEyeHeight = 0.84f;
    public float crouchLerpSpeed = 12f;

    [Header("Look & Inspect Zoom")]
    [Tooltip("Degrees per pixel of mouse movement.")]
    public float lookSensitivity = 0.12f;
    public bool invertY;
    public float minPitch = -80f;
    public float maxPitch = 80f;
    public float defaultFov = 62f;
    public float minZoomFov = 28f;
    public float rmbZoomFov = 36f;
    public float scrollZoomStep = 5f;
    public float zoomLerpSpeed = 12f;

    public GameStateManager gameState;

    IInputBackend input;
    CharacterController body;
    float pitch;
    float verticalVelocity;
    bool lookActive = true;
    int skipLookFrames;
    bool crouching;
    float scrollTargetFov;

    // True while the cursor is locked, which is also when world picking through the crosshair is allowed.
    public bool LookActive { get { return lookActive; } }
    public bool IsCrouching { get { return crouching; } }
    public bool IsGrounded { get { return body != null && body.isGrounded; } }
    public float CurrentFov { get { return cam != null ? cam.fieldOfView : defaultFov; } }

    void Awake()
    {
        input = new DefaultInputBackend();
        body = GetComponent<CharacterController>();
        if (cam == null) cam = GetComponentInChildren<Camera>();
        if (gameState == null) gameState = FindAnyObjectByType<GameStateManager>();
        scrollTargetFov = defaultFov;

        if (body != null)
        {
            body.height = standingHeight;
            body.center = new Vector3(0f, standingHeight * 0.5f, 0f);
        }
        if (cam != null)
        {
            cam.fieldOfView = defaultFov;
            if (cam.transform.parent == transform)
                cam.transform.localPosition = new Vector3(0f, standingEyeHeight, 0f);
        }

        // When GameStateManager owns the shell (Title/Pause/Modals), let it control initial cursor state.
        if (gameState == null) SetLookActive(true);
    }

    void Update()
    {
        if (input == null || !input.Available) return;

        // When GameStateManager is present, it owns cursor toggling and pauses movement outside Playing.
        if (gameState != null)
        {
            if (gameState.State != WorkshopGameState.Playing || gameState.IsTransitioning) return;
        }
        else if (input.ToggleCursorPressed)
        {
            SetLookActive(!lookActive);
        }

        float dt = Time.deltaTime;

        // Inspect zoom (Hold Right Mouse Button OR Scroll Wheel)
        UpdateZoom(dt);

        if (lookActive)
        {
            // Scale mouse sensitivity proportionally while zoomed in so fine inspection feels silky.
            float zoomScale = (cam != null && defaultFov > 1f) ? (cam.fieldOfView / defaultFov) : 1f;

            // Drop the first frame after cursor lock to avoid platform delta spikes.
            Vector2 delta = input.PointerDelta;
            if (skipLookFrames > 0)
            {
                skipLookFrames--;
                delta = Vector2.zero;
            }
            delta.x = Mathf.Clamp(delta.x, -120f, 120f);
            delta.y = Mathf.Clamp(delta.y, -120f, 120f);
            float ySign = invertY ? 1f : -1f;
            float sens = lookSensitivity * zoomScale;
            pitch = Mathf.Clamp(pitch + delta.y * ySign * sens, minPitch, maxPitch);
            transform.Rotate(0f, delta.x * sens, 0f, Space.Self);
            if (cam != null) cam.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);

            // Crouch toggle (C)
            if (input.CrouchPressed)
            {
                if (!crouching) SetCrouching(true);
                else if (CanStandUp()) SetCrouching(false);
            }
        }

        UpdateCrouchPosture(dt);

        // Grounding & Jump (Space)
        bool grounded = body != null && body.isGrounded;
        if (grounded && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }

        if (lookActive && grounded && input.JumpPressed)
        {
            if (crouching && CanStandUp()) SetCrouching(false);
            verticalVelocity = Mathf.Sqrt(2f * Mathf.Abs(gravity) * Mathf.Max(0.1f, jumpHeight));
        }

        Vector2 move = lookActive ? input.Move : Vector2.zero;
        float speed = crouching ? crouchSpeed : (input.Run ? runSpeed : walkSpeed);
        Vector3 direction = transform.right * move.x + transform.forward * move.y;
        verticalVelocity = Mathf.Max(-25f, verticalVelocity + gravity * dt);
        Vector3 velocity = direction * speed;
        velocity.y = verticalVelocity;
        if (body != null) body.Move(velocity * dt);
    }

    void UpdateZoom(float dt)
    {
        if (cam == null) return;
        if (lookActive)
        {
            float scroll = input.Scroll;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                float dir = Mathf.Sign(scroll);
                scrollTargetFov = Mathf.Clamp(scrollTargetFov - dir * scrollZoomStep, minZoomFov, defaultFov);
            }
        }

        float targetFov = (lookActive && input.SecondaryHeld)
            ? Mathf.Min(scrollTargetFov, rmbZoomFov)
            : scrollTargetFov;

        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-zoomLerpSpeed * dt));
    }

    void UpdateCrouchPosture(float dt)
    {
        float targetH = crouching ? crouchHeight : standingHeight;
        float targetEye = crouching ? crouchEyeHeight : standingEyeHeight;
        float t = 1f - Mathf.Exp(-crouchLerpSpeed * dt);

        if (body != null && Mathf.Abs(body.height - targetH) > 0.002f)
        {
            body.height = Mathf.Lerp(body.height, targetH, t);
            body.center = new Vector3(0f, body.height * 0.5f, 0f);
        }

        if (cam != null && cam.transform.parent == transform)
        {
            Vector3 lp = cam.transform.localPosition;
            lp.y = Mathf.Lerp(lp.y, targetEye, t);
            cam.transform.localPosition = lp;
        }
    }

    bool CanStandUp()
    {
        if (body == null) return true;
        float radius = Mathf.Max(0.10f, body.radius * 0.85f);
        Vector3 headPos = transform.position + Vector3.up * (standingHeight - radius);
        // Ignore Part and Socket layers when checking ceiling headroom.
        int mask = ~(LayerMask.GetMask("Part", "Socket"));
        return !Physics.CheckSphere(headPos, radius, mask, QueryTriggerInteraction.Ignore);
    }

    public void SetCrouching(bool value)
    {
        crouching = value;
    }

    public void SetZoomFov(float fov)
    {
        scrollTargetFov = Mathf.Clamp(fov, minZoomFov, defaultFov);
        if (cam != null) cam.fieldOfView = scrollTargetFov;
    }

    public void SetLookActive(bool active)
    {
        lookActive = active;
        skipLookFrames = 1;
        // Only touch the real cursor while the game runs, so editor tools can use this class too.
        if (!Application.isPlaying) return;
        Cursor.lockState = active ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !active;
    }

    // Used by the station to put the player back at the start of the room.
    public void Teleport(Vector3 position, float yawDegrees)
    {
        if (body != null) body.enabled = false;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
        if (body != null)
        {
            crouching = false;
            body.height = standingHeight;
            body.center = new Vector3(0f, standingHeight * 0.5f, 0f);
            body.enabled = true;
        }
        pitch = 0f;
        scrollTargetFov = defaultFov;
        if (cam != null)
        {
            cam.fieldOfView = defaultFov;
            if (cam.transform.parent == transform)
            {
                cam.transform.localPosition = new Vector3(0f, standingEyeHeight, 0f);
                cam.transform.localRotation = Quaternion.identity;
            }
        }
        verticalVelocity = 0f;
    }
}
